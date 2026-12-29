using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// The platform's own sign-in page in a visible window. The owner types; this window only keeps the page on that
// platform's addresses. The hidden inbox reader uses the same browser folder after the window closes.
sealed partial class SocialSignIn : Form {
    readonly string source;
    readonly Label address=new Label{AutoSize=false,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    readonly Button done=new Button{Text="完成",Dock=DockStyle.Right,Width=96,FlatStyle=FlatStyle.System};
    readonly Panel bar=new Panel{Dock=DockStyle.Top,Height=46,Padding=new Padding(14,8,12,8)},page=new Panel{Dock=DockStyle.Fill};
    CoreWebView2Controller controller;
    internal static string Home(string source){
        return source=="instagram"?"https://www.instagram.com/direct/inbox/":
            source=="threads"?"https://www.threads.com/messages":"https://www.facebook.com/messages/";
    }
    internal static bool Allowed(string source,string href){
        Uri u;
        if(!Uri.TryCreate(href,UriKind.Absolute,out u)||u.Scheme!="https"||u.Port!=443||u.UserInfo!="")return false;
        switch(u.IdnHost){
            case "www.facebook.com":case "facebook.com":case "m.facebook.com":case "accountscenter.facebook.com":case "accountscenter.meta.com":return true;
            case "www.instagram.com":case "instagram.com":case "accountscenter.instagram.com":return source!="messenger";
            case "www.threads.com":case "threads.com":case "www.threads.net":case "threads.net":return source=="threads";
            default:return false;
        }
    }
    readonly string reviewUrl;
    readonly Button copyDraft=new Button{Text="複製草稿",Enabled=false,Width=112,Dock=DockStyle.Right};
    internal static bool ExactInstagram(string url){
        return System.Text.RegularExpressions.Regex.IsMatch(url??"",@"\Ahttps://www\.instagram\.com/direct/t/[1-9][0-9]{0,39}/\z");
    }
    internal static bool ExactMessenger(string url){
        return System.Text.RegularExpressions.Regex.IsMatch(url??"",@"\Ahttps://www\.facebook\.com/messages/(?:e2ee/)?t/[1-9][0-9]{0,39}/\z");
    }
    internal static bool SameChat(string expected,string actual){
        return (ExactInstagram(expected)||ExactMessenger(expected))&&(actual==expected||actual==expected.TrimEnd('/'));
    }
    internal bool Reviewing {get{return reviewUrl!=null;}}
    internal SocialSignIn(string name,string title,Icon icon,string review=null,string draft=null,DirectReview session=null){
        if(review!=null&&(!(name=="instagram"&&ExactInstagram(review)||name=="messenger"&&ExactMessenger(review))||draft==null))
            throw new ArgumentException("Invalid review destination");
        reviewUrl=review;
        source=name;
        Text="登入 "+title+" · NovaHub";Icon=icon;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft JhengHei UI",10);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(1100,area.Width*9/10),Math.Min(800,area.Height*85/100));
        MinimumSize=new Size(560,480);
        StartPosition=FormStartPosition.CenterScreen;
        address.Text="在這裡登入，看到訊息列表後按「完成」。";
        bar.Controls.Add(address);bar.Controls.Add(done);
        Controls.Add(page);
        if(Reviewing){
            Text=title+" · NovaHub";
            done.Text="返回 Hub";
            address.Text="正在開啟官方對話…";
            bar.Controls.Add(copyDraft);
            address.BringToFront();
            // The snapshot remains in the native toolbar until a confirmed send or manual copy.
            var preview=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
                Dock=DockStyle.Top,Height=64,Text=draft.Replace("\r\n","\n").Replace("\n","\r\n"),TabStop=false};
            preview.Visible=draft.Length!=0;
            copyDraft.Visible=draft.Length!=0;
            Controls.Add(preview);
            if(session!=null)SetupReview(session,draft);
            copyDraft.Click+=delegate{
                if(!copyDraft.Enabled||controller==null||!SameChat(reviewUrl,controller.CoreWebView2.Source))return;
                try{Clipboard.SetText(draft);address.Text="已複製。請核對帳號和對象，貼上後自行送出。";}
                catch(ExternalException){address.Text="剪貼簿忙碌，請稍後再複製。";}
            };
        }
        Controls.Add(bar);
        done.Click+=delegate{Close();};
        page.Resize+=delegate{if(controller!=null)controller.Bounds=new Rectangle(Point.Empty,page.ClientSize);};
        Move+=delegate{if(controller!=null)controller.NotifyParentWindowPositionChanged();};
        FormClosed+=delegate{if(controller!=null){controller.Close();controller=null;}};
        Shown+=delegate{StartPage();};
    }
    // The owner's WebView and the platform WebView have separate parent
    // windows, browser folders and message bridges. Only their bounds are shared.
    Form dockOwner;
    Button resume;
    Action relayout;
    bool folded,expanded,opening;
    internal bool Docked {get{return dockOwner!=null;}}
    internal string Brand {get{return source=="instagram"?"Instagram":"Messenger";}}
    internal static Rectangle OwnerArea(Size size,int dpi,bool folded,bool expanded){
        int width=Math.Max(0,size.Width),height=Math.Max(0,size.Height);
        if(folded){
            int top=Math.Min(height,40*dpi/96);
            return new Rectangle(0,top,width,height-top);
        }
        int side=expanded||width<1080*dpi/96?width:Math.Max(620*dpi/96,width*53/100);
        return new Rectangle(0,0,width-side,height);
    }
    internal void DockReview(Form parent,Action layout){
        if(!Reviewing||reviewSession==null||Docked)throw new InvalidOperationException();
        TopLevel=false;FormBorderStyle=FormBorderStyle.None;
        MinimumSize=Size.Empty;
        AutoScaleMode=AutoScaleMode.None;
        dockOwner=parent;relayout=layout;
        if(!SystemInformation.HighContrast){
            BackColor=parent.BackColor;
            bool dark=BackColor.GetBrightness()<0.5f;
            ForeColor=dark?Color.WhiteSmoke:Color.FromArgb(36,40,61);
            var fill=dark?Color.FromArgb(50,53,76):Color.FromArgb(222,227,247);
            foreach(var b in new[]{copyDraft,done,submit,import}){
                b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
                b.BackColor=b==submit?Color.FromArgb(89,78,198):fill;
                b.ForeColor=b==submit?Color.White:ForeColor;
            }
            foreach(var edit in Controls.OfType<TextBox>()){
                edit.BackColor=dark?Color.FromArgb(39,41,57):Color.White;edit.ForeColor=ForeColor;
                edit.BorderStyle=BorderStyle.FixedSingle;
            }
        }
        string label=Brand+"  ·  "+reviewSession.title;
        var strip=new Panel{Height=40,BackColor=Color.FromArgb(34,36,51),Dock=DockStyle.Top};
        var caption=new Label{Text=label,AutoEllipsis=true,Dock=DockStyle.Fill,ForeColor=Color.White,
            Padding=new Padding(10,0,0,0),TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
        var fold=new Button{Text="收合",Dock=DockStyle.Right,Width=74};
        var expand=new Button{Text="展開",Dock=DockStyle.Right,Width=74};
        resume=new Button{Text="繼續核對   ·   "+label,Visible=false,AutoEllipsis=true,UseMnemonic=false};
        foreach(var b in new[]{resume,fold,expand}){
            b.BackColor=strip.BackColor;b.ForeColor=Color.White;b.FlatStyle=FlatStyle.Flat;
            b.FlatAppearance.BorderSize=0;b.Cursor=Cursors.Hand;
        }
        strip.Controls.Add(caption);strip.Controls.Add(fold);strip.Controls.Add(expand);
        Controls.Add(strip);strip.BringToFront();
        done.Text="關閉對話";
        fold.Click+=delegate{SuspendApproval();folded=true;relayout();};
        resume.Click+=delegate{RevealReview();};
        expand.Click+=delegate{expanded=!expanded;expand.Text=expanded?"並排":"展開";relayout();};
        parent.Controls.Add(this);
        parent.Controls.Add(resume);
        parent.Deactivate+=OwnerLeft;
        parent.Move+=OwnerMoved;
        FormClosed+=delegate{
            parent.Deactivate-=OwnerLeft;parent.Move-=OwnerMoved;
            resume.Dispose();
        };
        relayout();
        // Child forms need not receive a top-level Shown event.
        BeginInvoke((Action)StartPage);
    }
    void OwnerLeft(object sender,EventArgs args){SuspendApproval();}
    void OwnerMoved(object sender,EventArgs args){if(controller!=null)controller.NotifyParentWindowPositionChanged();}
    internal void SuspendApproval(){
        navigation++;
        if(approve!=null&&approve.Checked){approve.Checked=false;reviewNote.Text="請重新核對帳號、對象和內容。";}
        if(submit!=null)submit.Enabled=false;
    }
    internal void RevealReview(){
        if(!Docked)return;
        folded=false;relayout();
        if(controller!=null&&Visible)controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }
    // While this page is open the hidden reader cannot use the same browser folder, so the source stays unread.
    // Once it has been folded, minimized or in the tray long enough, it closes itself if nothing on it is unsent.
    readonly Stopwatch away=new Stopwatch(),asked=new Stopwatch();
    internal int awayLimit=600000;
    bool asking;
    internal bool Paused {get;private set;}
    internal Action<bool> PauseChanged=on=>{};
    void SetPaused(bool on){
        if(Paused==on)return;
        Paused=on;PauseChanged(on);
    }
    internal async void LetGo(){
        if(!Docked||IsDisposed||asking||!away.IsRunning||away.ElapsedMilliseconds<awayLimit||
           asked.IsRunning&&asked.ElapsedMilliseconds<60000)return;
        asking=true;asked.Restart();
        bool empty=false;
        try{empty=!busyReview&&!reviewSession.unsettled()&&(controller==null||await Unsent()==false);}
        catch(Exception){ /* Unknown is not empty. */ }
        finally{asking=false;}
        // The owner may have come back while the page was answering.
        if(IsDisposed||!away.IsRunning||away.ElapsedMilliseconds<awayLimit)return;
        if(empty&&!busyReview&&!reviewSession.unsettled())Close();
        else SetPaused(true);
    }
    internal Rectangle ArrangeReview(bool active){
        if(active&&!folded){away.Reset();asked.Reset();SetPaused(false);}
        else if(!away.IsRunning)away.Start();
        var size=dockOwner.ClientSize;
        var owner=OwnerArea(size,dockOwner.DeviceDpi,folded,expanded);
        if(!active||folded)SuspendApproval();
        if(folded)resume.Bounds=new Rectangle(0,0,size.Width,owner.Top);
        else Bounds=new Rectangle(owner.Width,0,size.Width-owner.Width,size.Height);
        resume.Visible=active&&folded;
        Visible=active&&!folded;
        if(controller!=null)controller.IsVisible=Visible;
        return owner;
    }
    async void StartPage(){
        if(opening||IsDisposed)return;
        opening=true;
        try{await Open();}
        catch(Exception){if(!IsDisposed)address.Text=Reviewing?"對話無法開啟，草稿仍保存在 Hub。":"登入頁打不開，請關掉這個視窗再試一次。";}
    }
    async Task Open(){
        string folder=AppHome.Profile(source);
        if(AppHome.Profiles.Shared(source)){
            if(!Directory.Exists(Path.Combine(folder,"EBWebView","Default"))||AppHome.Profiles.InUse(source)){
                address.Text="請先在 Relay 確認登入，關閉它的登入視窗後再試一次。";
                return;
            }
        }else Directory.CreateDirectory(folder);
        var env=await CoreWebView2Environment.CreateAsync(null,folder);
        if(IsDisposed)return;
        var made=await env.CreateCoreWebView2ControllerAsync(page.Handle);
        if(IsDisposed){made.Close();return;}
        controller=made;
        controller.IsVisible=Visible;
        controller.Bounds=new Rectangle(Point.Empty,page.ClientSize);
        var w=controller.CoreWebView2;
        var s=w.Settings;
        s.AreHostObjectsAllowed=false;s.IsWebMessageEnabled=false;s.IsPasswordAutosaveEnabled=false;s.IsGeneralAutofillEnabled=false;
        s.AreDevToolsEnabled=false;
        w.PermissionRequested+=(o,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        w.DownloadStarting+=(o,e)=>{e.Cancel=true;};
        w.LaunchingExternalUriScheme+=(o,e)=>{e.Cancel=true;};
        if(Reviewing){
            s.AreDefaultScriptDialogsEnabled=false;
            w.NotificationReceived+=(o,e)=>e.Handled=true;
            bool ready=false;
            Action refresh=()=>{
                bool same=SameChat(reviewUrl,w.Source);
                copyDraft.Enabled=ready&&same&&reviewBody!=""&&!used&&reviewSession!=null&&!reviewSession.blocked;
                SetReviewReady(ready&&same);
                address.Text=ready&&same?"附件或平台引用請直接使用下方的官方功能。":"尚未核對此頁面的對話，請返回 Hub。";
            };
            w.NewWindowRequested+=(o,e)=>{e.Handled=true;};
            w.NavigationStarting+=(o,e)=>{
                ready=copyDraft.Enabled=false;SetReviewReady(false);
                if(!SameChat(reviewUrl,e.Uri)){e.Cancel=true;address.Text="已擋下其他頁面。請返回 Hub 重新核對。";}
                else address.Text="正在開啟官方對話…";
            };
            w.SourceChanged+=(o,e)=>{if(!SameChat(reviewUrl,w.Source))ready=false;refresh();};
            w.NavigationCompleted+=(o,e)=>{ready=e.IsSuccess&&e.HttpStatusCode>=200&&e.HttpStatusCode<300;refresh();};
            w.Navigate(reviewUrl);
            if(Visible)controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
            return;
        }
        w.NewWindowRequested+=(o,e)=>{e.Handled=true;if(Allowed(source,e.Uri))w.Navigate(e.Uri);};
        w.NavigationStarting+=(o,e)=>{
            if(Allowed(source,e.Uri))return;
            e.Cancel=true;address.Text="已擋下離開官方網站的連結。";
        };
        w.SourceChanged+=(o,e)=>{
            if(!Allowed(source,w.Source))return;
            bool inbox=w.Source.TrimEnd('/').StartsWith(Home(source).TrimEnd('/'),StringComparison.Ordinal);
            address.Text=new Uri(w.Source).Host+(inbox?"　看到訊息列表就可以按「完成」。":"　請在下方官方頁面登入。");
        };
        w.Navigate(Home(source));
        controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }
}

// Links this PC to the owner's LINE account as one more device. LineReader.exe talks to LINE; this window shows
// what it asks for and passes nothing else on.
sealed class LinePairing : Form {
    readonly PictureBox image=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,Dock=DockStyle.Fill};
    readonly Label code=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",34,FontStyle.Bold)};
    readonly Label hint=new Label{AutoSize=true,MaximumSize=new Size(420,0),Margin=new Padding(0,10,0,12)};
    readonly Button action=new Button{Text="開始連結",AutoSize=true,Padding=new Padding(18,6,18,6),Margin=new Padding(0,0,0,12)};
    Process child;
    bool closing;
    internal bool Paired;
    internal LinePairing(Icon icon){
        Text="連結 LINE · NovaHub";Icon=icon;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft JhengHei UI",10);
        BackColor=Color.White;ForeColor=Color.FromArgb(34,43,70);
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        AutoSize=true;AutoSizeMode=AutoSizeMode.GrowAndShrink;
        var body=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Padding=new Padding(28,22,28,20)};
        body.Controls.Add(new Label{Text="把這台電腦加入你的 LINE 裝置",AutoSize=true,Font=new Font(Font.FontFamily,15,FontStyle.Bold),Margin=new Padding(0,0,0,10)});
        body.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(420,0),Text=
            "這不是 LINE 官方提供的連線方式。手機的裝置清單可能顯示 Android 或 Pixel 8，也可能讓你其他裝置登出。"+
            "不能接受的話請直接關閉，一般的 LINE 通知仍然可以使用。"});
        var stage=new Panel{Width=420,Height=290,Margin=new Padding(0,12,0,0)};
        stage.Controls.Add(image);stage.Controls.Add(code);
        body.Controls.Add(stage);body.Controls.Add(hint);body.Controls.Add(action);
        body.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(420,0),ForeColor=Color.DimGray,Text=
            "不要把條碼或驗證碼給別人看。登入資料只加密存在這台電腦，只有你的 Windows 帳戶能解開。"});
        Controls.Add(body);
        image.Visible=false;code.Text="LINE";code.ForeColor=Color.FromArgb(6,134,68);
        hint.Text="按下後才會連線，不會打開聊天室或傳送訊息。";
        action.Click+=async delegate{if(Paired)Close();else await Pair();};
        FormClosing+=delegate{closing=true;Clear();Stop();};
    }
    void Stop(){
        try{if(child!=null&&!child.HasExited)child.Kill();}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    void Clear(){
        var old=image.Image;image.Image=null;image.Visible=false;code.Text="";
        if(old!=null)old.Dispose();
    }
    internal string Showing {get{return image.Image!=null?"QR":code.Text;}}
    internal void Stage(Dictionary<string,object> message){
        object value;
        string status=message.TryGetValue("status",out value)?value as string:null;
        Clear();
        switch(status){
            case "QR":
                using(var stream=new MemoryStream(Convert.FromBase64String((string)message["image"])))
                using(var picture=Image.FromStream(stream))image.Image=new Bitmap(picture);
                image.Visible=true;
                hint.Text="用手機 LINE 掃描條碼，核對裝置後再決定要不要登入。";break;
            case "PIN":code.Text=message["code"] as string;hint.Text="在手機 LINE 輸入上面的驗證碼。";break;
            case "CHECK":hint.Text="正在核對帳號…";break;
            case "PAIRED":Paired=true;code.Text="已連結";action.Text="完成";hint.Text="連結好了。請確認你原本的 LINE 電腦版還能使用。";break;
            case "SCAN_EXPIRED":hint.Text="條碼過期或已取消，可以重新開始。";break;
            case "SEALING_UNAVAILABLE":hint.Text="無法確認訊息加密功能，所以沒有儲存這次連結。請在手機查看登入中的裝置。";break;
            case "QR_UNAVAILABLE":hint.Text="拿不到條碼，請先確認網路。";break;
            case "VERIFY_FAILED":hint.Text="手機沒有完成驗證，或已取消。";break;
            default:hint.Text="沒有完成連結。請在手機確認登入中的裝置。";break;
        }
    }
    async Task Pair(){
        action.Enabled=false;Clear();hint.Text="正在向 LINE 取得條碼…";
        try{
            if(!RelayTime.Trusted())throw new InvalidDataException();
            using(var p=Process.Start(AppHome.LineCommand("pair-ui"))){
                child=p;
                var drain=p.StandardError.ReadToEndAsync();
                try{
                    await p.StandardInput.WriteLineAsync("{\"consent\":\"pair-this-device\"}");p.StandardInput.Close();
                    string line;
                    while((line=await p.StandardOutput.ReadLineAsync())!=null&&!closing)
                        Stage(new JavaScriptSerializer{MaxJsonLength=4000000}.Deserialize<Dictionary<string,object>>(line));
                    if(!closing){
                        await Task.Run(()=>p.WaitForExit(15000));await drain;
                        if(!Paired&&image.Image!=null)throw new InvalidDataException();
                    }
                }finally{Stop();}
            }
        }catch(Exception){if(!closing){Clear();hint.Text="連結程式中斷，請再試一次。";}}
        finally{
            child=null;
            if(!closing){action.Enabled=true;if(!Paired)action.Text="重新連結";}
        }
    }
}
