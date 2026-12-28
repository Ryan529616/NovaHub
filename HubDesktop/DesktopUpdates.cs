using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Security.Principal;

// All state transitions run on the desktop UI thread. Network reads and hashing do not.
sealed class DesktopUpdates : IDisposable {
    readonly Service service;
    readonly Func<bool> canExit;
    readonly Func<Task<bool>> pageIdle;
    readonly Action exit,record;
    readonly Timer timer=new Timer{Interval=15000};
    readonly ToolStripMenuItem enabled=new ToolStripMenuItem("閒置時自動更新");
    readonly ToolStripMenuItem check=new ToolStripMenuItem("立即檢查更新");
    readonly ToolStripMenuItem info=new ToolStripMenuItem("尚未檢查"){Enabled=false};
    readonly ContextMenuStrip menu;
    readonly Stopwatch hidden=Stopwatch.StartNew();
    readonly string current;
    DateTime next=DateTime.MinValue;
    string state="waiting",lastCheck;
    string staging;
    HubRelease pending;
    bool busy,disposed;
    int epoch;
    bool On {get{return !disposed&&enabled.Checked&&File.Exists(InstalledHub.Flag);}}
    internal DesktopUpdates(ContextMenuStrip menu,Service service,Func<bool> canExit,Func<Task<bool>> pageIdle,Action exit,Action record){
        this.menu=menu;this.service=service;this.canExit=canExit;this.pageIdle=pageIdle;this.exit=exit;this.record=record;
        try{
            if(!String.Equals(AppHome.Root,InstalledHub.Home,StringComparison.OrdinalIgnoreCase)||
               InstalledHub.Below(InstalledHub.Home,AppHome.App)||InstalledHub.Below(AppHome.App,InstalledHub.Home)||
               new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return;
            string version=InstalledHub.Registered(AppHome.App);
            HubRelease.Parse(version);
            current=version;
            var group=new ToolStripMenuItem("軟體更新 · "+current);
            group.DropDownItems.AddRange(new ToolStripItem[]{info,check,enabled});
            menu.Items.Insert(2,group);
            enabled.Checked=File.Exists(InstalledHub.Flag);
            check.Click+=delegate{Tick(true);};
            enabled.Click+=delegate{Toggle();};
            timer.Tick+=delegate{Tick(false);};
#if UPDATE_TEST
            timer.Interval=1000;
#endif
            if(!enabled.Checked)Set("off","自動更新已關閉");
        }catch(Exception){state="unavailable";}
    }
    internal object Status(){return new {enabled=On,version=current,state,lastCheck,available=pending==null?null:pending.Number};}
    internal void VisibilityChanged(){hidden.Restart();}
    internal void Start(){if(current!=null)timer.Start();}
    void Set(string code,string label){
        if(disposed)return;
        state=code;info.Text=label;record();
    }
    void Toggle(){
        try{
            Directory.CreateDirectory(InstalledHub.Folder);
            if(enabled.Checked)File.Delete(InstalledHub.Flag);
            else File.WriteAllText(InstalledHub.Flag,"1");
            epoch++;enabled.Checked=File.Exists(InstalledHub.Flag);pending=null;next=DateTime.MinValue;
            if(!busy)Discard();
            Set(On?"waiting":"off",On?"即將檢查更新":"自動更新已關閉");
            if(On)Tick(false);
        }catch(Exception){Set("error","無法儲存自動更新設定");}
    }
    bool Quiet(){
#if UPDATE_TEST
        const int seconds=3;
#else
        const int seconds=120;
#endif
        return On&&hidden.Elapsed.TotalSeconds>=seconds&&!menu.Visible&&canExit();
    }
    // Only remove the two fixed files that this check created.
    void Discard(){
        string path=staging;staging=null;
        if(path==null)return;
        try{
            InstalledHub.Regular(path);
            File.Delete(Path.Combine(path,"setup.exe"));
            File.Delete(Path.Combine(path,"apply.exe"));
            Directory.Delete(path,false);
        }catch(Exception){}
    }
    async void Tick(bool manual){
        if(disposed||busy||current==null||(!manual&&!On))return;
        busy=true;check.Enabled=false;int generation=epoch;
        try{
            if(manual||DateTime.UtcNow>=next){
                Set("checking","正在檢查 GitHub 正式版…");
                HubRelease newer=await Task.Run(()=>HubRelease.Check(current));
                if(disposed||generation!=epoch)return;
                lastCheck=DateTime.UtcNow.ToString("o");next=DateTime.UtcNow.AddHours(6);
                if(pending==null||newer==null||newer.Setup.digest!=pending.Setup.digest||newer.Number!=pending.Number)Discard();
                pending=newer;
                if(newer==null){Set("current","已是最新版 · "+DateTime.Now.ToString("MM/dd HH:mm"));return;}
                if(!On){Set("available","已有 "+pending.Number+" · 勾選自動更新即可套用");return;}
            }
            var release=pending;
            if(release==null||!On)return;
            string blocked=Path.Combine(InstalledHub.Folder,"failed-version");
            if(File.Exists(blocked)&&File.ReadAllText(blocked).Trim()==release.Number){
                Set("blocked","更新未完成 · 已暫停 "+release.Number+"，請檢查安裝");return;
            }
            if(!Quiet()){Set("deferred",release.Number+" · 等待收回系統匣滿 2 分鐘並結束登入");return;}
            if(!await pageIdle()||!Quiet()){Set("deferred",release.Number+" · 等待草稿或操作完成");return;}
            if(staging==null){
                Set("downloading","正在下載與驗證 "+release.Number);
                Directory.CreateDirectory(InstalledHub.Folder);
                InstalledHub.Regular(InstalledHub.Folder);
                string path=Path.Combine(InstalledHub.Folder,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(path);staging=path;
                await Task.Run(()=>release.Download(Path.Combine(path,"setup.exe")));
                if(disposed||generation!=epoch||!On){Discard();return;}
            }
            if(!Quiet())return;
            if(!await HandOff(release,generation))Set("deferred",release.Number+" · 等待背景工作、上傳或草稿完成");
        }catch(Exception){
            Discard();pending=null;next=generation==epoch?DateTime.UtcNow.AddMinutes(45):DateTime.MinValue;
            if(generation==epoch)Set("error","無法檢查或驗證更新 · 保留目前版本");
        }finally{
            busy=false;
            if(!disposed)check.Enabled=true;
            if(disposed||generation!=epoch)Discard();
        }
    }
    async Task<bool> HandOff(HubRelease release,int generation){
        int child=service.Pid;
        if(child==0||!Quiet()||InstalledHub.Registered(AppHome.App)!=current)return false;
        string ticket=Guid.NewGuid().ToString("N");
        var elapsed=Stopwatch.StartNew();
        bool sent=false;
        try{
            if(!await service.Reserve(ticket)||!Quiet()||generation!=epoch||child!=service.Pid)return false;
            sent=await Send(release,generation,child,elapsed);
            return sent;
        }finally{if(!sent)service.Release(ticket);}
    }
    async Task<bool> Send(HubRelease release,int generation,int child,Stopwatch elapsed){
        string path=staging,worker=Path.Combine(path,"apply.exe");
        if(File.Exists(worker))File.Delete(worker);
        using(var src=typeof(DesktopUpdates).Assembly.GetManifestResourceStream("hub-updater.exe"))
        using(var dest=new FileStream(worker,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(dest);
        var start=new ProcessStartInfo(worker){
            UseShellExecute=false,WorkingDirectory=path,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true
        };
        using(var p=Process.Start(start)){
            try{
                p.StandardInput.WriteLine(Process.GetCurrentProcess().Id+"|"+child+"|"+current+"|"+release.Number+"|"+release.Setup.digest.Substring(7));
                var ready=p.StandardOutput.ReadLineAsync();
                if(await Task.WhenAny(ready,Task.Delay(15000))!=ready||ready.Result!="ready")throw new IOException();
                if(!Quiet()||generation!=epoch||!await pageIdle()||!Quiet()||generation!=epoch||
                   child!=service.Pid||elapsed.Elapsed.TotalSeconds>=21||InstalledHub.Registered(AppHome.App)!=current)return false;
                p.StandardInput.WriteLine("apply");
                staging=null;
                service.HandOff();exit();
                return true;
            }finally{
                try{p.StandardInput.Close();}catch(IOException){}
            }
        }
    }
    public void Dispose(){disposed=true;timer.Dispose();if(!busy)Discard();}
}
