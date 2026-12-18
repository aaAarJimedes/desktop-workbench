using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Net;
using System.Web.Script.Serialization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Workbench {
    internal sealed class ProxyProfile {
        public string Name="",Body="",Url="";
        public bool ViaProxy;
        public int Minutes;
        public long Updated;
        public Dictionary<string,string> Selected=new Dictionary<string,string>();
        public override string ToString(){return Name;}
        public void Refresh(int port){
            var request=(HttpWebRequest)WebRequest.Create(ProxyYaml.Address(Url));
            request.Proxy=ViaProxy?new WebProxy("127.0.0.1",port):null;
            request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;
            request.UserAgent="Clash.Meta/v1.19.35 DesktopWorkbench/1.5.0";request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
                using(var input=response.GetResponseStream())using(var bytes=new MemoryStream()){
                    byte[] buffer=new byte[16384];int n;
                    while((n=input.Read(buffer,0,buffer.Length))!=0){
                        if(bytes.Length+n>ProxyYaml.MaxBytes)throw new InvalidDataException();
                        bytes.Write(buffer,0,n);
                    }
                    Body=new UTF8Encoding(false,true).GetString(bytes.ToArray()).TrimStart('\ufeff');
                }
            }
            Updated=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
    }
    internal sealed class ProxyData {
        public int Version=1,Active;
        public bool Enabled=true,SystemProxy;
        public string Mode="rule",Rules="",DirectUrl="",Bypass="",Pipe="DesktopWorkbench-"+Guid.NewGuid().ToString("N");
        public List<ProxyProfile> Profiles=new List<ProxyProfile>();
        [ScriptIgnore] public ProxyProfile Current { get{return Profiles[Active];} }
        public void Validate(){
            if(Version!=1||Profiles==null||Profiles.Count>50||Active<0||Active>=Profiles.Count||!Regex.IsMatch(Pipe,@"\ADesktopWorkbench-[a-f0-9]{32}\z")||
               !(new[]{"rule","global","direct"}).Contains(Mode)||Rules==null||Rules.Length>65536||Bypass==null||Bypass.Length>32768)throw new InvalidDataException();
            foreach(var p in Profiles){
                if(string.IsNullOrWhiteSpace(p.Name)||p.Name.Length>200||string.IsNullOrEmpty(p.Body)||p.Body.Length>ProxyYaml.MaxBytes||p.Selected==null||p.Minutes<0||p.Minutes>525600||p.Updated<0||p.Updated>253402214400L)throw new InvalidDataException();
                if(!string.IsNullOrEmpty(p.Url))ProxyYaml.Address(p.Url);
            }
            if(!string.IsNullOrEmpty(DirectUrl))ProxyYaml.Address(DirectUrl);
        }
    }
    internal static class ProxyYaml {
        public const int MaxBytes=8*1024*1024;
        public static Uri Address(string value){
            Uri uri;
            if(string.IsNullOrWhiteSpace(value)||value.Length>8192||!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.Scheme!=Uri.UriSchemeHttps||
                uri.UserInfo.Length>0||uri.IsLoopback||uri.Fragment.Length>0)throw new InvalidDataException();
            return uri;
        }
        // Disallow cyclic graphs and deep structures before building a YAML tree.
        sealed class LimitedParser : IParser {
            readonly Parser parser;int depth,count;
            public LimitedParser(string body){parser=new Parser(new StringReader(body));}
            public ParsingEvent Current {get{return parser.Current;}}
            public bool MoveNext(){
                if(!parser.MoveNext())return false;
                depth+=Current.NestingIncrease;
                var node=Current as NodeEvent;
                if(depth>32||++count>300000||Current is AnchorAlias||(node!=null&&(!node.Anchor.IsEmpty||!node.Tag.IsEmpty)))throw new InvalidDataException();
                return true;
            }
        }
        public static YamlMappingNode Parse(string body){
            if(string.IsNullOrEmpty(body)||body.Length>MaxBytes)throw new InvalidDataException();
            try{
                var s=new YamlStream();s.Load(new LimitedParser(body));
                if(s.Documents.Count!=1||!(s.Documents[0].RootNode is YamlMappingNode))throw new InvalidDataException();
                return (YamlMappingNode)s.Documents[0].RootNode;
            }catch(YamlException){throw new InvalidDataException();}
        }
        static YamlNode Field(YamlMappingNode m,string key){YamlNode n;return m!=null&&m.Children.TryGetValue(key,out n)?n:null;}
        static string Value(YamlMappingNode m,string key){var n=Field(m,key) as YamlScalarNode;return n==null?"":n.Value??"";}
        static string Scalar(YamlNode node){if(!(node is YamlScalarNode))throw new InvalidDataException();return ((YamlScalarNode)node).Value;}
        static IEnumerable<YamlNode> List(YamlMappingNode m,string key){
            var n=Field(m,key) as YamlSequenceNode;
            if(n==null)throw new InvalidDataException();return n.Children;
        }
        public static string Read(string file){
            var f=new FileInfo(file);
            if(!f.Exists||f.Length>MaxBytes||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            return File.ReadAllText(file,new UTF8Encoding(false,true));
        }
        static void CheckOptions(YamlNode n){
            var map=n as YamlMappingNode;var seq=n as YamlSequenceNode;
            if(map!=null)foreach(var pair in map.Children){
                string key=Scalar(pair.Key);
                if(key==null||new[]{"<<","ca","ca-path","ca-str","certificate","private-key","private-key-path","client-cert","client-key","path-file","dialer-proxy-file"}.Contains(key,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException();
                CheckOptions(pair.Value);
            }
            if(seq!=null)foreach(var child in seq.Children)CheckOptions(child);
        }
        public static void RequireSelections(ProxyProfile profile,Dictionary<string,Selector> groups){
            var doc=Parse(profile.Body);
            foreach(var selected in profile.Selected){
                Selector group;
                if(!groups.TryGetValue(selected.Key,out group)||group.Now!=selected.Value||selected.Key=="GLOBAL")continue;
                var match=List(doc,"proxy-groups").OfType<YamlMappingNode>().FirstOrDefault(x=>Value(x,"name")==selected.Key);
                if(match==null||!List(match,"proxies").Select(Scalar).Contains(selected.Value))throw new InvalidDataException();
            }
        }
        public static string Render(ProxyData data,int port){
            data.Validate();
            var doc=Parse(data.Current.Body);
            var dest=new YamlMappingNode();
            dest.Add("mixed-port",port.ToString());dest.Add("allow-lan","false");dest.Add("bind-address","127.0.0.1");
            dest.Add("mode",data.Mode);dest.Add("log-level","silent");dest.Add("unified-delay","true");dest.Add("etag-support","false");
            dest.Add("profile",new YamlMappingNode{{"store-selected","false"}});
            foreach(string key in new[]{"ipv6","tcp-concurrent","dns","proxies","proxy-groups"}){
                var field=Field(doc,key);
                if(field==null)continue;
                if(key=="dns"){
                    var dns=field as YamlMappingNode;if(dns==null)throw new InvalidDataException();
                    dns.Children.Remove("listen");
                }
                CheckOptions(field);dest.Add(key,field);
            }
            if(!List(doc,"proxies").Any())throw new InvalidDataException();
            foreach(var n in List(doc,"proxies")){
                var proxy=n as YamlMappingNode;
                if(!new[]{"ss","ssr","vmess","vless","trojan","hysteria","hysteria2","tuic","socks5","http","anytls","snell"}.Contains(Value(proxy,"type")))throw new InvalidDataException();
            }
            if(Field(doc,"proxy-providers")!=null||Field(doc,"rule-providers")!=null||Field(doc,"sub-rules")!=null)throw new InvalidDataException();
            if(!string.IsNullOrEmpty(data.DirectUrl)){
                var direct=new YamlMappingNode{{"type","http"},{"behavior","domain"},{"url",data.DirectUrl},{"path","./ruleset/cn-direct.yaml"},{"interval","86400"}};
                dest.Add("rule-providers",new YamlMappingNode{{"cn-direct",direct}});
            }
            var rules=new YamlSequenceNode();
            foreach(string rule in data.Rules.Split('\n').Concat(List(doc,"rules").Select(Scalar)).Select(x=>(x??"").Trim()).Where(x=>x!=""&&!x.StartsWith("#")).Distinct(StringComparer.Ordinal)){
                rules.Add(new YamlScalarNode(rule){Style=ScalarStyle.DoubleQuoted});
            }
            if(rules.Children.Count==0)throw new InvalidDataException();
            dest.Add("rules",rules);
            var output=new StringWriter();
            new YamlStream(new YamlDocument(dest)).Save(output,false);
            return output.ToString();
        }
        public static ProxyData Import(string verge,string bypass){
            var index=Parse(Read(Path.Combine(verge,"profiles.yaml")));
            var live=Parse(Read(Path.Combine(verge,"clash-verge.yaml")));
            if(Value(live,"mixed-port")!="7897"||Value(live,"allow-lan")!="false"||Value(Field(live,"tun") as YamlMappingNode,"enable")=="true")throw new InvalidDataException();
            var d=new ProxyData{Active=-1,Mode=Value(live,"mode"),Bypass=bypass};
            foreach(var raw in List(index,"items")){
                var entry=raw as YamlMappingNode;
                if(!new[]{"remote","local"}.Contains(Value(entry,"type")))continue;
                string file=Value(entry,"file");
                if(!Regex.IsMatch(file,@"\A[\w.-]+\.ya?ml\z",RegexOptions.IgnoreCase))throw new InvalidDataException();
                if(Value(entry,"uid")==Value(index,"current"))d.Active=d.Profiles.Count;
                var p=new ProxyProfile{Name=Value(entry,"name"),Url=Value(entry,"url"),Body=Read(Path.Combine(verge,"profiles",file))};
                var options=Field(entry,"option") as YamlMappingNode;
                p.ViaProxy=Value(options,"with_proxy")=="true"||Value(options,"self_proxy")=="true";
                if(Value(options,"allow_auto_update")=="true")int.TryParse(Value(options,"update_interval"),out p.Minutes);
                if(p.Minutes>0&&p.Minutes<15)p.Minutes=15;
                long.TryParse(Value(entry,"updated"),out p.Updated);
                if(Field(entry,"selected") is YamlSequenceNode)foreach(var item in List(entry,"selected")){
                    var s=item as YamlMappingNode;string name=Value(s,"name"),now=Value(s,"now");
                    if(name!=""&&now!="")p.Selected[name]=now;
                }
                d.Profiles.Add(p);
            }
            d.Validate();
            // Keep the effective leading overrides, without executing Verge's JavaScript.
            var liveRules=List(live,"rules").Select(Scalar).ToArray();
            var original=List(Parse(d.Current.Body),"rules").Select(Scalar).ToArray();
            int count=Array.IndexOf(liveRules,"RULE-SET,cn-direct,DIRECT")+1;
            if(count>0){
                var sources=Field(live,"rule-providers") as YamlMappingNode;
                var provider=Field(sources,"cn-direct") as YamlMappingNode;
                d.DirectUrl=Address(Value(provider,"url")).AbsoluteUri;
                if(Value(provider,"behavior")!="domain")throw new InvalidDataException();
            }
            if(!liveRules.Take(count).Concat(original).Distinct(StringComparer.Ordinal).SequenceEqual(liveRules))throw new InvalidDataException();
            d.Rules=string.Join("\r\n",liveRules.Take(count));
            return d;
        }
        public static void CopyGeo(string verge,string root){
            foreach(string file in new[]{"Country.mmdb","geoip.dat","geosite.dat","ASN.mmdb",@"ruleset\cn-direct.yaml"}){
                string from=Path.Combine(verge,file),to=Path.Combine(root,file);
                if(!File.Exists(from)||File.Exists(to))continue;
                if((File.GetAttributes(from)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(to));File.Copy(from,to);
            }
        }
    }
}
