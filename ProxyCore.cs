using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Workbench {
    internal sealed class Selector {
        public string Now;
        public string[] Options;
    }
    internal sealed class ProxyCore {
        const string Digest="C9FD94DDD922BBF0151D046F3B3DB4F4BE02DA9F8BFC32CF288ACDE0CD507F27";
        static readonly string Binary=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mihomo.exe");
        readonly string root,pipe;
        Process child;
        public ProxyCore(string directory,string name){root=directory;pipe=name;}
        public bool Alive {get{return child!=null&&!child.HasExited;}}
        public int Pid {get{return Alive?child.Id:0;}}
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle,out int pid);
        static void Verify(string path){
            using(var hash=SHA256.Create())using(var stream=File.OpenRead(path))
                if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=Digest)throw new InvalidDataException();
        }
        public static bool Handshake(int port){
            try{
                using(var tcp=new TcpClient()){
                    if(!tcp.ConnectAsync(IPAddress.Loopback,port).Wait(500))return false;
                    tcp.ReceiveTimeout=1200;tcp.SendTimeout=1200;
                    var s=tcp.GetStream();s.Write(new byte[]{5,1,0},0,3);
                    return s.ReadByte()==5&&s.ReadByte()==0;
                }
            }catch{return false;}
        }
        public static bool Occupied(int port){
            var ip=System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
            return ip.GetActiveTcpListeners().Concat(ip.GetActiveUdpListeners()).Any(endpoint=>endpoint.Port==port);
        }
        NamedPipeClientStream Connect(int timeout){
            var stream=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
            try{
                stream.Connect(timeout);int pid;
                if(!GetNamedPipeServerProcessId(stream.SafePipeHandle,out pid))throw new IOException();
                if(!Alive){
                    var candidate=Process.GetProcessById(pid);
                    try{Verify(candidate.MainModule.FileName);}
                    catch{candidate.Dispose();throw;}
                    if(child!=null)child.Dispose();
                    child=candidate;
                }
                if(Pid!=pid)throw new IOException();
                return stream;
            }catch{stream.Dispose();throw;}
        }
        public bool Attach(){
            if(Alive)return true;
            try{using(Connect(60))return true;}catch(TimeoutException){return false;}
        }
        Process Launch(string text,bool test){
            Directory.CreateDirectory(root);Verify(Binary);
            var start=new ProcessStartInfo(Binary,"-d "+NativeProcess.Quote(root)+" -f - "+(test?"-t":"-ext-ctl-pipe "+NativeProcess.Quote(@"\\.\pipe\"+pipe))){
                WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true
            };
            foreach(string k in start.EnvironmentVariables.Keys.Cast<string>().ToArray())
                if(k.StartsWith("CLASH_",StringComparison.OrdinalIgnoreCase)||k=="SKIP_SAFE_PATH_CHECK"||k=="SAFE_PATHS")start.EnvironmentVariables.Remove(k);
            start.EnvironmentVariables["LISTEN_NAMEDPIPE_SDDL"]="D:P(A;;GA;;;"+WindowsIdentity.GetCurrent().User.Value+")";
            if(test){start.RedirectStandardOutput=true;start.RedirectStandardError=true;}
            var p=Process.Start(start);
            try{
                if(test){p.BeginOutputReadLine();p.BeginErrorReadLine();}
                byte[] data=Encoding.UTF8.GetBytes(text);
                using(var input=p.StandardInput.BaseStream){if(!input.WriteAsync(data,0,data.Length).Wait(8000))throw new TimeoutException();}
                return p;
            }catch{Kill(p);throw;}
        }
        public void Validate(string text){
            using(var p=Launch(text,true)){
                if(!p.WaitForExit(20000)){Kill(p);throw new TimeoutException();}
                if(p.ExitCode!=0)throw new InvalidDataException();
            }
        }
        public void Start(string text,int port){
            if(Attach()||Occupied(port))throw new IOException();
            if(child!=null){child.Dispose();child=null;}
            child=Launch(text,false);
            try{
                var watch=Stopwatch.StartNew();
                while(Alive&&watch.ElapsedMilliseconds<24000){
                    try{if(Healthy(port))return;}catch(TimeoutException){}catch(IOException){}
                    Thread.Sleep(120);
                }
                throw new IOException();
            }catch{Stop();throw;}
        }
        static void Kill(Process p){if(p!=null&&!p.HasExited){p.Kill();if(!p.WaitForExit(5000))throw new IOException();}}
        public void Stop(){if(child!=null){Kill(child);child.Dispose();child=null;}}
        public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=48*1024*1024,RecursionLimit=48};}
        // HTTP/1.0 returns a close-delimited body even for large proxy lists.
        Dictionary<string,object> Call(string method,string path,object payload,int timeout){
            using(var stream=Connect(500)){
                var work=Task.Run(()=>{
                    byte[] body=payload==null?new byte[0]:Encoding.UTF8.GetBytes(Json().Serialize(payload));
                    string head=method+" "+path+" HTTP/1.0\r\nHost: localhost\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: "+body.Length+"\r\n\r\n";
                    byte[] header=Encoding.ASCII.GetBytes(head);stream.Write(header,0,header.Length);
                    if(body.Length>0)stream.Write(body,0,body.Length);
                    using(var reader=new StreamReader(stream,Encoding.UTF8)){
                        string status=reader.ReadLine();
                        if(status==null||!status.StartsWith("HTTP/1.")||status.Length<12||status[9]!='2')throw new IOException();
                        string line;while((line=reader.ReadLine())!=null&&line.Length>0){}
                        if(method!="GET")return null;
                        return Json().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                    }
                });
                try{if(!work.Wait(timeout))throw new TimeoutException();return work.Result;}
                catch(AggregateException){throw new IOException();}
            }
        }
        Dictionary<string,object> Config(){return Call("GET","/configs",null,2500);}
        public bool Healthy(int port){
            var cfg=Config();
            return Convert.ToInt32(cfg["mixed-port"])==port&&!(bool)cfg["allow-lan"]&&Handshake(port);
        }
        public string Mode(){return (string)Config()["mode"];}
        public int DirectCount(){
            var providers=(Dictionary<string,object>)Call("GET","/providers/rules",null,3000)["providers"];
            object direct;
            return providers.TryGetValue("cn-direct",out direct)?Convert.ToInt32(((Dictionary<string,object>)direct)["ruleCount"]):0;
        }
        public void SetMode(string mode){Call("PATCH","/configs",new{mode},3000);}
        public void Reload(string text){Call("PUT","/configs",new{payload=text},30000);}
        public Dictionary<string,Selector> Groups(){
            var items=(Dictionary<string,object>)Call("GET","/proxies",null,6000)["proxies"];
            var groups=new Dictionary<string,Selector>();
            foreach(var pair in items){
                var item=(Dictionary<string,object>)pair.Value;
                if((string)item["type"]!="Selector")continue;
                groups.Add(pair.Key,new Selector{Now=(string)item["now"],Options=((System.Collections.IEnumerable)item["all"]).Cast<string>().ToArray()});
            }
            return groups;
        }
        public void Select(string group,string node){
            if(group=="."||group==".."||string.IsNullOrEmpty(group))throw new InvalidDataException();
            Call("PUT","/proxies/"+Uri.EscapeDataString(group),new{name=node},5000);
        }
        public void Restore(ProxyProfile profile){
            var groups=Groups();
            foreach(var item in profile.Selected){
                Selector s;
                if(groups.TryGetValue(item.Key,out s)&&s.Now!=item.Value&&s.Options.Contains(item.Value))Select(item.Key,item.Value);
            }
        }
    }
}
