using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Security.Principal;

// The update helper leaves its result in one small file, usually while no Hub is running to show it.
static class InstallResult {
    sealed class Entry {public string from{get;set;} public string to{get;set;} public string state{get;set;} public string at{get;set;} public bool asked{get;set;}}
    static Entry Read(string folder){
        var last=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Entry>(File.ReadAllText(Path.Combine(folder,"last-install.json")));
        string seen=Path.Combine(folder,"last-install-seen");
        if(last==null||String.IsNullOrEmpty(last.at)||File.Exists(seen)&&File.ReadAllText(seen)==last.at)return null;
        HubRelease.Parse(last.from);HubRelease.Parse(last.to);
        return last;
    }
    static string Words(Entry last){
        switch(last.state){
            case "installed":return "已從 "+last.from+" 更新到 "+last.to;
            case "restored":return "上次更新到 "+last.to+" 未完成 · 已還原 "+last.from;
            case "shutdown-unconfirmed":return "上次未更新到 "+last.to+" · Hub 沒有及時結束";
            case "startup-unconfirmed":return "已安裝 "+last.to+" · 當時未確認啟動完成";
            default:return "上次更新到 "+last.to+" 未完成 · 請重新執行安裝檔";
        }
    }
    // A line for the update menu, or null. Every result is handed out once.
    internal static string Unseen(string folder){
        try{
            var last=Read(folder);
            if(last==null)return null;
            string text=Words(last);
            File.WriteAllText(Path.Combine(folder,"last-install-seen"),last.at);
            return text;
        }catch(Exception){return null;}
    }
    // The same line for one tip, when the owner asked for this update minutes ago. It stays in the menu as well.
    internal static string Requested(string folder,DateTime now){
        try{
            var last=Read(folder);
            string told=Path.Combine(folder,"last-install-told");
            if(last==null||!last.asked||File.Exists(told)&&File.ReadAllText(told)==last.at)return null;
            var age=now-DateTime.Parse(last.at,null,System.Globalization.DateTimeStyles.RoundtripKind);
            if(age.TotalMinutes<-1||age.TotalMinutes>15)return null;
            string text=Words(last);
            File.WriteAllText(told,last.at);
            return text;
        }catch(Exception){return null;}
    }
}

// All state transitions run on the desktop UI thread. Network reads and hashing do not.
sealed class DesktopUpdates : IDisposable {
    // Idle waits until nobody uses Hub. Asked is the owner's button. Anyway is the same after they agreed to lose something.
    enum Way {Idle,Asked,Anyway}
    readonly Form window;
    readonly Service service;
    readonly Func<Task<List<string>>> unfinished;
    readonly Action<string,Action> tell;
    readonly Func<bool> canExit;
    readonly Func<Task<bool>> pageIdle,canAsk;
    readonly Action exit,record;
    readonly Timer timer=new Timer{Interval=15000};
    readonly ToolStripMenuItem enabled=new ToolStripMenuItem("閒置時自動更新");
    readonly ToolStripMenuItem update=new ToolStripMenuItem("立即更新");
    readonly ToolStripMenuItem info=new ToolStripMenuItem("尚未檢查"){Enabled=false};
    readonly ToolStripMenuItem last=new ToolStripMenuItem(){Enabled=false,Visible=false};
    readonly ContextMenuStrip menu;
    readonly Stopwatch hidden=Stopwatch.StartNew();
    readonly string current;
    DateTime next=DateTime.MinValue;
    string state="waiting",lastCheck;
    string staging,tipped;
    HubRelease pending;
    bool busy,disposed;
    int looks;
    int epoch;
    bool On {get{return !disposed&&enabled.Checked&&File.Exists(InstalledHub.Flag);}}
    internal DesktopUpdates(Form window,ContextMenuStrip menu,Service service,Func<bool> canExit,Func<Task<bool>> pageIdle,
        Func<Task<bool>> canAsk,Func<Task<List<string>>> unfinished,Action<string,Action> tell,Action exit,Action record){
        this.window=window;this.menu=menu;this.service=service;this.canExit=canExit;this.pageIdle=pageIdle;this.canAsk=canAsk;
        this.unfinished=unfinished;this.tell=tell;this.exit=exit;this.record=record;
        try{
            if(!String.Equals(AppHome.Root,InstalledHub.Home,StringComparison.OrdinalIgnoreCase)||
               InstalledHub.Below(InstalledHub.Home,AppHome.App)||InstalledHub.Below(AppHome.App,InstalledHub.Home)||
               new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return;
            string version=InstalledHub.Registered(AppHome.App);
            HubRelease.Parse(version);
            current=version;
            var group=new ToolStripMenuItem("軟體更新 · "+current);
            group.DropDownItems.AddRange(new ToolStripItem[]{last,info,update,enabled});
            group.DropDownOpening+=delegate{last.Text=InstallResult.Unseen(InstalledHub.Folder);last.Visible=!String.IsNullOrEmpty(last.Text);};
            menu.Items.Insert(2,group);
            enabled.Checked=File.Exists(InstalledHub.Flag);
            update.Click+=delegate{Tick(true);};
            enabled.Click+=delegate{Toggle();};
            timer.Tick+=delegate{Announce();Tick(false);};
#if UPDATE_TEST
            timer.Interval=1000;
            Action clicked=null;
            this.tell=(text,click)=>{File.AppendAllText(Path.Combine(InstalledHub.Home,"told.txt"),text+"\n");clicked=click;tell(text,click);};
            timer.Tick+=delegate{
                string press=Path.Combine(InstalledHub.Home,"press-update"),tip=Path.Combine(InstalledHub.Home,"press-tip");
                if(File.Exists(press)){File.Delete(press);update.PerformClick();}
                if(File.Exists(tip)&&clicked!=null){File.Delete(tip);clicked();}
            };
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
        update.Text=pending==null?"立即更新":"立即更新到 "+pending.Number;
    }
    // The helper writes the result shortly after this program started.
    void Announce(){
        if(looks>=40)return;
        looks++;
        string text=InstallResult.Requested(InstalledHub.Folder,DateTime.UtcNow);
        if(text==null)return;
        looks=40;tell(text,null);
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
    // What the owner has to agree to lose, or null while Hub cannot close.
    async Task<List<string>> Losses(){
        var found=await unfinished();
        if(found==null||service.Pid==0)return null;
        // A short request of the page itself is over in a moment.
        bool free=false;
        for(int i=0;i<4&&!free;i++){
            if(i>0)await Task.Delay(700);
            string ticket=Guid.NewGuid().ToString("N");
            free=await service.Reserve(ticket,true);
            service.Release(ticket);
        }
        if(!free)found.Add("還有背景工作，例如 AI 回覆、待確認操作或檔案上傳");
        return found;
    }
    // Each new version is offered once. After that it waits for the button or for an idle moment.
    static string Offered {get{return Path.Combine(InstalledHub.Folder,"offered-version");}}
    static bool New(HubRelease release){
        return !File.Exists(Offered)||File.ReadAllText(Offered).Trim()!=release.Number;
    }
    internal void Opened(){if(pending!=null&&!busy&&On)Tick(false);}
    // While the owner is elsewhere, one notification says the same. A click on it is the button.
    void Offer(HubRelease release){
        if(tipped==release.Number||!New(release)||Form.ActiveForm==window)return;
        tipped=release.Number;
        tell("有新版 "+release.Number+"，點這裡立即更新。",()=>Tick(true));
    }
    internal static string Question(string version,bool found,List<string> losses){
        string cut=losses.Count==0?"":"現在更新會中斷這些項目：\n\n・"+String.Join("\n・",losses)+"\n\n";
        return found?"有新版 "+version+"，要立即更新嗎？\n\n"+cut+"NovaHub 會關閉並自動重新開啟。\n選「否」的話，會等你收起視窗、閒置時再自動安裝。":
            cut+"仍要更新到 "+version+" 並重新開啟嗎？";
    }
    // found: Hub itself found this version. Otherwise the owner pressed the button, and only losses need a question. Null: not now.
    async Task<Way?> Ask(HubRelease release,bool found){
        var losses=await Losses();
        if(disposed||losses==null&&found)return null;
        if(losses==null){
            Set("available","有新版 "+release.Number+" · 目前無法關閉 NovaHub");
            tell("目前無法關閉 NovaHub 來更新，請稍後再按一次「立即更新」。",null);
            return null;
        }
        if(!found&&losses.Count==0)return Way.Asked;
        // The checks above took a moment. Do not open over a message that was started meanwhile.
        if(found&&!await canAsk())return null;
        var answer=MessageBox.Show(window.Visible?window:null,Question(release.Number,found,losses),"更新 NovaHub",MessageBoxButtons.YesNo,
            losses.Count==0?MessageBoxIcon.Question:MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
        if(disposed)return null;
        Directory.CreateDirectory(InstalledHub.Folder);
        File.WriteAllText(Offered,release.Number);
        if(answer==DialogResult.Yes)return losses.Count==0?Way.Asked:Way.Anyway;
        Set("available","有新版 "+release.Number+" · 尚未安裝");
        return null;
    }
    async Task<bool> MayClose(Way way){
        if(way==Way.Idle)return Quiet()&&await pageIdle()&&Quiet();
        var found=await unfinished();
        return found!=null&&(way==Way.Anyway||found.Count==0);
    }
    async void Tick(bool manual){
        if(disposed||busy||current==null||(!manual&&!On))return;
        busy=true;update.Enabled=false;enabled.Enabled=!manual;int generation=epoch;var way=Way.Idle;
        try{
            if(manual||DateTime.UtcNow>=next){
                Set("checking","正在檢查 GitHub 正式版…");
                HubRelease newer=await Task.Run(()=>HubRelease.Check(current));
                if(disposed||generation!=epoch)return;
                lastCheck=DateTime.UtcNow.ToString("o");next=DateTime.UtcNow.AddHours(6);
                if(pending==null||newer==null||newer.Setup.digest!=pending.Setup.digest||newer.Number!=pending.Number)Discard();
                pending=newer;
                if(newer==null){
                    Set("current","已是最新版 · "+DateTime.Now.ToString("MM/dd HH:mm"));
                    if(manual)tell(current+" 已經是最新版。",null);
                    return;
                }
            }
            var release=pending;
            if(release==null||!manual&&!On)return;
            if(!manual){
                string blocked=Path.Combine(InstalledHub.Folder,"failed-version");
                if(File.Exists(blocked)&&File.ReadAllText(blocked).Trim()==release.Number){
                    Set("blocked","上次更新到 "+release.Number+" 未完成 · 可按「立即更新」重試");return;
                }
                if(New(release)&&await canAsk()){
                    var answer=await Ask(release,true);
                    if(generation!=epoch)return;
                    if(answer!=null){manual=true;enabled.Enabled=false;way=answer.Value;}
                }
            }else{
                var answer=await Ask(release,false);
                if(answer==null||generation!=epoch)return;
                way=answer.Value;
            }
            if(manual)tell((staging==null?"正在下載 ":"正在更新到 ")+release.Number+"，完成後 NovaHub 會自動重新開啟。",null);
            else{
                if(!Quiet()){
                    Offer(release);
                    Set("deferred","有新版 "+release.Number+(window.Visible||canExit()?" · 按 X 收起視窗，2 分鐘後自動安裝":" · 等登入或側欄網站關閉後安裝"));return;
                }
                if(!await pageIdle()||!Quiet()){Set("deferred","有新版 "+release.Number+" · 等草稿或開著的視窗處理完後安裝");return;}
            }
            if(staging==null){
                Set("downloading","正在下載與驗證 "+release.Number);
                Directory.CreateDirectory(InstalledHub.Folder);
                InstalledHub.Regular(InstalledHub.Folder);
                string path=Path.Combine(InstalledHub.Folder,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(path);staging=path;
                await Task.Run(()=>release.Download(Path.Combine(path,"setup.exe")));
                if(disposed||generation!=epoch||!manual&&!On){Discard();return;}
            }
            if(!manual&&!Quiet())return;
            Set("installing","正在安裝 "+release.Number+" · NovaHub 會自動重新開啟");
            if(await HandOff(release,generation,way))return;
            Set("deferred","有新版 "+release.Number+" · 等 AI 工作、上傳或草稿完成後安裝");
            if(manual)tell("剛才有新的工作或草稿，所以還沒更新。完成後請再按一次「立即更新」。",null);
        }catch(Exception){
            Discard();pending=null;next=generation==epoch?DateTime.UtcNow.AddMinutes(45):DateTime.MinValue;
            if(generation==epoch)Set("error","無法檢查或驗證更新 · 保留目前版本");
            if(manual&&!disposed)tell("無法下載或驗證更新，請確認網路後再試一次。目前版本沒有變更。",null);
        }finally{
            busy=false;
            if(!disposed)update.Enabled=enabled.Enabled=true;
            if(disposed||generation!=epoch)Discard();
        }
    }
    async Task<bool> HandOff(HubRelease release,int generation,Way way){
        int child=service.Pid;
        if(child==0||way==Way.Idle&&!Quiet()||InstalledHub.Registered(AppHome.App)!=current)return false;
        string ticket=Guid.NewGuid().ToString("N");
        var elapsed=Stopwatch.StartNew();
        bool sent=false;
        try{
            if(!await service.Reserve(ticket,way!=Way.Idle)&&way!=Way.Anyway||
               way==Way.Idle&&!Quiet()||generation!=epoch||child!=service.Pid)return false;
            sent=await Send(release,generation,child,elapsed,way);
            return sent;
        }finally{if(!sent)service.Release(ticket);}
    }
    async Task<bool> Send(HubRelease release,int generation,int child,Stopwatch elapsed,Way way){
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
                p.StandardInput.WriteLine(Process.GetCurrentProcess().Id+"|"+child+"|"+current+"|"+release.Number+"|"+release.Setup.digest.Substring(7)+"|"+
                    (way==Way.Idle?"idle":window.Visible?"show":"asked"));
                var ready=p.StandardOutput.ReadLineAsync();
                if(await Task.WhenAny(ready,Task.Delay(15000))!=ready||ready.Result!="ready")throw new IOException();
                if(!await MayClose(way)||generation!=epoch||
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
