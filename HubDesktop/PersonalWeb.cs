using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// Personal sites have no native messaging bridge, worker, DOM reader or agent
// access. Every site uses its own WebView2 browser folder. No chat URL is saved.
sealed partial class PersonalWeb : Panel {
    internal static readonly string[] Sites={"discord","telegram"};
    internal static string Address(string site){
        switch(site){
            case "discord":return "https://discord.com/app";
            case "telegram":return "https://web.telegram.org/k/";
            default:throw new ArgumentException("site");
        }
    }
    internal static bool Allowed(string site,string value){
        Uri url;
        return Sites.Contains(site)&&Uri.TryCreate(value,UriKind.Absolute,out url)&&
            url.Scheme=="https"&&url.Port==443&&url.UserInfo==""&&url.IdnHost==new Uri(Address(site)).IdnHost;
    }
    internal static string Folder(string site){
        if(!ValidKey(site))throw new ArgumentException("site");
        return Path.Combine(AppHome.Social,"PersonalWeb",site);
    }
    internal static async Task<string[]> CatalogFor(string origin){return (await GetCatalog(origin)).sites;}
    internal static async Task<Catalog> GetCatalog(string origin){
        // Re-check the installed, enabled manifests at every launch. The owner
        // document sends only a short key and cannot select a URL or profile.
        var request=(HttpWebRequest)WebRequest.Create(origin+"hub/extensions");
        request.Method="POST";request.ContentType="application/json";request.Proxy=null;
        request.AllowAutoRedirect=false;
        request.Headers["X-Agent-Hub"]="1";
        request.Headers["Origin"]=origin.TrimEnd('/');
        var body=Encoding.UTF8.GetBytes("{\"op\":\"webPanels\"}");
        request.ContentLength=body.Length;
        using(var stop=new System.Threading.CancellationTokenSource(6000))
        using(stop.Token.Register(request.Abort)){
            using(var stream=await request.GetRequestStreamAsync())await stream.WriteAsync(body,0,body.Length);
            using(var response=(HttpWebResponse)await request.GetResponseAsync())
            using(var reader=new StreamReader(response.GetResponseStream())){
                var result=new JavaScriptSerializer{MaxJsonLength=65536}.Deserialize<Catalog>(await reader.ReadToEndAsync());
                if(result==null||result.sites==null||result.sites.Length>24||result.sites.Any(s=>!ValidKey(s)))throw new InvalidDataException();
                result.sites=result.sites.Distinct().ToArray();return result;
            }
        }
    }

    readonly Form owner;
    readonly Action layout;
    readonly Action<string> choose;
    readonly Dictionary<string,Button> tabs=new Dictionary<string,Button>();
    readonly Dictionary<string,Browser> pages=new Dictionary<string,Browser>();
    readonly Panel bar=new Panel{Dock=DockStyle.Top};
    readonly ToolTip hints=new ToolTip();
    readonly Button expand,fold,dismiss,retry,browser;
    bool expanded,folded;
    internal string Current {get;private set;}
    internal bool Holding {get{return pages.Count!=0;}}
    internal string[] Opened {get{return pages.Keys.ToArray();}}
    internal bool Collapsed {get{return folded;}}
    internal string[] Installed {get;private set;}
    internal bool English;
    internal sealed class Browser {
        internal string site, ticket, draft, count;
        internal Panel surface;
        internal CoreWebView2Controller controller;
        internal Label note;
        internal bool failed;
        internal CoreWebView2Environment environment;
    }
    internal PersonalWeb(Form form,Action relayout,Action<string> activate){
        owner=form;layout=relayout;choose=activate;
        Visible=false;
        Installed=new string[0];
        BackColor=Color.FromArgb(27,30,44);ForeColor=Color.White;
        Font=new Font("Microsoft JhengHei UI",9.5f);
        Controls.Add(bar);
        foreach(string site in Sites){
            var title=site=="discord"?"Discord":"Telegram";
            tabs[site]=Make(title,()=>choose(site));
            hints.SetToolTip(tabs[site],new Uri(Address(site)).Host);
        }
        expand=Make("",()=>{expanded=!expanded;layout();});
        fold=Make("",()=>{folded=!folded;layout();});
        dismiss=Make("×",()=>Drop(Current));
        retry=Make("↻",Reload);
        browser=Make("↗",OpenBrowser);
        InitWorkspace();
        owner.Controls.Add(this);
        owner.Move+=Moved;
    }
    string T(string zh,string en){return English?en:zh;}
    Button Make(string text,Action click){
        var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=BackColor,
            AutoEllipsis=true,UseMnemonic=false,Cursor=Cursors.Hand,TabStop=true};
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(68,75,107);
        b.Click+=delegate{click();};
        bar.Controls.Add(b);
        return b;
    }
    void Moved(object sender,EventArgs e){
        foreach(var p in pages.Values)if(p.controller!=null)p.controller.NotifyParentWindowPositionChanged();
    }
    internal void Configure(string[] allowed){
        Installed=allowed.Where(tabs.ContainsKey).Distinct().ToArray();
        foreach(var site in Opened)if(!Installed.Contains(site))Drop(site);
        if(Holding)layout();
    }
    internal void FoldForDesk(){
        if(!folded&&Holding){folded=true;layout();}
    }
    internal object[] Usage(){
        return pages.Values.Select(p=>{
            long bytes=0;
            bool suspended=false;
            try{
                if(p.controller!=null){
                    suspended=p.controller.CoreWebView2.IsSuspended;
                    foreach(var info in p.environment.GetProcessInfos()){
                        using(var proc=Process.GetProcessById(info.ProcessId))bytes+=proc.WorkingSet64;
                    }
                }
            }catch(Exception){bytes=0;}
            return (object)new{site=p.site,mb=bytes/1048576,suspended,
                available=p.controller!=null&&!p.controller.IsVisible&&!p.failed};
        }).ToArray();
    }
    internal async Task Rest(string site){
        Browser p;
        if(!pages.TryGetValue(site,out p)||p.controller==null||p.controller.IsVisible||p.failed)return;
        try{
            var v=p.controller.CoreWebView2;
            if(v.IsSuspended)v.Resume();
            else if(await v.TrySuspendAsync()&&Alive(p)&&p.controller!=null&&p.controller.IsVisible)v.Resume();
        }catch(Exception){}
    }
    internal void SelectSite(string site){
        if(!Installed.Contains(site))return;
        Browser p;
        bool create=!pages.TryGetValue(site,out p);
        if(create){
            p=new Browser{site=site,surface=new Panel{Dock=DockStyle.Fill,Visible=false}};
            p.note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Padding=new Padding(16),UseMnemonic=false};
            p.surface.Controls.Add(p.note);
            pages.Add(site,p);Controls.Add(p.surface);
            bar.SendToBack();
        }
        Current=site;folded=false;
        layout();
        if(create)Start(p);
        else if(p.controller!=null&&Visible)p.controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }
    bool Alive(Browser p){
        Browser live;
        return !IsDisposed&&pages.TryGetValue(p.site,out live)&&live==p;
    }
    void Drop(string site){
        Browser p;
        if(site==null||!pages.TryGetValue(site,out p))return;
        pages.Remove(site);
        CloseBrowser(p);
        if(site==Current){
            Current=pages.Keys.FirstOrDefault();
            folded=Current!=null;
            if(Current==null)expanded=false;
        }
        layout();
    }
    static void CloseBrowser(Browser p){
        if(p.controller!=null){p.controller.Close();p.controller=null;}
        p.surface.Dispose();
    }
    void OpenBrowser(){
        if(Current==null||!Visible)return;
        try{using(Process.Start(new ProcessStartInfo(HomeOf(Current)){UseShellExecute=true})){}}
        catch(System.ComponentModel.Win32Exception){MessageBox.Show(owner,T("無法啟動瀏覽器。","Could not start the browser."));}
    }
    void Reload(){
        Browser p;
        if(Current==null||!pages.TryGetValue(Current,out p))return;
        if(!p.failed&&MessageBox.Show(owner,T("重新載入官方頁面？未送出的內容可能消失。","Reload the official page? Unsent text may be lost."),
            tabs[Current].Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        if(!Alive(p))return;
        string site=p.site;
        pages.Remove(site);CloseBrowser(p);SelectSite(site);
    }
    internal Rectangle Arrange(bool active){
        Size size=owner.ClientSize;
        if(Current==null){Visible=false;return new Rectangle(Point.Empty,size);}
        int dpi=owner.DeviceDpi;
        var space=WorkspaceArea(size,dpi);
        Visible=active;
        Bounds=folded?new Rectangle(0,0,size.Width,space.Top):new Rectangle(space.Width,0,size.Width-space.Width,size.Height);
        bar.Height=40*dpi/96;
        int right=Width;
        expand.Text=expanded?T("並排","Split"):T("展開","Full");
        fold.Text=folded?T("繼續","Resume"):T("收合","Fold");
        expand.Visible=!folded&&size.Width>=1080*dpi/96;
        dismiss.AccessibleName=T("關閉 ","Close ")+tabs[Current].Text;
        browser.AccessibleName=T("另用預設瀏覽器開啟官方首頁","Open official home in default browser");
        retry.AccessibleName=T("重新載入","Reload");
        hints.SetToolTip(selectText,T("貼上文字交給 Agent 或保存","Paste a selection for an agent or save it"));
        foreach(var b in new[]{dismiss,fold,expand,browser,retry,selectText}){
            if(b==expand&&!expand.Visible)continue;
            int span=Math.Min((b==fold?72:b==expand?62:36)*dpi/96,Math.Max(0,Width/6));
            right-=span;b.SetBounds(right,0,span,bar.Height);
            if(b==dismiss||b==browser||b==retry)hints.SetToolTip(b,b.AccessibleName);
        }
        TabLayout(right,dpi);
        foreach(var p in pages.Values){
            p.surface.Visible=active&&!folded&&p.site==Current;
            Position(p);
        }
        return space;
    }
    void Position(Browser p){
        if(!Alive(p)||p.controller==null)return;
        bool show=Visible&&!folded&&Current==p.site&&!p.failed&&p.surface.Visible&&p.surface.Width>0&&p.surface.Height>0;
        if(show){
            if(p.controller.CoreWebView2.IsSuspended)p.controller.CoreWebView2.Resume();
            p.controller.Bounds=p.surface.ClientRectangle;
        }
        p.controller.IsVisible=show;
        bool mute=!show;
        if(p.controller.CoreWebView2.IsMuted!=mute)p.controller.CoreWebView2.IsMuted=mute;
    }
    void Failed(Browser p){
        if(!Alive(p))return;
        p.failed=true;
        p.note.Text=T("官方頁面無法載入。請按 ↻ 重試，或按 ↗ 改用瀏覽器。","Page unavailable. Use ↻ to retry or ↗ to open the official site in your browser.");
        p.note.Visible=true;
        if(p.controller!=null){p.controller.Close();p.controller=null;}
    }
    void Blocked(Browser p,string msg){
        if(Alive(p)&&p.site==Current&&Visible&&!folded)hints.Show(msg,bar,6,bar.Height,3300);
    }
    partial void SetTestSource(CoreWebView2Environment environment,CoreWebView2 view);
    async void Start(Browser p){
        try{
            p.note.Text=T("正在開啟 ","Opening ")+new Uri(HomeOf(p.site)).Host+" …";
            var folder=Folder(p.site);
            Directory.CreateDirectory(folder);
            var env=await CoreWebView2Environment.CreateAsync(null,folder);
            if(!Alive(p))return;
            var made=await env.CreateCoreWebView2ControllerAsync(p.surface.Handle);
            if(!Alive(p)){made.Close();return;}
            p.environment=env;
            p.controller=made;
            var view=made.CoreWebView2;
            var s=view.Settings;
            s.AreHostObjectsAllowed=false;s.IsWebMessageEnabled=false;
            s.IsPasswordAutosaveEnabled=false;s.IsGeneralAutofillEnabled=false;
            s.AreDevToolsEnabled=false;s.IsStatusBarEnabled=false;s.AreBrowserAcceleratorKeysEnabled=false;
            s.AreDefaultContextMenusEnabled=true;
            WireWorkspace(p,env,made);
            view.NotificationReceived+=(o,e)=>{e.Handled=true;};
            view.PermissionRequested+=(o,e)=>{e.State=CoreWebView2PermissionState.Deny;};
            view.LaunchingExternalUriScheme+=(o,e)=>{e.Cancel=true;};
            view.NewWindowRequested+=(o,e)=>{
                e.Handled=true;
                Blocked(p,T("已阻擋另開視窗，請用 ↗ 在瀏覽器操作。","Pop-up blocked. Use ↗ to continue in a browser."));
            };
            view.DownloadStarting+=(o,e)=>{
                e.Cancel=true;
                Blocked(p,T("請使用瀏覽器下載附件。","Use your browser to download attachments."));
            };
            view.NavigationStarting+=(o,e)=>{
                p.ticket=null;
                if(!Alive(p)||!PageAllowed(p.site,e.Uri)){
                    e.Cancel=true;
                    Blocked(p,T("已阻擋離開官方網站。","Navigation outside this site was blocked."));
                }
            };
            view.NavigationCompleted+=(o,e)=>{
                if(!Alive(p)||p.controller!=made||e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
                if(!e.IsSuccess||e.HttpStatusCode>=400||!PageAllowed(p.site,view.Source)){
                    p.surface.BeginInvoke((Action)(()=>Failed(p)));return;
                }
                p.note.Visible=false;
                Position(p);
            };
            view.ProcessFailed+=(o,e)=>{
                if(Alive(p)&&p.controller==made&&
                   (e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
                    e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited))
                    p.surface.BeginInvoke((Action)(()=>Failed(p)));
            };
            p.surface.Resize+=delegate{Position(p);};
            Position(p);
            SetTestSource(env,view);
            view.Navigate(HomeOf(p.site));
        }catch(Exception){Failed(p);}
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!IsDisposed){
            owner.Move-=Moved;
            foreach(var p in pages.Values.ToArray()){pages.Remove(p.site);CloseBrowser(p);}
            hints.Dispose();
        }
        base.Dispose(disposing);
    }
}
