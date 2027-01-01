using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

// Draw only while the first local document is being prepared. A delayed
// service must never delay the form or hold the first usable frame back.
sealed class StartupNotice : Label {
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
    readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=16};
    readonly Stopwatch elapsed=new Stopwatch();
    const string Loading="正在連接 NovaHub…";
    public StartupNotice(){
        Dock=DockStyle.Fill;Text=Loading;TextAlign=ContentAlignment.MiddleCenter;
        DoubleBuffered=true;
        tick.Tick+=delegate{
            if(!Visible||Text!=Loading||elapsed.ElapsedMilliseconds>=240)tick.Stop();
            Invalidate();
        };
    }
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);
        tick.Stop();
        int enabled;
        if(Visible&&Text==Loading&&!elapsed.IsRunning&&!SystemInformation.HighContrast&&
           SystemParametersInfo(0x1042,0,out enabled,0)&&enabled!=0){
            elapsed.Start();tick.Start();
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        if(Text!=Loading||Parent==null){base.OnPaint(e);return;}
        var window=FindForm();
        float dpi=e.Graphics.DpiX/96f;
        double rest=tick.Enabled?Math.Pow(Math.Max(0,1-elapsed.ElapsedMilliseconds/240.0),3):0;
        int center=Height/2+(int)(9*dpi*rest),size=(int)(48*dpi);
        if(window!=null&&window.Icon!=null)
            e.Graphics.DrawIcon(window.Icon,new Rectangle((Width-size)/2,center-size-6,size,size));
        var align=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix;
        using(var heading=new Font("Segoe UI",16,FontStyle.Bold)){
            TextRenderer.DrawText(e.Graphics,"NovaHub",heading,new Rectangle(0,center,Width,(int)(38*dpi)),ForeColor,align);
        }
        int half=(int)(46*dpi*(1-rest));
        if(half>0)using(var brush=new SolidBrush(SystemInformation.HighContrast?ForeColor:Color.FromArgb(115,103,230)))
            e.Graphics.FillRectangle(brush,Width/2-half,center+(int)(48*dpi),half*2,Math.Max(2,(int)(2*dpi)));
    }
    protected override void Dispose(bool disposing){if(disposing)tick.Dispose();base.Dispose(disposing);}
}

sealed partial class Desktop : Form {
#if FIXTURE
    const string NameKey=@"Local\AgentHubTestDesktop";
    static readonly string Home="http://127.0.0.1:48764/";
    static readonly string Data=Path.Combine(Path.GetTempPath(),"AgentHubTest-"+Process.GetCurrentProcess().Id);
#else
    static readonly string NameKey=AppHome.Name;
    static readonly string Home="http://127.0.0.1:"+AppHome.Port+"/";
    static readonly string Data=AppHome.Desktop;
#endif
    static readonly Uri Origin=new Uri(Home);
    static readonly string AppPath=Application.ExecutablePath;
    static readonly Regex Signal=new Regex(@"\Ahub-v1:(loading|down|ready):([0-9]{1,9})\z");
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int show);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);
    const int ImmersiveDark=20,CaptionColor=35,CaptionText=36;
    bool darkFrame;
    int badgeStyles;
    string frameTheme="default",frameColor="";
    bool frameApplied,frameVerified;
    void ApplyFrame(bool dark){
        darkFrame=dark;
        if(!IsHandleCreated||closing)return;
        bool contrast=SystemInformation.HighContrast;
        frameTheme=contrast?"contrast":dark?"dark":"light";
        var caption=dark?Color.FromArgb(22,26,42):Color.FromArgb(42,51,80);
        frameColor=contrast?"system":ColorTranslator.ToHtml(caption);
        BackColor=contrast?SystemColors.Window:dark?Color.FromArgb(28,31,44):Color.FromArgb(242,245,252);
        notice.ForeColor=contrast?SystemColors.WindowText:dark?Color.WhiteSmoke:Color.FromArgb(34,43,70);
        int buttons=contrast?0:1,bg=contrast?-1:ColorTranslator.ToWin32(caption),
            fg=contrast?-1:ColorTranslator.ToWin32(Color.FromArgb(244,246,255));
        frameVerified=frameApplied=false;
        try{
            DwmSetWindowAttribute(Handle,ImmersiveDark,ref buttons,4);
            int set=DwmSetWindowAttribute(Handle,CaptionColor,ref bg,4);
            int text=DwmSetWindowAttribute(Handle,CaptionText,ref fg,4);
            frameApplied=set==0&&text==0;
            int current;
            frameVerified=frameApplied&&DwmGetWindowAttribute(Handle,CaptionColor,out current,4)==0&&current==bg;
        }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string value);
    static readonly int TaskbarReady=RegisterWindowMessage("TaskbarButtonCreated");
    readonly EventWaitHandle open,quit;
    readonly System.Windows.Forms.Timer signals=new System.Windows.Forms.Timer{Interval=120};
    readonly StartupNotice notice=new StartupNotice();
    readonly Indicators indicators;
    readonly SocialNotifications social=new SocialNotifications(Data,true);
    readonly Consent consent=new Consent();
    readonly Service service=new Service();
#if !FIXTURE
    DesktopUpdates updates;
#endif
    InboxSources inboxSources;
    Form signIn;
    PersonalWeb personal;
    int personalCheck;
    bool personalEnglish;
    void PersonalState(string reason=null){
        if(web==null||closing||!loaded||!Local(web.Source))return;
        try{
            web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{
                type="hub-personal-v1",reason,
                unread=personal==null?null:personal.Unread,
                custom=personal==null?null:personal.ExtraSites,
                active=personal==null||personal.Collapsed?null:personal.Current,
                opened=personal==null?new string[0]:personal.Opened,
                sites=personal==null?new string[0]:personal.Installed
            }));
        }catch(COMException){}catch(InvalidOperationException){}
    }
    async void PersonalCommand(string key,bool english){
        if(closing||!loaded||web==null||!Local(web.Source))return;
        personalEnglish=english;
        bool refresh=key=="list";
        if(!refresh&&(!PersonalWeb.ValidKey(key)||!Visible||!indicators.Foreground))return;
        int ticket=++personalCheck;
        var ownerView=web;
        try{
            var catalog=await PersonalWeb.GetCatalog(Home);
            if(closing||ticket!=personalCheck||!loaded||web!=ownerView||!Local(web.Source))return;
            if(personal==null)personal=new PersonalWeb(this,PersonalLayout,s=>PersonalCommand(s,personal.English));
            personal.English=english;
            personal.changed=PersonalLayout;
            personal.selected=PersonalSelection;
            personal.ApplyCatalog(catalog);
            if(refresh){PersonalState();Record();return;}
            if(!Visible||!indicators.Foreground||signIn!=null){PersonalState("busy");return;}
            if(!catalog.sites.Contains(key)){PersonalState("disabled");return;}
            personal.SelectSite(key);
        }catch(Exception){if(!closing&&ticket==personalCheck)PersonalState("unavailable");}
    }
    void PersonalLayout(){LayoutView();PersonalState();}
    void PersonalSelection(string site,string ticket,string selection){
        if(!loaded||closing||!Visible||!Local(web.Source))return;
        web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{
            type="hub-excerpt-v1",site,ticket,selection
        }));
    }
    bool agreed;
    readonly System.Windows.Forms.Timer socialTimer=new System.Windows.Forms.Timer{Interval=3000};
    int hubCount,socialDisplayed=-1;
    CoreWebView2Controller controller;
    CoreWebView2 web;
    bool closing,connecting,loaded;
    string status="loading";
    int activations;
    Desktop(EventWaitHandle show,EventWaitHandle stop){
        open=show;quit=stop;
        Text="NovaHub";Icon=Icon.ExtractAssociatedIcon(AppPath);
        AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterScreen;
        Rectangle area=Screen.PrimaryScreen.WorkingArea;
        MinimumSize=new Size(420,480);
        ClientSize=new Size(Math.Min(1200,area.Width*9/10),Math.Min(820,area.Height*9/10));
        Controls.Add(notice);
        curtain.Visible=false;
        curtain.Click+=delegate{if(privacy)Shield();};
        Controls.Add(curtain);
        var handle=Handle;
        bool dark=false;
        try{dark=Object.Equals(Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0);}
        catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(IOException){}
        ApplyFrame(dark);
        HandleCreated+=delegate{ApplyFrame(darkFrame);};
        SystemColorsChanged+=delegate{ApplyFrame(darkFrame);};
        indicators=new Indicators(this,ShowHub,Retry,ExitUI,OpenTip,social.Note,Data);
#if !FIXTURE
        updates=new DesktopUpdates(this,indicators.Menu,service,CanUpdate,PageIdle,CanAsk,Unfinished,indicators.Tell,ExitUI,Record);
        Activated+=delegate{updates.Opened();};
        VisibleChanged+=delegate{updates.VisibilityChanged();};
#endif
        indicators.LineTipChanged+=Record;
        signals.Tick+=delegate{
            if(quit.WaitOne(0)){ExitUI();return;}
            if(open.WaitOne(0))ShowHub();
        };
        signals.Start();
        Resize+=delegate{LayoutView();};
        VisibleChanged+=delegate{if(Visible)ApplyFrame(darkFrame);LayoutView();indicators.Overlay();};
        Move+=delegate{if(controller!=null)controller.NotifyParentWindowPositionChanged();};
        Activated+=delegate{indicators.Blink(false);FocusView();};
        Deactivate+=delegate{lineRequest=null;};
        FormClosing+=(s,e)=>{
            if(!closing&&(e.CloseReason==CloseReason.UserClosing||e.CloseReason==CloseReason.None||
                e.CloseReason==CloseReason.TaskManagerClosing)){
                e.Cancel=true;Hide();Record();return;
            }
            closing=true;Application.ExitThread();
        };
        Application.Idle+=Initialize;
    }
    void Initialize(object sender,EventArgs e){
        Application.Idle-=Initialize;
        StartService();
        Connect();
#if !FIXTURE
        socialTimer.Tick+=PollSocial;
        socialTimer.Start();
        PollSocial(this,EventArgs.Empty);
        updates.Start();
#endif
    }
    bool CanUpdate(){
        return !closing&&!connecting&&loaded&&status=="ready"&&!Visible&&!IsWindowVisible(Handle)&&
            service.Running&&signIn==null&&(personal==null||!personal.Holding)&&!readingLine&&forgetting.Count==0&&web!=null&&Local(web.Source);
    }
    // One yes-or-no question to Hub's own page. No answer in time is a no.
    async Task<bool> PageSays(string condition){
        var view=web;
        var query=view.ExecuteScriptAsync("window===top && "+condition);
        return await Task.WhenAny(query,Task.Delay(4000))==query&&await query=="true"&&view==web;
    }
    async Task<bool> PageIdle(){return CanUpdate()&&await PageSays("window.agentHubUpdateIdle?.()===true")&&CanUpdate();}
    // A question may only open over Hub itself, while the owner looks at it and is not writing anything.
    bool Looking(){
#if UPDATE_TEST
        if(File.Exists(Path.Combine(AppHome.Root,"looking")))return true;
#endif
        return indicators.Foreground;
    }
    async Task<bool> CanAsk(){
        if(closing||!loaded||privacy||mini||signIn!=null||web==null||!Local(web.Source)||!Looking())return false;
        // A saved draft elsewhere is no obstacle. With a website open beside Hub, the keyboard may be over there.
        return await PageSays("window.agentHubUnsaved?.()===false && !document.activeElement?.value"+
            (personal!=null&&personal.Holding?" && document.hasFocus()":""))&&Looking();
    }
    // What closing Hub now would cut off, in the owner's words. Null while it cannot close at all.
    async Task<List<string>> Unfinished(){
        // These end by themselves within seconds.
        for(int i=0;i<16&&!closing&&(connecting||readingLine||forgetting.Count!=0);i++)await Task.Delay(500);
        if(closing||connecting||readingLine||forgetting.Count!=0)return null;
        var found=new List<string>();
        if(signIn!=null)found.Add("登入或官方對話視窗還開著");
        if(personal!=null&&personal.Holding)found.Add("側欄還開著網站");
        if(loaded&&web!=null&&Local(web.Source)&&!await PageSays("window.agentHubUnsaved?.()===false"))found.Add("還有沒送出的內容或開著的視窗");
        return closing?null:found;
    }
    long nextPulse;
    void ReportListChecks(){
        if(!agreed||closing||!loaded||!Visible||web==null||!Local(web.Source))return;
        // Send only times during an idle inbox. No images or messages.
        try{web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(social.SyncPulse()));}
        catch(COMException){}catch(InvalidOperationException){}
    }
    async void PollSocial(object sender,EventArgs args){
        if(closing)return;
        service.Keep();
        CheckConsent();
        if(!agreed)return;
        var panel=signIn as SocialSignIn;
        if(panel!=null)panel.LetGo();
        indicators.FlushPending();inboxSources.Poll();
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if(InboxRecovery.Reached(now,nextPulse,12000)){nextPulse=now+12000;ReportListChecks();}
        await social.Poll(ShowSocial);
    }
    // Reading other apps starts only after the owner agreed on the page, and stops the moment they take it back.
    void CheckConsent(){
        bool now=consent.Social();
        if(now==agreed)return;
        agreed=now;
        if(now)inboxSources=new InboxSources(social,ShowSocial);
        else{
            if(signIn!=null)signIn.Close();
            if(inboxSources!=null){inboxSources.Dispose();inboxSources=null;}
            foreach(var source in SocialNotifications.Sources){
                if(social.Enabled(source))social.Command("toggle:"+source);
                Forget(source);
            }
        }
        ShowSocial(false);
    }
    readonly HashSet<string> forgetting=new HashSet<string>();
    async void Forget(string source){
        if(!forgetting.Add(source))return;
        // The browser needs a moment to let go of its folder after the page is closed.
        for(int i=0;i<20;i++){
            try{AppHome.Forget(source);break;}
            catch(IOException){}catch(UnauthorizedAccessException){}
            await Task.Delay(700);
        }
        forgetting.Remove(source);
        ShowSocial(false);
    }
    void SignIn(string source,string review=null,string draft=null,DirectReview session=null){
        if(signIn!=null){
            var panel=signIn as SocialSignIn;
            if(panel!=null&&panel.Docked)panel.RevealReview();
            else signIn.Activate();
            return;
        }
        if(!agreed||!social.Enabled(source)||forgetting.Contains(source))return;
        string name=source=="line"?"LINE":source=="instagram"?"Instagram":source=="messenger"?"Messenger":"Threads";
        signIn=source=="line"?(Form)new LinePairing(Icon):new SocialSignIn(source,name,Icon,review,draft,session);
        inboxSources.Hold(source,true,review!=null);
        signIn.FormClosed+=delegate{
            var window=signIn as LinePairing;
            signIn=null;
            if(closing||inboxSources==null)return;
            if(review!=null||personal!=null&&personal.Holding){LayoutView();FocusView();}
            inboxSources.Hold(source,false,review!=null);
            if(window!=null&&window.Paired)social.Command("line-sync-resume");
            ShowSocial(false);
        };
        ShowSocial(false);
        if(review!=null){
            session.settled=()=>ShowSocial(false);
            ((SocialSignIn)signIn).PauseChanged=on=>{if(!closing&&inboxSources!=null)inboxSources.Pause(source,on);};
            ((SocialSignIn)signIn).DockReview(this,LayoutView);
        }else{if(personal!=null&&personal.Holding)LayoutView();signIn.Show();}
    }
    async void AskWindows(){
        try{
            var access=await Windows.UI.Notifications.Management.UserNotificationListener.Current.RequestAccessAsync();
            if(access!=Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed)
                using(Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications"){UseShellExecute=true})){}
        }catch(Exception){}
    }
    void ShowSocial(bool pop){
        if(closing)return;
        // Notify on a new delivery only, never for a restored inbox or a photo refresh.
        indicators.Paused=signIn is SocialSignIn&&((SocialSignIn)signIn).Paused?((SocialSignIn)signIn).Brand:null;
        indicators.Update(hubCount+social.Unread,status,pop);
        if(pop&&!indicators.Foreground){
            foreach(var source in new[]{"line","messenger","instagram"})indicators.Signal(social.NewAlerts(source));
        }
        Record();
        if(!loaded||web==null)return;
        try{
            if(!Local(web.Source))return;
            // WebView2 can own keyboard focus in a different process. Check the
            // top-level foreground HWND separately from browser focus.
            var packet=social.Packet(pop&&indicators.Foreground,pop,agreed,signIn is LinePairing?"line":signIn is SocialSignIn&&((SocialSignIn)signIn).Reviewing?"review":signIn!=null?"site":null,true);
            web.PostWebMessageAsJson(new JavaScriptSerializer{MaxJsonLength=67108864}.Serialize(packet));
        }catch(COMException){}catch(InvalidOperationException){}
    }
    static bool Local(string href){
        Uri u;
        return Uri.TryCreate(href,UriKind.Absolute,out u)&&u.Scheme==Origin.Scheme&&u.Host==Origin.Host&&u.Port==Origin.Port
            &&u.UserInfo==""&&u.AbsolutePath=="/"&&u.Query=="";
    }
    void External(string href,bool user){
        Uri u;
        if(!user||!Visible||!ContainsFocus||!Uri.TryCreate(href,UriKind.Absolute,out u)||
            (u.Scheme!="https"&&u.Scheme!="http")||u.UserInfo!=""||u.IsLoopback)return;
        try{Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});}
        catch(System.ComponentModel.Win32Exception){}
    }
    void OpenTip(TipNote note){
        if(note==null||!OpenSocial(note.key))ShowHub();
    }
    bool openingSocial;
    bool OpenSocial(string key){
        if(closing||openingSocial)return false;
        var to=social.Destination(key);
        if(to==null)return false;
        openingSocial=true;
        FollowSocial(to);
        return true;
    }
    async void FollowSocial(SocialNotifications.Target to){
        string result="failed";
        try{
#if FIXTURE
            await Task.Yield();result="inbox";
#else
            if(to.source=="line")result=await Task.Run(()=>LineWindow.Open(to.thread));
            else{
                using(Process.Start(new ProcessStartInfo(to.address){UseShellExecute=true})){}
                result=to.exact?"opened":"inbox";
            }
#endif
        }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
         catch(COMException){}catch(IOException){}
        openingSocial=false;
        if(closing)return;
        try{social.Opened(to,result);}
        catch(IOException){social.State="error";}catch(UnauthorizedAccessException){social.State="error";}
        ShowSocial(false);
        if(result=="failed"&&!Visible)ShowHub();
        if(!loaded||web==null)return;
        try{web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{type="hub-social-opened",source=to.source,result=result}));}
        catch(COMException){}catch(InvalidOperationException){}
    }
    void StartService(){
#if !FIXTURE
        service.Start();
#endif
    }
#if FIXTURE
    static bool Healthy(){
        try{
            var req=(HttpWebRequest)WebRequest.Create(Home+"health");
            req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=1400;req.ReadWriteTimeout=1400;
            using(var resp=(HttpWebResponse)req.GetResponse())
            using(var s=new StreamReader(resp.GetResponseStream()))return s.ReadToEnd().Contains("\"service\":\"agent-hub\"");
        }catch(WebException){return false;}catch(IOException){return false;}
    }
#else
    static bool Healthy(){return Service.Healthy();}
#endif
    void LayoutView(){
        if(controller!=null){
            if(privacy){
                controller.IsVisible=false;
                if(personal!=null)personal.Arrange(false);
                if(signIn!=null&&signIn.Visible){wasSignIn=true;signIn.Hide();}
                curtain.BringToFront();Record();return;
            }
            bool active=Visible&&WindowState!=FormWindowState.Minimized;
            var panel=signIn as SocialSignIn;
            var bounds=panel!=null&&panel.Docked?panel.ArrangeReview(active&&loaded):ClientRectangle;
            if(personal!=null){
                var area=personal.Arrange(active&&loaded&&signIn==null);
                if(signIn==null)bounds=area;
            }
            bool show=active&&loaded&&bounds.Width>0&&bounds.Height>0;
            if(show)controller.Bounds=bounds;
            controller.IsVisible=show;
        }
        Record();
    }
    void FocusView(){
        if(controller!=null&&controller.IsVisible&&ContainsFocus)
            controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }
    void ShowHub(){
        if(closing)return;
        activations++;
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        if(!Visible)Show();
        // STARTUPINFO can override the first WinForms Show when started by a hidden shortcut.
        if(!IsWindowVisible(Handle))ShowWindow(Handle,5);
        Activate();SetForegroundWindow(Handle);FocusView();
        if(status=="down")Retry();
        indicators.Overlay();Record();ReportListChecks();
    }
    void Retry(){
        if(connecting||closing)return;
        StartService();
        if(!loaded)Connect();
        // A loaded page already has EventSource reconnection. Do not reload over a draft.
    }
    void SetStatus(string next,int count){
        status=next;
        hubCount=count;
        indicators.Update(count+social.Unread,status);
        Record();
    }
    void Record(){
        if(indicators==null||closing)return;
        try{
            Directory.CreateDirectory(Data);
            string path=Path.Combine(Data,"status.json");
            var state=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{{\"pid\":{0},\"visible\":{1},\"state\":\"{2}\",\"unread\":{3},\"activations\":{4},\"overlay\":{5},\"viewVisible\":{6},\"socialState\":\"{7}\",\"socialCount\":{8},\"socialUnread\":{9},\"socialDisplayed\":{10}}}",
                Process.GetCurrentProcess().Id,IsWindowVisible(Handle)?"true":"false",status,indicators.Count,activations,
                indicators.OverlayResult.HasValue?indicators.OverlayResult.Value.ToString():"null",
                controller!=null&&controller.IsVisible?"true":"false",social.State,social.Count,social.Unread,socialDisplayed);
            var sources=new JavaScriptSerializer().Serialize(social.Diagnostics());
            var frame=new JavaScriptSerializer().Serialize(new{theme=frameTheme,color=frameColor,applied=frameApplied,verified=frameVerified,badgeStyles,
                privacy,mini,quiet,hotkeys=bindings.Count,personalEnabled=personal==null?0:personal.Installed.Length,personalOpen=personal==null?0:personal.Opened.Length});
#if !FIXTURE
            if(updates!=null)state=state.Substring(0,state.Length-1)+",\"updates\":"+new JavaScriptSerializer().Serialize(updates.Status())+"}";
#endif
            string lifecycle=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                ",\"lineTipRequests\":{0},\"lineTipShown\":{1},\"lineTipClosed\":{2},\"lineTipFailed\":{3}",
                indicators.LineTipRequests,indicators.LineTipShown,indicators.LineTipClosed,indicators.LineTipFailed);
            lifecycle+=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                ",\"messengerTipRequests\":{0},\"messengerTipShown\":{1},\"messengerTipClosed\":{2},\"messengerTipFailed\":{3}",
                indicators.MessengerTipRequests,indicators.MessengerTipShown,indicators.MessengerTipClosed,indicators.MessengerTipFailed);
            lifecycle+=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                ",\"instagramTipRequests\":{0},\"instagramTipShown\":{1},\"instagramTipClosed\":{2},\"instagramTipFailed\":{3}",
                indicators.InstagramTipRequests,indicators.InstagramTipShown,indicators.InstagramTipClosed,indicators.InstagramTipFailed);
            File.WriteAllText(path,state.Substring(0,state.Length-1)+lifecycle+",\"frame\":"+frame+",\"inbox\":"+sources+"}",new UTF8Encoding(false));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    volatile string lineRequest;
    bool readingLine;
    async void RecentLine(CoreWebView2 view,string request,string key,bool both){
        if(!loaded||!Visible||!indicators.Foreground||closing||view!=web)return;
        var q=social.LineThread(key);
        if(q!=null)q.both=both;
        var result=new LineTiming.Result(q==null?"identity":"busy");
        if(q!=null&&!readingLine){
            readingLine=true;
            lineRequest=request;
            try{
#if FIXTURE
                await Task.Yield();
                result=new LineTiming.Result("unavailable");
#else
                result=await Task.Run(()=>RelayTime.ReadOnRequest(q,()=>lineRequest!=request));
#endif
            }catch(Exception){result=new LineTiming.Result("unavailable");}
            finally{readingLine=false;}
            if(lineRequest!=request||closing)return;
            lineRequest=null;
            var current=social.LineThread(key);
            if(current==null||q.version!=current.version||q.title!=current.title||q.thread!=current.thread)
                result=new LineTiming.Result("changed");
        }
        try{
            if(closing||view!=web||!loaded||!Visible||!indicators.Foreground||!Local(view.Source))return;
            view.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{
                type="hub-line-recent",request=request,key=key,both=both,state=result.state,partial=result.partial,
                messages=result.state=="ok"?result.incoming:null
            }));
        }catch(COMException){}catch(InvalidOperationException){}
    }
    void Wire(CoreWebView2 view){
        view.Settings.AreHostObjectsAllowed=false;
        if(controller!=null)controller.GotFocus+=delegate{
            var panel=signIn as SocialSignIn;
            if(panel!=null&&panel.Docked)panel.SuspendApproval();
        };
        view.Settings.IsWebMessageEnabled=true;
        view.Settings.IsPasswordAutosaveEnabled=false;
        view.Settings.IsGeneralAutofillEnabled=false;
        view.Settings.AreDevToolsEnabled=false;
        view.Settings.IsStatusBarEnabled=false;
        view.Settings.IsSwipeNavigationEnabled=false;
        view.Settings.IsPinchZoomEnabled=true;
        view.Settings.AreBrowserAcceleratorKeysEnabled=false;
        view.NavigationStarting+=(s,e)=>{
            lineRequest=null;
            if(!Local(e.Uri)){e.Cancel=true;External(e.Uri,e.IsUserInitiated);}
        };
        view.NewWindowRequested+=(s,e)=>{e.Handled=true;External(e.Uri,e.IsUserInitiated);};
        view.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;};
        view.PermissionRequested+=(s,e)=>{
            if(!Visible||!Local(e.Uri)||!e.IsUserInitiated||
              (e.PermissionKind!=CoreWebView2PermissionKind.Microphone&&e.PermissionKind!=CoreWebView2PermissionKind.ClipboardRead))
                e.State=CoreWebView2PermissionState.Deny;
        };
        view.WebMessageReceived+=(s,e)=>{
            if(!Local(e.Source)||!Local(view.Source)||view!=web)return;
            string text;
            try{text=e.TryGetWebMessageAsString();}catch(ArgumentException){return;}
            if(text!=null&&text.StartsWith("hub-daily:",StringComparison.Ordinal)&&text.Length<76){
                DailyMessage(text.Substring(10));return;
            }
            if(text!=null&&text.StartsWith("hub-handback:",StringComparison.Ordinal)&&text.Length<4200){
                var parts=text.Split(new[]{':'},4);
                if(parts.Length!=4||!Regex.IsMatch(parts[2],@"\A[0-9a-f]{32}\z"))return;
                bool placed=personal!=null&&signIn==null&&loaded&&Visible&&indicators.Foreground&&
                    personal.BringDraft(parts[1],parts[2],parts[3]);
                view.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{type="hub-handback-v1",ticket=parts[2],placed}));
                return;
            }
            if(text!=null&&text.StartsWith("hub-personal:",StringComparison.Ordinal)&&text.Length<48){
                var parts=text.Split(':');
                if(parts.Length==3&&(parts[2]=="en"||parts[2]=="zh"))PersonalCommand(parts[1],parts[2]=="en");
                return;
            }
            if(text=="hub-theme-v1:dark"||text=="hub-theme-v1:light"){
                ApplyFrame(text=="hub-theme-v1:dark");Record();return;
            }
            if(text!=null&&text.StartsWith("hub-reply:",StringComparison.Ordinal)){
                if(closing||!agreed||!loaded)return;
                // Already typed text may finish saving on blur. Reading a draft
                // or opening the official site always needs the foreground Hub.
                bool resolving=text.StartsWith("hub-reply:resolve:",StringComparison.Ordinal);
                var result=social.Reply(text,Visible&&indicators.Foreground&&(!resolving||signIn==null));
                if(result==null)return;
                if(result.address!=null){
#if FIXTURE
                    result.result="changed";
#else
                    if(signIn!=null||inboxSources==null||forgetting.Contains(result.source)||AppHome.Profiles.InUse(result.source))
                        result.result="busy";
                    else SignIn(result.source,result.address,result.copy,result.session);
#endif
                }
                try{view.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(result));}
                catch(COMException){}catch(InvalidOperationException){}
                if(result.refresh)ShowSocial(false);
                return;
            }
            if(text!=null&&text.Length<=96&&text.StartsWith("social:")){
                if(text=="social:hello"){ShowSocial(false);return;}
#if !FIXTURE
                if(text=="social:consent"){CheckConsent();return;}
                if(!agreed)return;
#endif
                if(text.StartsWith("social:images:")&&social.Receipt(text)){Record();return;}
                if(text=="social:displayed:"+social.Count){socialDisplayed=social.Count;Record();return;}
                if(text.StartsWith("social:line-close:")){
                    if(text=="social:line-close:"+lineRequest)lineRequest=null;
                    return;
                }
                var request=Regex.Match(text,@"\Asocial:line-(?:recent|dialog):([0-9a-f]{16}):(inbox-[0-9a-f]{32}|line-\d{1,10}-\d{1,20})\z");
                if(request.Success){RecentLine(view,request.Groups[1].Value,request.Groups[2].Value,text.StartsWith("social:line-dialog:"));return;}
                if(!loaded||!Visible||!ContainsFocus)return;
                var clean=Regex.Match(text,@"\Asocial:clean:(read|photos):(instagram|messenger|line|threads):([0-9]{1,10})\z");
                if(clean.Success){
                    int rev;
                    if(!Int32.TryParse(clean.Groups[3].Value,out rev))return;
                    var source=clean.Groups[2].Value;
                    var result="busy";
                    if(agreed&&signIn==null&&!readingLine&&forgetting.Count==0&&inboxSources!=null){
                        result=social.Clean(clean.Groups[1].Value,source,rev);
                        if(result=="ok"&&source=="line")inboxSources.CancelScan();
                    }
                    ShowSocial(false);
                    web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{type="hub-clean-result",result,source,revision=rev}));
                    return;
                }
                if(text.StartsWith("social:open:")){OpenSocial(text.Substring(12));return;}
                if(text=="social:windows"){AskWindows();return;}
                if(text.StartsWith("social:retry:")&&signIn==null&&inboxSources!=null){
                    string source=text.Substring(13);
                    if(SocialNotifications.Sources.Contains(source)&&social.Enabled(source)&&!forgetting.Contains(source)){
                        inboxSources.Reset(source,true);ShowSocial(false);inboxSources.Poll();
                    }
                    return;
                }
                if(text.StartsWith("social:login:")&&SocialNotifications.Sources.Contains(text.Substring(13))){SignIn(text.Substring(13));return;}
                if(signIn!=null&&text.StartsWith("social:toggle:"))return;
                if(text.StartsWith("social:logout:")&&SocialNotifications.Sources.Contains(text.Substring(14))){
                    string gone=text.Substring(14);
                    if(signIn!=null)return;
                    if(gone=="line")social.Command("line-sync-pause");
                    else if(social.Enabled(gone))social.Command("toggle:"+gone);
                    inboxSources.Reset(gone);
                    Forget(gone);return;
                }
                try{
                    if(social.Command(text.Substring(7))){
                        if(text.StartsWith("social:rule:")&&inboxSources!=null)inboxSources.CancelScan();
                        if(text.StartsWith("social:toggle:")&&inboxSources!=null)inboxSources.Reset(text.Substring(14));
                        if(text=="social:recheck-ig"&&inboxSources!=null)inboxSources.Reset("instagram");
                        if(text=="social:recheck-messenger"&&inboxSources!=null)inboxSources.Reset("messenger");
                        ShowSocial(false);
                    }
                }
                catch(IOException){social.State="error";ShowSocial(false);}
                catch(UnauthorizedAccessException){social.State="error";ShowSocial(false);}
                return;
            }
            if(text==null||text.Length>40)return;
            var match=Signal.Match(text);
            if(!match.Success)return;
            SetStatus(match.Groups[1].Value,Int32.Parse(match.Groups[2].Value));
        };
        view.NavigationCompleted+=async (s,e)=>{
            if(view!=web)return;
            socialDisplayed=-1;
            badgeStyles=0;
            loaded=e.IsSuccess&&Local(view.Source);
            if(!loaded){
                notice.Text="NovaHub 載入失敗，請從系統匣重新連線。";
                notice.Show();LayoutView();SetStatus("down",hubCount);return;
            }
            notice.Hide();LayoutView();FocusView();ShowSocial(false);
            PersonalCommand("list",personalEnglish);
            string css=SocialBadges.Styles(Data);
            if(css.Length==0)return;
            try{
                // Only the local owner document, never a social site or an embedded page.
                var result=await view.ExecuteScriptAsync("(()=>{if(window!==top||location.origin!=="+
                    new JavaScriptSerializer().Serialize(Origin.GetLeftPart(UriPartial.Authority))+
                    "||location.pathname!=='/')return 0;const style=document.createElement('style');style.textContent="+
                    new JavaScriptSerializer().Serialize(css)+
                    ";document.head.append(style);return [...style.sheet.cssRules].filter(r=>r.selectorText.endsWith('::after')).length})()");
                if(view==web&&!closing&&Int32.TryParse(result,out badgeStyles))Record();
            }catch(COMException){}catch(InvalidOperationException){}
        };
        view.ProcessFailed+=(s,e)=>{
            if(view!=web||closing)return;
            if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
                e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited){
                BeginInvoke(new Action(()=>{
                    if(view!=web||closing)return;
                    loaded=false;web=null;var stale=controller;controller=null;
                    try{stale.Close();}catch(COMException){}
                    SetStatus("down",hubCount);
                    notice.Text="網頁程序已中斷，請從系統匣重新連線。";notice.Show();
                }));
            }
        };
    }
    async void Connect(){
        if(connecting||closing)return;
        connecting=true;
        SetStatus("loading",hubCount);
        try{
            for(int i=0;i<60&&!closing;i++){
                bool ok=await Task.Run((Func<bool>)Healthy);
                if(closing)return;
                if(!ok){
                    if(service.Problem!=null)break;
                    await Task.Delay(i<20?150:750);continue;
                }
                if(controller==null){
                    var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Data,"Profile"));
                    if(closing)return;
                    controller=await env.CreateCoreWebView2ControllerAsync(Handle);
                    controller.Bounds=ClientRectangle;
                    LayoutView();
                    web=controller.CoreWebView2;
                    Wire(web);
                }
                web.Navigate(Home);return;
            }
            if(!closing)throw new TimeoutException();
        }catch(Exception ex){
            if(!closing){
                notice.Text=(service.Problem??"NovaHub 沒有回應。")+"\n"+
                    (ex is WebView2RuntimeNotFoundException?"這台電腦缺少 Microsoft Edge WebView2，請先安裝。":"修正後從系統匣選「重新連線」。");
                notice.Show();
                SetStatus("down",hubCount);
            }
        }finally{connecting=false;}
    }
    void ExitUI(){closing=true;Application.ExitThread();}
    protected override void WndProc(ref Message msg){
        if(msg.Msg==0x0312&&bindings!=null){
            string action;
            if(bindings.TryGetValue(msg.WParam.ToInt32(),out action)){InvokeDaily(action);return;}
        }
        base.WndProc(ref msg);
        if(msg.Msg==TaskbarReady&&indicators!=null){indicators.Overlay();Record();}
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!IsDisposed){
            ClearKeys();closing=true;signals.Dispose();socialTimer.Dispose();
#if !FIXTURE
            if(updates!=null)updates.Dispose();
#endif
            if(personal!=null)personal.Dispose();
            if(signIn!=null)signIn.Dispose();
            if(inboxSources!=null)inboxSources.Dispose();
            if(controller!=null){controller.Close();controller=null;}
            if(indicators!=null)indicators.Dispose();
            service.Dispose();
        }
        base.Dispose(disposing);
    }
    static void Forward(){
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppPath))){
            using(p){
                try{
                    if(p.Id!=Process.GetCurrentProcess().Id&&String.Equals(p.MainModule.FileName,AppPath,StringComparison.OrdinalIgnoreCase))
                        AllowSetForegroundWindow(p.Id);
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
    }
    [STAThread] static int Main(string[] args){
        string action=args.Length==0?"show":args[0];
        if(args.Length>1||(action!="show"&&action!="--background"&&action!="--exit"&&action!="--probe"))return 64;
#if !FIXTURE
        if((action=="show"||action=="--background")&&InstalledHub.Updating())return 0;
#endif
        bool first;
        using(var gate=new Mutex(true,NameKey,out first))
        using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,NameKey+"Show"))
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,NameKey+"Stop")){
            if(action=="--probe")return first?10:0;
            if(action=="--exit"){if(!first)quit.Set();return 0;}
            if(!first){if(action=="show"){Forward();open.Set();}return 0;}
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            SetCurrentProcessExplicitAppUserModelID("AgentHub.Desktop");
            // Never open a framework error dialog during sign-in or in the background.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=(s,e)=>{
                try{
                    Directory.CreateDirectory(Data);
                    File.WriteAllText(Path.Combine(Data,"desktop-error.log"),DateTimeOffset.Now.ToString("o")+" "+
                        e.Exception.GetType().Name+" "+e.Exception.StackTrace);
                }catch{}
                Application.ExitThread();
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var window=new Desktop(open,quit)){
                if(action=="show")open.Set();
                Application.Run();
            }
        }
        return 0;
    }
}
