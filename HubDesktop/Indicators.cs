using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class Indicators : IDisposable {
    [ComImport,Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList {}
    [ComImport,Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3 {
        void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h);
        void SetActiveAlt(IntPtr h); void MarkFullscreenWindow(IntPtr h,bool full);
        void SetProgressValue(IntPtr h,ulong current,ulong total); void SetProgressState(IntPtr h,uint state);
        void RegisterTab(IntPtr tab,IntPtr parent); void UnregisterTab(IntPtr tab);
        void SetTabOrder(IntPtr tab,IntPtr before); void SetTabActive(IntPtr tab,IntPtr parent,uint reserved);
        void ThumbBarAddButtons(IntPtr h,uint count,IntPtr buttons);
        void ThumbBarUpdateButtons(IntPtr h,uint count,IntPtr buttons); void ThumbBarSetImageList(IntPtr h,IntPtr list);
        [PreserveSig] int SetOverlayIcon(IntPtr h,IntPtr icon,[MarshalAs(UnmanagedType.LPWStr)]string description);
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct Flash { public uint size;public IntPtr hwnd;public uint flags,count,timeout; }
    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref Flash state);
    readonly Form window;
    readonly NotifyIcon tray;
    internal ContextMenuStrip Menu {get{return tray.ContextMenuStrip;}}
    ITaskbarList3 taskbar;
    Icon number;
    int unread=-1;
    internal int Count {get{return unread;}}
    internal bool Foreground {get{return window.Visible&&window.WindowState!=FormWindowState.Minimized&&GetForegroundWindow()==window.Handle;}}
    internal int? OverlayResult {get;private set;}
    // Aggregate lifecycle receipts only. A request does not prove that
    // Windows actually signaled NIN_BALLOONSHOW for our tray icon.
    internal int LineTipRequests {get;private set;}
    internal int LineTipShown {get;private set;}
    internal int LineTipClosed {get;private set;}
    internal int LineTipFailed {get;private set;}
    internal int MessengerTipRequests {get;private set;}
    internal int InstagramTipRequests {get;private set;}
    internal int MessengerTipShown {get;private set;}
    internal int InstagramTipShown {get;private set;}
    internal int MessengerTipClosed {get;private set;}
    internal int InstagramTipClosed {get;private set;}
    internal int MessengerTipFailed {get;private set;}
    internal int InstagramTipFailed {get;private set;}
    internal event Action LineTipChanged=delegate{};
    internal Indicators(Form form,Action open,Action retry,Action exit,Action<string> visit){
        window=form;
        var menu=new ContextMenuStrip();
        menu.Items.Add("開啟 NovaHub",null,(s,e)=>open());
        menu.Items.Add("重新連線",null,(s,e)=>retry());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("結束 NovaHub",null,(s,e)=>exit());
        tray=new NotifyIcon {Icon=window.Icon,Text="NovaHub · 連線中",ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)open();};
        // Windows can deliver this from the action centre, long after the tip closed.
        tray.BalloonTipClicked+=(s,e)=>visit(lastTip);
        tray.BalloonTipShown+=(s,e)=>{
            if(currentTip=="line")LineTipShown++;
            if(currentTip=="messenger")MessengerTipShown++;
            if(currentTip=="instagram")InstagramTipShown++;
            LineTipChanged();
        };
        tray.BalloonTipClosed+=(s,e)=>{
            if(currentTip=="line")LineTipClosed++;
            if(currentTip=="messenger")MessengerTipClosed++;
            if(currentTip=="instagram")InstagramTipClosed++;
            currentTip=null;LineTipChanged();
        };
    }
    readonly System.Diagnostics.Stopwatch lineTip=new System.Diagnostics.Stopwatch();
    readonly System.Diagnostics.Stopwatch messengerTip=new System.Diagnostics.Stopwatch();
    readonly System.Diagnostics.Stopwatch instagramTip=new System.Diagnostics.Stopwatch();
    readonly System.Diagnostics.Stopwatch activeTip=new System.Diagnostics.Stopwatch();
    readonly Queue<string> waitingTips=new Queue<string>();
    string currentTip,lastTip;
    bool quiet;
    internal bool Quiet {set{quiet=value;if(value){waitingTips.Clear();Blink(false);}}}
    readonly System.Diagnostics.Stopwatch lastPriority=new System.Diagnostics.Stopwatch();
    internal void Priority(){
        if(lastPriority.IsRunning&&lastPriority.ElapsedMilliseconds<15000)return;
        lastPriority.Restart();Generic("常用聯絡人有新訊息 · New message from a favorite");
    }
    internal void Reminder(){Generic("有待處理事項到期 · Reminder due");}
    void Generic(string body){
        lastTip=null;
        try{tray.ShowBalloonTip(4500,"NovaHub",body,ToolTipIcon.None);}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    internal void Signal(string source,int count){
        if(quiet)return;
        if(count<1||Foreground||source!="line"&&source!="messenger"&&source!="instagram")return;
        bool line=source=="line";
        var elapsed=line?lineTip:source=="instagram"?instagramTip:messengerTip;
        if(elapsed.IsRunning&&elapsed.ElapsedMilliseconds<12000)return;
        // One NotifyIcon has a single balloon lifecycle. Keep a simultaneous
        // delivery on the other platform until the current balloon closes.
        if(currentTip!=null&&currentTip!=source&&activeTip.ElapsedMilliseconds<14000){
            if(!waitingTips.Contains(source))waitingTips.Enqueue(source);
            return;
        }
        currentTip=lastTip=source;activeTip.Restart();
        if(line)LineTipRequests++;else if(source=="instagram")InstagramTipRequests++;else MessengerTipRequests++;
        try{
            // Never include contact names, avatars or message text on the lock screen.
            tray.ShowBalloonTip(5000,"NovaHub",(line?"LINE":source=="instagram"?"Instagram":"Messenger")+" 有 "+count+" 則未讀通知",ToolTipIcon.None);
            elapsed.Restart();
        }catch(InvalidOperationException){TipFailed(source);}catch(System.ComponentModel.Win32Exception){TipFailed(source);}
    }
    void TipFailed(string source){
        currentTip=null;
        if(source=="line")LineTipFailed++;else if(source=="instagram")InstagramTipFailed++;else MessengerTipFailed++;
    }
    internal void FlushPending(Func<string,int> unreadFor){
        if(waitingTips.Count==0)return;
        if(Foreground){waitingTips.Clear();return;}
        if(currentTip!=null&&activeTip.ElapsedMilliseconds<14000)return;
        var source=waitingTips.Dequeue();
        Signal(source,unreadFor(source));LineTipChanged();
    }
    static Icon DrawNumber(int count){
        string value=count>99?"99+":count.ToString();
        using(var b=new Bitmap(64,64))
        using(var g=Graphics.FromImage(b))
        using(var red=new SolidBrush(Color.FromArgb(210,36,64)))
        using(var font=new Font("Segoe UI",value.Length==1?47:value.Length==2?37:28,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap}){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.FillEllipse(red,0,0,64,64);g.DrawString(value,font,Brushes.White,new RectangleF(-4,-1,72,64),format);
            var h=b.GetHicon();
            try{using(var raw=Icon.FromHandle(h))return (Icon)raw.Clone();}
            finally{DestroyIcon(h);}
        }
    }
    // A source that cannot be read while its folded official chat still holds something unsent.
    internal string Paused=null;
    // Windows allows 63 characters.
    internal static string Tip(int count,string status,string paused){
        string text="NovaHub · "+(status=="ready"?(count>0?count+" 則未讀與待處理":"沒有新訊息"):status=="down"?"連線中斷":"連線中")+
            (paused==null?"":" · "+paused+" 已暫停同步");
        return text.Length>63?text.Substring(0,62)+"…":text;
    }
    internal void Update(int count,string status,bool flash=true){
        bool isNew=unread>=0 && count>unread;
        tray.Text=Tip(count,status,Paused);
        if(count!=unread){
            var old=number;
            number=count>0?DrawNumber(count):null;
            tray.Icon=number??window.Icon;
            if(old!=null)old.Dispose();
            unread=count;
            window.Text=count>0?"("+count+") NovaHub":"NovaHub";
            Overlay();
            if(count==0)Blink(false);
            else if(!quiet&&flash&&isNew&&window.Visible&&GetForegroundWindow()!=window.Handle)Blink(true);
        }
    }
    internal void Blink(bool start){
        if(!window.Visible)return;
        var data=new Flash{size=(uint)Marshal.SizeOf(typeof(Flash)),hwnd=window.Handle,flags=start?2u:0u,count=start?3u:0u};
        FlashWindowEx(ref data);
    }
    internal void Overlay(){
        if(!window.Visible || !window.IsHandleCreated || unread<0)return;
        try {
            if(taskbar==null){taskbar=(ITaskbarList3)new TaskbarList();taskbar.HrInit();}
            OverlayResult=taskbar.SetOverlayIcon(window.Handle,number==null?IntPtr.Zero:number.Handle,tray.Text);
        } catch(COMException ex){OverlayResult=ex.ErrorCode;}
          catch(NotImplementedException ex){OverlayResult=ex.HResult;}
    }
    public void Dispose(){
        tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();
        if(number!=null)number.Dispose();
        if(taskbar!=null)Marshal.ReleaseComObject(taskbar);
    }
}
