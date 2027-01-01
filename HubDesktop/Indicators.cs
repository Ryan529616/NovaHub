using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// What a tip may say about one message. Looked up when the tip is shown,
// so a message that was read in the meantime never pops up.
sealed class TipNote {
    internal string key,source,name,text,photo;
    static string Brand(string source){
        return source=="line"?"LINE":source=="instagram"?"Instagram":source=="messenger"?"Messenger":"Threads";
    }
    // Oldest first. Windows cuts a title at 63 characters and a body at 255.
    internal static string[] Words(IList<TipNote> notes,bool locked){
        var last=notes[notes.Count-1];
        string app=Brand(last.source);
        // Never put contact names or message text on the lock screen.
        if(locked)return new[]{"NovaHub",app+" 有 "+notes.Count+" 則新訊息"};
        string name=SocialNotifications.Plain(last.name,40),text=SocialNotifications.Plain(last.text,180);
        return new[]{name==""?app:app+" · "+name,
            (text==""?"傳來新訊息":text)+(notes.Count>1?"\n另有 "+(notes.Count-1)+" 則新訊息":"")};
    }
}

// What a tip shows beside the text: the sender's photo with the app's icon on it, like a
// row in the inbox, or only the app's icon when there is no photo or the screen is locked.
static class TipPicture {
    const int Size=144;
    internal static Bitmap Draw(TipNote note,bool locked,string desktop){
        var art=SocialBadges.Read(desktop,note.source);
        // The corners of each icon, as a part of its width.
        float corner=art==null||note.source=="messenger"?.5f:.28f;
        var all=new RectangleF(0,0,Size,Size);
        var picture=new Bitmap(Size,Size,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(picture))
        using(var face=locked?null:Photo(note.photo)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            if(face==null){Logo(g,all,note.source,art,corner);return picture;}
            Fill(g,all,.5f,face);
            var place=new RectangleF(Size-58,Size-58,58,58);
            // A clear ring, so the icon stands out on light and dark tips.
            g.CompositingMode=CompositingMode.SourceCopy;
            using(var ring=Shape(RectangleF.Inflate(place,6,6),corner))g.FillPath(Brushes.Transparent,ring);
            g.CompositingMode=CompositingMode.SourceOver;
            Logo(g,place,note.source,art,corner);
        }
        return picture;
    }
    static Bitmap Photo(string data){
        const string prefix="data:image/jpeg;base64,";
        if(data==null||data.Length>24000||!data.StartsWith(prefix,StringComparison.Ordinal))return null;
        try{
            using(var input=new MemoryStream(Convert.FromBase64String(data.Substring(prefix.Length))))
            using(var image=Image.FromStream(input,false,true))return new Bitmap(image);
        }catch(FormatException){}catch(ArgumentException){}catch(ExternalException){}catch(OutOfMemoryException){}
        return null;
    }
    static GraphicsPath Shape(RectangleF r,float corner){
        float d=r.Width*corner*2;
        var path=new GraphicsPath();
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    // Fills the shape with the middle square of an image. A brush keeps the edge smooth, a clip does not.
    static void Fill(Graphics g,RectangleF to,float corner,Bitmap image){
        float side=Math.Min(image.Width,image.Height),scale=to.Width/side;
        using(var brush=new TextureBrush(image,WrapMode.TileFlipXY))
        using(var shape=Shape(to,corner)){
            brush.TranslateTransform(to.X-(image.Width-side)/2*scale,to.Y-(image.Height-side)/2*scale);
            brush.ScaleTransform(scale,scale);
            g.FillPath(brush,shape);
        }
    }
    static void Logo(Graphics g,RectangleF to,string source,byte[] art,float corner){
        if(art!=null){
            using(var input=new MemoryStream(art))
            using(var image=Image.FromStream(input))
            using(var copy=new Bitmap(image))g.DrawImage(copy,to);
            return;
        }
        // Without artwork on this computer: the colours and simple marks of the inbox, on a 24 unit grid.
        var state=g.Save();
        g.TranslateTransform(to.X,to.Y);g.ScaleTransform(to.Width/24,to.Height/24);
        var disc=new RectangleF(0,0,24,24);
        using(Brush fill=source=="instagram"?
            (Brush)new LinearGradientBrush(new PointF(3,24),new PointF(21,0),Color.Black,Color.Black){InterpolationColors=new ColorBlend{
                Colors=new[]{Color.FromArgb(238,117,51),Color.FromArgb(202,35,106),Color.FromArgb(128,81,221)},Positions=new[]{0f,.5f,1f}}}:
            new SolidBrush(source=="line"?Color.FromArgb(6,134,68):source=="messenger"?Color.FromArgb(65,105,243):Color.FromArgb(27,29,37))){
            g.FillEllipse(fill,disc);
            using(var pen=new Pen(Color.White,1.5f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
                if(source=="instagram"){
                    using(var box=Shape(new RectangleF(6,6,12,12),.27f))g.DrawPath(pen,box);
                    g.DrawEllipse(pen,9.4f,9.4f,5.2f,5.2f);g.FillEllipse(Brushes.White,14.5f,7.9f,1.5f,1.5f);
                }else if(source=="threads"){
                    g.DrawEllipse(pen,9.3f,9.3f,5.4f,5.4f);
                    g.DrawLine(pen,14.7f,9.3f,14.7f,13);g.DrawArc(pen,14.7f,11.4f,3.3f,3.3f,180,-180);
                    g.DrawArc(pen,6,6,12,12,0,-310);g.DrawLine(pen,18,12,18,13);
                }else{
                    using(var bubble=new GraphicsPath()){
                        bubble.AddArc(5.8f,5.8f,12.4f,11.6f,125,330);
                        bubble.AddLine(13,17.3f,8,18.8f);bubble.CloseFigure();
                        g.DrawPath(pen,bubble);
                    }
                    if(source=="messenger")g.DrawLines(pen,new[]{new PointF(8.8f,13),new PointF(11,10.4f),new PointF(13,12.6f),new PointF(15.2f,10.2f)});
                }
            }
        }
        g.Restore(state);
    }
}

// Messages that still need a tip, by key and oldest first. Whatever arrives within
// 12 seconds of the last tip from the same app waits and is then shown together.
sealed class TipQueue {
    readonly List<string> waiting=new List<string>();
    readonly Dictionary<string,long> shown=new Dictionary<string,long>();
    internal bool Empty {get{return waiting.Count==0;}}
    internal void Add(IEnumerable<string> keys){waiting.AddRange(keys.Where(k=>!waiting.Contains(k)));}
    internal void Clear(){waiting.Clear();}
    // Everything due from one app, or nothing. Messages that no longer need a tip are dropped.
    internal List<TipNote> Next(Func<string,TipNote> look,long now){
        var notes=waiting.Select(look).Where(n=>n!=null).ToList();
        var due=notes.FirstOrDefault(n=>!shown.ContainsKey(n.source)||now-shown[n.source]>=12000);
        var batch=notes.Where(n=>due!=null&&n.source==due.source).ToList();
        waiting.Clear();waiting.AddRange(notes.Except(batch).Select(n=>n.key));
        if(due!=null)shown[due.source]=now;
        return batch;
    }
}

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
    [DllImport("wtsapi32.dll")] static extern bool WTSQuerySessionInformationW(IntPtr server,int session,int info,out IntPtr buffer,out int size);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr buffer);
    // WTSSessionInfoEx of this session: level at 0, lock flag at 16 (1 is unlocked). Anything unknown counts as locked.
    internal static bool Locked(){
        IntPtr info;int size;
        if(!WTSQuerySessionInformationW(IntPtr.Zero,-1,25,out info,out size))return true;
        try{return size<20||Marshal.ReadInt32(info,0)!=1||Marshal.ReadInt32(info,16)!=1;}
        finally{WTSFreeMemory(info);}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct TrayData {
        public int size;public IntPtr hwnd;public int id,flags,message;public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string tip;
        public int state,stateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string text;
        public int timeout;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string title;
        public int look;public Guid guid;public IntPtr picture;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIconW(int action,ref TrayData data);
    readonly Form window;
    readonly NotifyIcon tray;
    readonly string desktop;
    IntPtr picture;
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
    internal Indicators(Form form,Action open,Action retry,Action exit,Action<TipNote> visit,Func<string,TipNote> note,string folder){
        window=form;look=note;desktop=folder;
        var menu=new ContextMenuStrip();
        menu.Items.Add("開啟 NovaHub",null,(s,e)=>open());
        menu.Items.Add("重新連線",null,(s,e)=>retry());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("結束 NovaHub",null,(s,e)=>exit());
        tray=new NotifyIcon {Icon=window.Icon,Text="NovaHub · 連線中",ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)open();};
        // Windows can deliver this from the action centre, long after the tip closed.
        tray.BalloonTipClicked+=(s,e)=>{if(clicked!=null)clicked();else visit(lastTip);};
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
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    long tipAt;
    readonly Func<string,TipNote> look;
    readonly TipQueue waiting=new TipQueue();
    string currentTip;
    TipNote lastTip;
    Action clicked;
    bool quiet;
    internal bool Quiet {set{quiet=value;if(value){waiting.Clear();Blink(false);}}}
    internal void Reminder(){Tell("有待處理事項到期 · Reminder due");}
    // click: what a click on this tip does, instead of opening Hub.
    internal void Tell(string text,Action click=null){
        if(click!=null&&quiet)return;
        lastTip=null;clicked=click;
        try{tray.ShowBalloonTip(4500,"NovaHub",text,ToolTipIcon.None);}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    internal void Signal(string[] keys){if(!quiet&&!Foreground)Queue(keys);}
    // The page asks for a favorite by key in focus mode, where everything else stays silent.
    internal void Priority(string key){Queue(new[]{key});}
    void Queue(string[] keys){
        waiting.Add(keys);
        FlushPending();
    }
    internal void FlushPending(){
        if(waiting.Empty)return;
        if(Foreground){waiting.Clear();return;}
        // One NotifyIcon has a single balloon lifecycle. Never replace a tip that is still up.
        if(currentTip!=null&&clock.ElapsedMilliseconds-tipAt<14000)return;
        var notes=waiting.Next(look,clock.ElapsedMilliseconds);
        if(notes.Count==0)return;
        Show(notes);LineTipChanged();
    }
    void Show(List<TipNote> notes){
        lastTip=notes[notes.Count-1];clicked=null;
        string source=currentTip=lastTip.source;
        tipAt=clock.ElapsedMilliseconds;
        if(source=="line")LineTipRequests++;else if(source=="instagram")InstagramTipRequests++;else if(source=="messenger")MessengerTipRequests++;
        try{
            bool locked=Locked();
            var words=TipNote.Words(notes,locked);
            if(!ShowPicture(words,lastTip,locked))tray.ShowBalloonTip(5000,words[0],words[1],ToolTipIcon.None);
        }catch(InvalidOperationException){TipFailed(source);}catch(System.ComponentModel.Win32Exception){TipFailed(source);}
    }
    // NotifyIcon has no way to add a picture. This sends the same request for the same tray icon with
    // one, so its shown, closed and clicked events still arrive. False means no tip was requested.
    bool ShowPicture(string[] words,TipNote note,bool locked){
        const BindingFlags inner=BindingFlags.Instance|BindingFlags.NonPublic;
        var id=typeof(NotifyIcon).GetField("id",inner);var owner=typeof(NotifyIcon).GetField("window",inner);
        var host=owner==null?null:owner.GetValue(tray) as NativeWindow;
        if(id==null||host==null||host.Handle==IntPtr.Zero)return false;
        var old=picture;
        try{using(var image=TipPicture.Draw(note,locked,desktop))picture=image.GetHicon();}
        catch(ExternalException){return false;}catch(ArgumentException){return false;}catch(OutOfMemoryException){return false;}
        // NIF_INFO with NIIF_USER and NIIF_LARGE_ICON.
        var data=new TrayData{size=Marshal.SizeOf(typeof(TrayData)),hwnd=host.Handle,id=(int)id.GetValue(tray),flags=16,
            title=words[0],text=words[1],timeout=5000,look=4|32,picture=picture};
        bool shown=Shell_NotifyIconW(1,ref data);
        if(old!=IntPtr.Zero)DestroyIcon(old);
        return shown;
    }
    void TipFailed(string source){
        currentTip=null;
        if(source=="line")LineTipFailed++;else if(source=="instagram")InstagramTipFailed++;else if(source=="messenger")MessengerTipFailed++;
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
        if(picture!=IntPtr.Zero)DestroyIcon(picture);
        if(taskbar!=null)Marshal.ReleaseComObject(taskbar);
    }
}
