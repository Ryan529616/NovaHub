using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed partial class Desktop {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    readonly Dictionary<int,string> bindings=new Dictionary<int,string>();
    readonly List<string> conflicts=new List<string>();
    readonly Button curtain=new Button {Dock=DockStyle.Fill,BackColor=Color.FromArgb(25,28,44),
        ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Text="NovaHub  ·  隱私模式\r\n\r\n按這裡恢復  /  Click to reveal"};
    bool privacy,mini,quiet,wasSignIn,returnTray;
    Rectangle priorSize;
    FormWindowState priorState;
    string accelerator;

    void Bind(int id,Keys key,string action){
        if(RegisterHotKey(Handle,id,0x4003,(uint)key))bindings.Add(id,action);
        else conflicts.Add(key.ToString());
    }
    void ClearKeys(){
        if(IsHandleCreated)foreach(int id in bindings.Keys)UnregisterHotKey(Handle,id);
        bindings.Clear();conflicts.Clear();
    }
    void SetKeys(string name){
        if(accelerator==name)return;
        if(name!="K"&&name!="J"&&name!="N"&&name!="Space"&&name!="off")return;
        ClearKeys();
        accelerator=name;
#if !FIXTURE
        if(name=="off")return;
        Bind(3121,(Keys)Enum.Parse(typeof(Keys),name),"quick");
        Bind(3122,Keys.P,"privacy");Bind(3123,Keys.M,"mini");
        Bind(3124,Keys.U,"unread");Bind(3125,Keys.B,"bookmark");
        Bind(3126,Keys.OemPeriod,"switch");
#endif
    }
    void ReportDesk(string action){
        if(closing||!loaded||web==null||!Local(web.Source))return;
        try{
            web.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(new{
                type="hub-desk-v1",action,mini,privacy,conflicts,
                resources=(action=="resources"&&personal!=null)?personal.Usage():null
            }));
        }catch(COMException){}catch(InvalidOperationException){}
    }
    void Shield(){
        privacy=!privacy;
        indicators.Quiet=privacy||quiet;
        if(privacy){
            wasSignIn=signIn!=null&&signIn.Visible;
            if(wasSignIn)signIn.Hide();
            curtain.Visible=true;curtain.BringToFront();
        }else{
            curtain.Visible=false;
            if(wasSignIn&&signIn!=null&&Visible)signIn.Show();
        }
        LayoutView();
        if(!privacy)FocusView();
        ReportDesk("shield");
    }
    void Compact(bool enable){
        if(enable==mini)return;
        mini=enable;
        if(mini){
            priorState=WindowState;
            priorSize=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
            WindowState=FormWindowState.Normal;
            var area=Screen.FromControl(this).WorkingArea;
            int w=Math.Min(area.Width,476*DeviceDpi/96),h=Math.Min(area.Height,650*DeviceDpi/96);
            Bounds=new Rectangle(area.Right-w,area.Bottom-h,w,h);
        }else{
            Bounds=priorSize;
            if(priorState==FormWindowState.Maximized)WindowState=priorState;
        }
        TopMost=mini;
    }
    void InvokeDaily(string action){
        if(closing||!loaded)return;
        if(action=="privacy"){Shield();return;}
        if(privacy||signIn!=null)return;
        if(action=="switch"&&personal!=null&&personal.Installed.Length>0){
            ShowHub();
            int index=Array.IndexOf(personal.Installed,personal.Current);
            PersonalCommand(personal.Installed[(index+1)%personal.Installed.Length],personalEnglish);
            return;
        }
        if(personal!=null)personal.FoldForDesk();
        if(action=="quick"&&!Visible)returnTray=true;
        if(action=="mini")Compact(!mini);
        ShowHub();
        ReportDesk(action);
    }
    async void DailyMessage(string value){
        if(value.StartsWith("keys:",StringComparison.Ordinal)){
            SetKeys(value.Substring(5));ReportDesk("keys");Record();return;
        }
        if(value=="quiet"||value=="normal"){
            quiet=value=="quiet";indicators.Quiet=quiet||privacy;Record();return;
        }
        if(value=="commit"){returnTray=false;return;}
        if(value=="dismiss"){
            if(returnTray&&!mini&&!privacy&&signIn==null)Hide();
            returnTray=false;return;
        }
        if(value.StartsWith("priority:",StringComparison.Ordinal)){
            if(quiet&&!privacy&&!indicators.Foreground)indicators.Priority(value.Substring(9));
            return;
        }
        if(value=="due"&&!quiet&&!privacy&&!indicators.Foreground){indicators.Reminder();return;}
        if(!Visible||!loaded||!indicators.Foreground)return;
        if(value=="privacy"){Shield();return;}
        if(privacy||signIn!=null)return;
        if(value=="mini"){
            if(personal!=null)personal.FoldForDesk();
            Compact(!mini);ReportDesk("size");return;
        }
        if(value.StartsWith("sleep:",StringComparison.Ordinal)&&personal!=null){
            await personal.Rest(value.Substring(6));
            ReportDesk("resources");
        }
        if(value=="resources")ReportDesk("resources");
    }
}
