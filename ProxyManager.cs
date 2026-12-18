using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Workbench {
    internal static class WindowsProxy {
        const string Key=@"Software\Microsoft\Windows\CurrentVersion\Internet Settings",Target="127.0.0.1:7897";
        [DllImport("wininet.dll",SetLastError=true)]
        static extern bool InternetSetOption(IntPtr h,int option,IntPtr buffer,int size);
        static bool Enabled(RegistryKey k){return Convert.ToInt32(k.GetValue("ProxyEnable",0))!=0;}
        public static bool Active {get{using(var k=Registry.CurrentUser.OpenSubKey(Key))return Enabled(k)&&(string)k.GetValue("ProxyServer")==Target;}}
        public static string Bypass {get{using(var k=Registry.CurrentUser.OpenSubKey(Key))return (string)k.GetValue("ProxyOverride","");}}
        public static void Switch(bool on,string bypass){
            using(var k=Registry.CurrentUser.OpenSubKey(Key,true)){
                bool local=(string)k.GetValue("ProxyServer")==Target;
                if(on){
                    if((Enabled(k)&&!local)||!string.IsNullOrEmpty((string)k.GetValue("AutoConfigURL")))throw new InvalidOperationException();
                    if(Enabled(k))return;
                    k.SetValue("ProxyServer",Target);
                    if(string.IsNullOrEmpty((string)k.GetValue("ProxyOverride"))&&!string.IsNullOrEmpty(bypass))k.SetValue("ProxyOverride",bypass);
                }else if(!local||!Enabled(k))return;
                k.SetValue("ProxyEnable",on?1:0,RegistryValueKind.DWord);
            }
            InternetSetOption(IntPtr.Zero,39,IntPtr.Zero,0);InternetSetOption(IntPtr.Zero,37,IntPtr.Zero,0);
            if(Active!=on)throw new IOException();
        }
    }
    internal sealed class ProxyManager {
        public const int Mixed=7897;
        public static string Home {get{return Path.Combine(DataLocation.Root,"proxy");}}
        public static string Verge {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"io.github.clash-verge-rev.clash-verge-rev");}}
        readonly string root,file;
        readonly bool system;
        public readonly int Port;
        ProxyCore core;
        ProxyData data;
        DateTime retry,refreshRetry;
        RestartPolicy policy=new RestartPolicy();
        DateTime started;
        int healthFailures;
        public bool Owned {get{return core!=null&&core.Alive;}}
        public bool Ready {get{return Owned&&core.Healthy(Port);}}
        public bool Configured {get{return data!=null;}}
        public bool Enabled {get{return data!=null&&data.Enabled;}}
        public bool SystemOn {get{return system&&WindowsProxy.Active;}}
        public int Active {get{return data.Active;}}
        public ProxyProfile[] Profiles {get{return data==null?new ProxyProfile[0]:data.Profiles.ToArray();}}
        public string Rules {get{return data==null?"":data.Rules;}}
        public string SavedMode {get{return data==null?"":data.Mode;}}
        public int Pid {get{return Owned?core.Pid:0;}}
        public bool Waiting {get;private set;}
        public bool Failed {get;private set;}
        public string Notice {get;private set;}
        public ProxyManager():this(Home,Mixed,true){}
        public ProxyManager(string directory,int port,bool manageSystem){
            root=directory;file=Path.Combine(root,"proxy.dat");Port=port;system=manageSystem;
            if(system&&port!=Mixed)throw new ArgumentException();
            if(File.Exists(file)||File.Exists(file+".bak")){
                try{data=Load(file);}
                catch{
                    try{data=Load(file+".bak");Notice="主配置无法读取，已使用上次备份。";recovered=true;}
                    catch{Failed=true;Notice="代理配置和备份不可读，已保留文件并暂停接管。";return;}
                }
                core=new ProxyCore(root,data.Pipe);
            }
        }
        bool recovered;
        ProxyData Load(string path){
            byte[] clear=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            var d=ProxyCore.Json().Deserialize<ProxyData>(Encoding.UTF8.GetString(clear));d.Validate();return d;
        }
        public ProxyData Copy(){
            if(data==null)return null;
            var js=ProxyCore.Json();return js.Deserialize<ProxyData>(js.Serialize(data));
        }
        void Save(ProxyData d){
            if(Failed)throw new InvalidDataException();
            d.Validate();Directory.CreateDirectory(root);
            byte[] encrypted=ProtectedData.Protect(Encoding.UTF8.GetBytes(ProxyCore.Json().Serialize(d)),null,DataProtectionScope.CurrentUser);
            string tmp=file+".tmp-"+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllBytes(tmp,encrypted);
                if(File.Exists(file))File.Replace(tmp,file,recovered?file+".unreadable-"+Guid.NewGuid().ToString("N"):file+".bak");
                else{
                    if(!File.Exists(file+".bak"))File.Copy(tmp,file+".bak");
                    File.Move(tmp,file);
                }
                data=d;recovered=false;
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        public void Install(ProxyData d){
            if(data!=null||Failed)throw new InvalidOperationException();
            d.Validate();
            var kernel=new ProxyCore(root,d.Pipe);
            for(int i=0;i<d.Profiles.Count;i++)ValidateProfile(d,i,kernel);
            Save(d);core=kernel;
        }
        void ValidateProfile(ProxyData d,int i,ProxyCore kernel){
            int previous=d.Active;
            try{d.Active=i;kernel.Validate(ProxyYaml.Render(d,Port));}
            finally{d.Active=previous;}
        }
        public void Import(){
            if(data!=null||Failed)throw new InvalidOperationException();
            var d=ProxyYaml.Import(Verge,system?WindowsProxy.Bypass:"");
            d.SystemProxy=system&&WindowsProxy.Active;
            ProxyYaml.CopyGeo(Verge,root);
            Install(d);Tick();
        }
        public void Apply(ProxyData d){
            if(data==null){Install(d);Tick();return;}
            if(data.Pipe!=d.Pipe)throw new InvalidDataException();
            string text=ProxyYaml.Render(d,Port);core.Validate(text);
            if(d.Active==data.Active&&d.Current.Body!=data.Current.Body&&Owned){
                var groups=core.Groups();
                ProxyYaml.RequireSelections(d.Current,groups);
            }
            if(!Owned){Save(d);return;}
            try{
                core.Reload(text);core.Restore(d.Current);
                if(!Ready)throw new IOException();
                Save(d);
            }catch{
                core.Reload(ProxyYaml.Render(data,Port));core.Restore(data.Current);throw;
            }
        }
        public void Refresh(int index){
            var d=Copy();d.Profiles[index].Refresh(Port);
            if(d.Active==index)Apply(d);else{ValidateProfile(d,index,core);Save(d);}
        }
        public void Add(ProxyProfile profile){
            if(!string.IsNullOrEmpty(profile.Url))profile.Refresh(Port);
            var d=Copy()??new ProxyData();d.Profiles.Add(profile);
            if(data==null){Install(d);Tick();return;}
            ValidateProfile(d,d.Profiles.Count-1,core);Save(d);
        }
        public void Remove(int index){
            if(index==data.Active)throw new InvalidOperationException();
            var d=Copy();d.Profiles.RemoveAt(index);
            if(d.Active>index)d.Active--;
            Save(d);
        }
        public void Switch(int index){var d=Copy();d.Active=index;Apply(d);}
        public void SetRules(string text){var d=Copy();d.Rules=text;Apply(d);}
        public void RefreshDue(){
            if(!Owned||data==null||!data.Enabled||DateTime.UtcNow<refreshRetry||healthFailures>0)return;
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool failed=false;
            for(int i=0;i<data.Profiles.Count;i++){
                var p=data.Profiles[i];
                if(string.IsNullOrEmpty(p.Url)||p.Minutes<=0||now-p.Updated<60L*p.Minutes)continue;
                try{Refresh(i);Notice="订阅更新成功。";}
                catch{failed=true;}
            }
            if(failed){refreshRetry=DateTime.UtcNow.AddMinutes(15);Notice="部分订阅更新失败，已保留原配置，15 分钟后重试。";}
        }
        public void Tick(){
            if(data==null||!data.Enabled||DateTime.UtcNow<retry)return;
            Waiting=false;
            try{
                if(core.Attach()){
                    bool ok=false;
                    try{ok=Ready;}catch(IOException){}catch(TimeoutException){}
                    if(ok){
                        if(started!=DateTime.MinValue&&DateTime.UtcNow-started>TimeSpan.FromMinutes(5)){policy=new RestartPolicy();started=DateTime.MinValue;}
                        healthFailures=0;return;
                    }
                    if(++healthFailures<3)return;
                    core.Stop();
                }
                if(ProxyCore.Occupied(Port)){Waiting=true;return;}
                core.Start(ProxyYaml.Render(data,Port),Port);started=DateTime.UtcNow;
                core.Restore(data.Current);healthFailures=0;
                if(system&&data.SystemProxy){
                    try{WindowsProxy.Switch(true,data.Bypass);}
                    catch{Notice="内核就绪。系统代理由其他程序管理或设置失败。";}
                }
                retry=DateTime.MinValue;
            }catch{
                retry=DateTime.UtcNow.AddSeconds(policy.DelaySeconds(TimeSpan.Zero));throw;
            }
        }
        public void Start(){
            var d=Copy();d.Enabled=true;Save(d);retry=DateTime.MinValue;Tick();
        }
        public void Stop(){
            if(!core.Attach()){var pending=Copy();pending.Enabled=false;Save(pending);Waiting=false;return;}
            bool restore=system&&WindowsProxy.Active;
            if(restore)WindowsProxy.Switch(false,data.Bypass);
            try{var d=Copy();d.Enabled=false;Save(d);core.Stop();Waiting=false;}
            catch{if(restore&&Owned)WindowsProxy.Switch(true,data.Bypass);throw;}
        }
        public void SetSystem(bool on){
            if(!system||!Ready)throw new InvalidOperationException();
            var d=Copy();d.SystemProxy=on;
            bool prior=WindowsProxy.Active;
            WindowsProxy.Switch(on,d.Bypass);
            try{Save(d);}catch{WindowsProxy.Switch(prior,data.Bypass);throw;}
        }
        public Dictionary<string,Selector> Groups(){return core.Groups();}
        public int DirectCount(){return core.DirectCount();}
        public bool UsesDirectList {get{return data!=null&&!string.IsNullOrEmpty(data.DirectUrl);}}
        public string Mode(){return core.Mode();}
        public void SetMode(string mode){
            var d=Copy();d.Mode=mode;d.Validate();
            core.SetMode(mode);
            try{Save(d);}catch{core.SetMode(data.Mode);throw;}
        }
        public void Select(string group,string node){
            var old=core.Groups()[group];if(!old.Options.Contains(node))throw new InvalidDataException();
            var d=Copy();d.Current.Selected[group]=node;
            core.Select(group,node);
            try{Save(d);}catch{core.Select(group,old.Now);throw;}
        }
    }
}
