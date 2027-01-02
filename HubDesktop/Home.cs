using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Profiles are private to the installation unless the owner opts in for that site.
// The marker contains no path or credentials. Never delete an external profile.
sealed class SocialProfiles {
    readonly string local,relay;
    internal SocialProfiles(string localFolder,string relayFolder){local=localFolder;relay=relayFolder;}
    static string Site(string source){
        switch(source){
            case "messenger":return "Messenger";
            case "threads":return "Threads";
            case "instagram":return "Instagram";
            default:throw new ArgumentException("source");
        }
    }
    string Marker(string source){return Path.Combine(local,Site(source)+".use-relay");}
    internal bool Shared(string source){return File.Exists(Marker(source));}
    internal string Folder(string source){
        string name=Site(source);
        if(!Shared(source))return Path.Combine(local,name);
        return Path.Combine(source=="messenger"?relay:Path.Combine(relay,"Meta"),name,"WebView");
    }
    internal void Forget(string source){
        if(Shared(source)){File.Delete(Marker(source));return;}
        string own=Path.Combine(local,Site(source));
        if(Directory.Exists(own))Directory.Delete(own,true);
    }
    internal bool InUse(string source){
        if(!Shared(source))return false;
        string name=source=="messenger"?@"Local\Relay.Messenger.Session.2":@"Local\Relay.Meta."+Site(source);
        try{
            Mutex other;
            if(!Mutex.TryOpenExisting(name,out other))return false;
            other.Dispose();
            return true;
        }catch(UnauthorizedAccessException){return true;}
    }
}

// App-owned data stays under Root. Optional external WebViews have a separate lifecycle.
static class AppHome {
    internal static readonly string Root=Path.GetFullPath(
        Environment.GetEnvironmentVariable("AGENT_HUB_HOME") is string&&Environment.GetEnvironmentVariable("AGENT_HUB_HOME")!=""
            ?Environment.GetEnvironmentVariable("AGENT_HUB_HOME")
            :Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentHub"));
    // AgentHub.exe sits in a folder beside the service's own files.
    internal static readonly string App=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
    internal static readonly string Desktop=Path.Combine(Root,"desktop");
    internal static readonly string Social=Path.Combine(Root,"social");
    internal static string Name {get{return @"Local\AgentHubDesktop:"+Root.Replace('\\','/').ToLowerInvariant();}}
    internal static int Port {get{
        int port;
        return Int32.TryParse(Environment.GetEnvironmentVariable("AGENT_HUB_PORT"),out port)&&port>1023&&port<65535?port:8780;
    }}
    internal static readonly SocialProfiles Profiles=new SocialProfiles(Social,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Relay"));
    internal static string Profile(string source){return Profiles.Folder(source);}
    // The LINE reader keeps one encrypted file below the folder it is given as LOCALAPPDATA.
    internal static string LineSession {get{return Path.Combine(Social,"Relay","LINE","session.dpapi");}}
    internal static string LineReader {get{return Path.Combine(App,"LineReader","LineReader.exe");}}
    internal static ProcessStartInfo LineCommand(string action){
        var start=new ProcessStartInfo(LineReader,action){
            WorkingDirectory=Path.GetDirectoryName(LineReader),UseShellExecute=false,CreateNoWindow=true,
            WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8
        };
        start.EnvironmentVariables["LOCALAPPDATA"]=Social;
        return start;
    }
    internal static bool SignedIn(string source){
        return source=="line"?File.Exists(LineSession):Directory.Exists(Path.Combine(Profile(source),"EBWebView","Default"));
    }
    internal static void Forget(string source){
        if(source!="line"){Profiles.Forget(source);return;}
        string folder=Path.GetDirectoryName(LineSession);
        if(Directory.Exists(folder))Directory.Delete(folder,true);
    }
}

// The owner's own answer, written by the page through the service. Without it nothing social is ever read.
sealed class Consent {
    readonly string file;
    DateTime stamp;
    bool answer;
    internal Consent(string path=null){file=path??Path.Combine(AppHome.Root,"data","settings.json");}
    // Taking consent back deletes history, drafts and sign-ins, so only a file that was read in full may say so.
    // A locked, empty, damaged or missing file keeps the last answer and is read again on the next call.
    internal bool Social(){
        try{
            var at=File.GetLastWriteTimeUtc(file);
            if(at==stamp)return answer;
            var all=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
            object agreed=null;
            if(all==null||all.TryGetValue("agreed",out agreed)&&agreed!=null&&!(agreed is Dictionary<string,object>))return answer;
            var map=agreed as Dictionary<string,object>;
            answer=map!=null&&map.ContainsKey("social")&&map["social"]!=null;
            stamp=at;
        }catch(IOException){}catch(UnauthorizedAccessException){}
         catch(ArgumentException){}catch(InvalidOperationException){}
        return answer;
    }
}

// The Hub's own service. It is a child of this window's program and ends with it: closing its input is the signal.
sealed class Service : IDisposable {
    Process child;
    volatile TaskCompletionSource<string> answer;
    bool handoff;
    internal int Pid {get{return Running?child.Id:0;}}
    // now: the owner asked, so the service need not have been quiet for a minute.
    internal async Task<bool> Reserve(string ticket,bool now=false){
        if(!Running||answer!=null)return false;
        var process=child;
        var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        answer=result;
        try{
            process.StandardInput.WriteLine((now?"now:":"reserve:")+ticket);
            if(await Task.WhenAny(result.Task,Task.Delay(3500))!=result.Task)return false;
            return process==child&&Running&&result.Task.Result=="reserved:"+ticket;
        }finally{answer=null;}
    }
    internal void Release(string ticket){
        try{if(Running)child.StandardInput.WriteLine("cancel:"+ticket);}
        catch(IOException){}catch(InvalidOperationException){}
    }
    internal void HandOff(){handoff=true;}
    readonly List<DateTime> starts=new List<DateTime>();
    internal string Problem;
    static string Python(){
        string own=Path.Combine(AppHome.App,"runtime","python.exe");
        if(File.Exists(own))return own;
        string chosen=Environment.GetEnvironmentVariable("AGENT_HUB_PYTHON");
        if(!String.IsNullOrEmpty(chosen)&&File.Exists(chosen))return chosen;
        // Running from the source folder: the first real python on PATH. The Store's stand-in only opens a shop page.
        return (Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(p=>p.Trim().Trim('"'))
            .Where(p=>p.Length>0&&p.IndexOf("WindowsApps",StringComparison.OrdinalIgnoreCase)<0&&p.IndexOfAny(Path.GetInvalidPathChars())<0)
            .Select(p=>Path.Combine(p,"python.exe")).FirstOrDefault(File.Exists);
    }
    internal bool Running {get{return child!=null&&!child.HasExited;}}
    internal static bool Healthy(int timeout=1400){
        try{
            var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+AppHome.Port+"/health");
            req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=timeout;req.ReadWriteTimeout=timeout;
            using(var resp=(HttpWebResponse)req.GetResponse())
            using(var s=new StreamReader(resp.GetResponseStream())){
                return resp.StatusCode==HttpStatusCode.OK&&resp.ContentLength<2048&&s.ReadToEnd().Contains("\"service\":\"agent-hub\"");
            }
        }catch(WebException){return false;}catch(IOException){return false;}
    }
    static bool Taken(){
        return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Any(e=>e.Port==AppHome.Port&&(e.Address.Equals(IPAddress.Loopback)||e.Address.Equals(IPAddress.Any)));
    }
    internal void Start(){
        if(Running)return;
        if(Taken()){
            // A copy started by hand is used as it is. Any other program on this port has to make room first.
            Problem=Healthy()?null:"連接埠 "+AppHome.Port+" 正被另一個程式使用。";
            return;
        }
        string server=Path.Combine(AppHome.App,"server.py"),python=Python();
        // Running from the source folder: there the service has a folder of its own.
        if(!File.Exists(server))server=Path.Combine(AppHome.App,"service","server.py");
        if(!File.Exists(server)||python==null){Problem="安裝不完整，請重新安裝 NovaHub。";return;}
        var now=DateTime.UtcNow;
        starts.RemoveAll(t=>now-t>TimeSpan.FromMinutes(10));
        if(starts.Count>=6){Problem="服務一直無法啟動，請看 "+Path.Combine(AppHome.Root,"service.log");return;}
        starts.Add(now);
        var info=new ProcessStartInfo(python,"-B \""+server+"\" --child"){
            WorkingDirectory=AppHome.App,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true
        };
        info.EnvironmentVariables["AGENT_HUB_HOME"]=AppHome.Root;
        info.EnvironmentVariables["AGENT_HUB_PORT"]=AppHome.Port.ToString();
        info.EnvironmentVariables["PYTHONUTF8"]="1";
        // Another program's Python settings must not change what this service loads.
        info.EnvironmentVariables.Remove("PYTHONHOME");
        if(python.StartsWith(AppHome.App,StringComparison.OrdinalIgnoreCase))info.EnvironmentVariables.Remove("PYTHONPATH");
        try{
            Directory.CreateDirectory(AppHome.Root);
            if(child!=null)child.Dispose();
            child=Process.Start(info);
            child.OutputDataReceived+=(sender,e)=>{
                var pending=answer;
                if(sender==child&&pending!=null&&e.Data!=null&&
                    (e.Data.StartsWith("reserved:")||e.Data.StartsWith("busy:")))pending.TrySetResult(e.Data);
            };
            child.BeginOutputReadLine();
            Problem=null;
        }catch(System.ComponentModel.Win32Exception){Problem="服務無法啟動，請重新安裝 NovaHub。";}
         catch(IOException){Problem="無法寫入 "+AppHome.Root;}catch(UnauthorizedAccessException){Problem="無法寫入 "+AppHome.Root;}
    }
    // Bring the service back after a crash. A copy that was already there is not ours to restart.
    internal void Keep(){if(child!=null&&child.HasExited)Start();}
    public void Dispose(){
        if(child==null)return;
        try{
            if(!child.HasExited){
                child.StandardInput.Close();
                if(!child.WaitForExit(9000)&&!handoff)child.Kill();
            }
        }catch(InvalidOperationException){}catch(IOException){}catch(System.ComponentModel.Win32Exception){}
        child.Dispose();child=null;
    }
}
