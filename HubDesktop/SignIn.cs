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
sealed class SocialSignIn : Form {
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
    internal SocialSignIn(string name,string title,Icon icon){
        source=name;
        Text="登入 "+title+" · Agent Hub";Icon=icon;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft JhengHei UI",10);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(1100,area.Width*9/10),Math.Min(800,area.Height*85/100));
        MinimumSize=new Size(560,480);
        StartPosition=FormStartPosition.CenterScreen;
        address.Text="在這裡登入，看到訊息列表後按「完成」。";
        bar.Controls.Add(address);bar.Controls.Add(done);
        Controls.Add(page);Controls.Add(bar);
        done.Click+=delegate{Close();};
        page.Resize+=delegate{if(controller!=null)controller.Bounds=new Rectangle(Point.Empty,page.ClientSize);};
        Move+=delegate{if(controller!=null)controller.NotifyParentWindowPositionChanged();};
        FormClosed+=delegate{if(controller!=null){controller.Close();controller=null;}};
        Shown+=async delegate{
            try{await Open();}
            catch(Exception){if(!IsDisposed)address.Text="登入頁打不開，請關掉這個視窗再試一次。";}
        };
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
        controller.Bounds=new Rectangle(Point.Empty,page.ClientSize);
        var w=controller.CoreWebView2;
        var s=w.Settings;
        s.AreHostObjectsAllowed=false;s.IsWebMessageEnabled=false;s.IsPasswordAutosaveEnabled=false;s.IsGeneralAutofillEnabled=false;
        s.AreDevToolsEnabled=false;
        w.PermissionRequested+=(o,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        w.DownloadStarting+=(o,e)=>{e.Cancel=true;};
        w.LaunchingExternalUriScheme+=(o,e)=>{e.Cancel=true;};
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
        Text="連結 LINE · Agent Hub";Icon=icon;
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
