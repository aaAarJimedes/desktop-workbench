using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using Workbench;

class ProxyTests {
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception("FAILED: "+name);Console.WriteLine("OK "+name);checks++;}
    static void Reject(Action action,string name){try{action();}catch(InvalidDataException){Check(true,name);return;}throw new Exception(name);}
    const string Fixture=@"mixed-port: 5555
allow-lan: true
external-controller: 0.0.0.0:9999
listeners: [{name: unwanted, type: http, port: 9998}]
tun: {enable: true}
dns: {enable: false, listen: '0.0.0.0:53'}
proxies:
  - {name: one, type: socks5, server: 127.0.0.1, port: 10001}
  - {name: two, type: socks5, server: 127.0.0.1, port: 10002}
proxy-groups:
  - {name: 测试组, type: select, proxies: [one, two]}
rules:
  - DOMAIN-SUFFIX,example.org,DIRECT
  - MATCH,测试组
";
    static int FreePort(){var l=new TcpListener(IPAddress.Loopback,0);l.Start();try{return ((IPEndPoint)l.LocalEndpoint).Port;}finally{l.Stop();}}
    static void Transfer(int port,bool socks){
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        try{
            int target=((IPEndPoint)server.LocalEndpoint).Port;
            var serve=Task.Run(()=>{
                using(var socket=server.AcceptTcpClient()){
                    socket.ReceiveTimeout=5000;
                    var stream=socket.GetStream();var reader=new StreamReader(stream);
                    string request=reader.ReadLine();while(!string.IsNullOrEmpty(reader.ReadLine())){}
                    var result=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 6\r\nConnection: close\r\n\r\npassed");
                    stream.Write(result,0,result.Length);return request;
                }
            });
            using(var tcp=new TcpClient("127.0.0.1",port)){
                tcp.ReceiveTimeout=5000;var stream=tcp.GetStream();
                if(socks){
                    stream.Write(new byte[]{5,1,0},0,3);var reader=new BinaryReader(stream);
                    if(!reader.ReadBytes(2).SequenceEqual(new byte[]{5,0}))throw new IOException();
                    stream.Write(new byte[]{5,1,0,1,127,0,0,1,(byte)(target>>8),(byte)target},0,10);
                    var response=reader.ReadBytes(4);
                    if(response[1]!=0)throw new IOException();
                    reader.ReadBytes(response[3]==1?6:18);
                }
                var address="127.0.0.1:"+target;
                string request="GET "+(socks?"":"http://"+address)+"/probe HTTP/1.1\r\nHost: "+address+"\r\nConnection: close\r\n\r\n";
                var bytes=Encoding.ASCII.GetBytes(request);stream.Write(bytes,0,bytes.Length);
                string answer=new StreamReader(stream).ReadToEnd();
                Check(answer.EndsWith("passed")&&serve.Wait(5000)&&serve.Result.StartsWith("GET /probe "),(socks?"SOCKS5":"HTTP")+" traffic reaches loopback origin through same mixed port");
            }
        }finally{server.Stop();}
    }
    static void ImportFixtures(string root){
            var dir=Path.Combine(root,"verge");Directory.CreateDirectory(Path.Combine(dir,"profiles"));
        File.WriteAllText(Path.Combine(dir,"profiles","demo.yaml"),Fixture);
        var index=@"current: id-1
items:
- uid: id-1
  type: remote
  file: demo.yaml
  name: demo
  url: https://example.org/test
  selected: [{name: 测试组, now: two}]
  option: {allow_auto_update: true, update_interval: 1440, with_proxy: true}
";
        string meta=Path.Combine(dir,"profiles.yaml");File.WriteAllText(meta,index);
        var live=@"mixed-port: 7897
allow-lan: false
mode: rule
rule-providers:
  cn-direct: {type: http, behavior: domain, url: https://example.org/domains}
rules:
- DOMAIN-KEYWORD,school,DIRECT
- RULE-SET,cn-direct,DIRECT
- DOMAIN-SUFFIX,example.org,DIRECT
- MATCH,测试组
";
        string runtime=Path.Combine(dir,"clash-verge.yaml");File.WriteAllText(runtime,live);
        var d=ProxyYaml.Import(dir,"<local>");
            var json=new ProxyData();
            json.Profiles.Add(new ProxyProfile{Name="JSON",Body=@"{""proxies"":[{""name"":""单节点"",""type"":""socks5"",""port"":10001,""server"":""127.0.0.1""}],""rules"":[""MATCH,单节点""]}"});
            new ProxyCore(root,json.Pipe).Validate(ProxyYaml.Render(json,FreePort()));
            Check(true,"JSON subscription with a single node validates");
        Check(d.Profiles.Count==1&&d.Current.ViaProxy&&d.Current.Minutes==1440&&d.Current.Selected["测试组"]=="two","import remote profile, update settings and node");
        Check(d.Rules.Split('\n').Length==2&&d.Bypass=="<local>"&&ProxyYaml.Render(d,7897).Contains("./ruleset/cn-direct.yaml"),"retain direct provider and rule priority");
        File.WriteAllText(runtime,live.Replace("MATCH,测试组","MATCH,DIRECT"));
        Reject(()=>ProxyYaml.Import(dir,""),"unsupported script changes fail closed");
        File.WriteAllText(meta,index.Replace("demo.yaml","../demo.yaml"));
        Reject(()=>ProxyYaml.Import(dir,""),"reject path traversal");
    }
    static void CheckUi(ProxyManager manager){
        using(var tool=new ProxyTool(manager))
        using(var host=new Form{ClientSize=new Size(820,870),ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-3000,-3000)}){
            var view=tool.CreateView();host.Controls.Add(view);host.Show();tool.Start();
            var state=(Label)view.Controls.Find("proxy-state",true).Single();
            var until=DateTime.UtcNow.AddSeconds(7);
            while(!state.Text.Contains("运行中")&&DateTime.UtcNow<until){Application.DoEvents();Thread.Sleep(15);}
            var list=(DataGridView)view.Controls.Find("proxy-profiles",true).Single();
            var selection=(ComboBox)view.Controls.Find("代理节点",true).Single();
            Check(state.Text.Contains("运行中")&&list.Rows.Count==2&&selection.Items.Count==2,"native proxy tool lists profiles, status and nodes");
            Check(!view.Controls.Find("proxy-switch",true).Single().Enabled,"cannot switch to the active profile");
            list.CurrentCell=list.Rows[1].Cells[0];Application.DoEvents();
            Check(view.Controls.Find("proxy-switch",true).Single().Enabled,"select inactive profile for switching");
            using(var bitmap=new Bitmap(view.Width,view.Height)){view.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"proxy-preview.png"));}
            host.ClientSize=new Size(630,610);Application.DoEvents();
            Check(view.Controls.Find("proxy-test",true).Single().Right<=view.Controls.Find("proxy-test",true).Single().Parent.Width,"commands fit narrow window");
        }
    }
    [STAThread] static int Main(){
        Application.EnableVisualStyles();
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"proxy-test-"+Guid.NewGuid().ToString("N"));
        var c=new ProxyManager(root,FreePort(),false);
        try {
            var d=new ProxyData();d.Profiles.Add(new ProxyProfile{Name="demo",Body=Fixture,Url="https://example.org/private-token"});
            d.Rules="IP-CIDR,127.0.0.0/8,DIRECT,no-resolve\nDOMAIN-SUFFIX,example.org,DIRECT\nDOMAIN-SUFFIX,example.edu,DIRECT";
            string text=ProxyYaml.Render(d,c.Port);
            Check(!text.Contains("0.0.0.0")&&!text.Contains("5555")&&!text.Contains("9998")&&!text.Contains("tun:")&&!text.Contains("listen:"),"ignore subscription listeners and privileged options");
            Check(text.IndexOf("example.edu")<text.IndexOf("MATCH")&&text.Split(new[]{"example.org"},StringSplitOptions.None).Length==2,"preserve local rules and de-duplicate");
            Reject(()=>ProxyYaml.Parse("x: &cycle [*cycle]"),"reject recursive aliases");
            Reject(()=>ProxyYaml.Parse("a: 1\na: 2"),"reject duplicates");
            Reject(()=>ProxyYaml.Parse("x: "+new string('[',60)+new string(']',60)),"limit nesting");
            Reject(()=>ProxyYaml.Address("file:///test"),"reject file URL");
            Reject(()=>ProxyYaml.Address("http://example.org/token"),"require HTTPS for subscriptions");
            Reject(()=>ProxyYaml.Address("https://user:password@example.org"),"reject URL user info");
            Check(!Directory.Exists(root),"no data folder on empty startup");
            ImportFixtures(root);
            string rules=Path.Combine(root,"ruleset");Directory.CreateDirectory(rules);
            File.WriteAllText(Path.Combine(rules,"cn-direct.yaml"),"payload:\n  - '+.example.edu'\n");
            d.DirectUrl="https://example.org/direct";d.Rules="RULE-SET,cn-direct,DIRECT\n"+d.Rules;
            c.Install(d);
            Check(File.Exists(Path.Combine(root,"proxy.dat.bak")),"initial import creates an encrypted recovery copy");
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root,"proxy.dat"))).Contains("private-token"),"protect profile and URL at rest");
            var conflict=new TcpListener(IPAddress.Loopback,c.Port);conflict.Start();
            try{c.Tick();Check(!c.Owned,"leave foreign listener alone");}finally{conflict.Stop();}
            c.Tick();Check(c.Ready&&c.Owned&&ProxyCore.Handshake(c.Port),"standalone kernel and real SOCKS5 handshake");
            Check(c.DirectCount()==1,"verify cached direct domain rules loaded in running kernel");
            Transfer(c.Port,false);Transfer(c.Port,true);
            Check(c.Groups()["测试组"].Now=="one","selector query");
            c.Select("测试组","two");Check(c.Groups()["测试组"].Now=="two","switch node by UTF-8 group name");
            c.SetMode("global");Check(c.Mode()=="global","live mode switch");
            var invalid=c.Copy();invalid.Current.Body=Fixture.Replace("one, two","one").Replace("name: two","name: renamed");
            Reject(()=>c.Apply(invalid),"refresh cannot silently drop a chosen node");
            var newer=c.Copy();newer.Profiles[0].Body=Fixture.Replace("example.org","new.example.org");
            int pid=c.Pid;c.Apply(newer);
            Check(c.Pid==pid&&c.Groups()["测试组"].Now=="two"&&c.Mode()=="global","in-place reload keeps port process and selection");
            var bad=c.Copy();bad.Profiles[0].Body=Fixture.Replace("MATCH,测试组","MATCH,missing");
            Reject(()=>c.Apply(bad),"invalid kernel config rejected before replacement");
            Check(c.Pid==pid&&c.Ready&&c.Copy().Profiles[0].Body.Contains("new.example"),"failure retains last working profile");
            c.Add(new ProxyProfile{Name="备用配置",Body=Fixture});
            CheckUi(c);
            c.Switch(1);Check(c.Pid==pid&&c.Active==1&&c.Groups()["测试组"].Now=="one","profile switch uses independent selections");
            c.Switch(0);c.Remove(1);Check(c.Profiles.Length==1&&c.Groups()["测试组"].Now=="two","remove inactive profile and restore original node");
            var next=new ProxyManager(root,c.Port,false);next.Tick();Check(next.Pid==pid&&next.Ready,"reattach after workbench restart");
            c=next;c.Stop();Check(!c.Ready&&!ProxyCore.Handshake(c.Port),"stop owned kernel only");
            c.Tick();Check(!c.Owned,"explicit stop persists");
            c.Start();Check(c.Ready&&c.Mode()=="global"&&c.Groups()["测试组"].Now=="two","restart preserves selections");
            pid=c.Pid;using(var p=System.Diagnostics.Process.GetProcessById(pid)){p.Kill();p.WaitForExit(3000);}
            c.Tick();Check(c.Ready&&c.Pid!=pid,"automatic recovery after owned core crash");
            c.Stop();
            Check(!Directory.GetFiles(root,"*.yaml").Any()&&!Directory.GetFiles(root,"*.json").Any(),"no plaintext generated runtime configuration");
            File.WriteAllText(Path.Combine(root,"proxy.dat"),"damaged");
            var recovered=new ProxyManager(root,c.Port,false);Check(!recovered.Failed&&recovered.Configured&&recovered.Notice!=null,"recover prior encrypted data");
            File.WriteAllText(Path.Combine(root,"proxy.dat.bak"),"damaged");
            Check(new ProxyManager(root,c.Port,false).Failed,"unreadable files block overwrites");
            Console.WriteLine("Proxy checks: "+checks);return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{if(c.Owned)c.Stop();if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
