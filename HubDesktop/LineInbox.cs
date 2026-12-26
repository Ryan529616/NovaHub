using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using UIA;
using Element=UIA.IUIAutomationElement;

// Only the existing chat-list UI. No timeline, window activation, search,
// typing, menu selection, notification dismissal or account database access.
static class LineInbox {
    const TreeScope Children=TreeScope.TreeScope_Children, Desc=TreeScope.TreeScope_Descendants;
    static readonly Regex Date=new Regex(@"^(?:\d{4}年\d{1,2}月\d{1,2}日|\d{1,2}/\d{1,2}(?:/\d{2,4})?|今天|昨天|Today|Yesterday|週[一二三四五六日]|星期[一二三四五六日]|(?:上午|下午|AM|PM)?\s*\d{1,2}:\d\d(?:\s*(?:AM|PM))?)$",RegexOptions.IgnoreCase);
    internal static InboxRow Parse(string label){
        if(String.IsNullOrEmpty(label)||label.Length>2400)return null;
        var fields=label.Split(new[]{", "},StringSplitOptions.None);
        int end=Array.FindLastIndex(fields,x=>Date.IsMatch(x.Trim()));
        if(end<2||fields[0].Length==0||fields[0].Length>100)return null;
        string name=fields[0].Trim();
        int start=1,count=0;
        bool group=Regex.IsMatch(fields[start],@"^\d+人$");
        if(group)start++;
        if(start<end-1&&Regex.IsMatch(fields[start],@"^[1-9]\d{0,5}\+?$")){
            count=Int32.Parse(fields[start].TrimEnd('+'));
            start++;
        }
        if(start>=end||name.Length==0)return null;
        string preview=String.Join(", ",fields,start,end-start).Trim();
        if(preview.Length==0)return null;
        // A plain, already-read LINE row does not identify who wrote it.
        // Use only explicit sender attribution; do not infer from its date.
        bool incoming=!group&&name!="你"&&name!="您"&&name!="我"&&name!="You"&&
            preview.StartsWith(name,StringComparison.Ordinal)&&
            Regex.IsMatch(preview.Substring(name.Length),@"^(?:[：:]\s*\S|\s*(?:已?傳送了?|已?送出了?)(?:一張|一個|一則|一段)?(?:貼圖|照片|圖片|影片|語音訊息|檔案)[。！!]?$| sent (?:a |an )?(?:photo|picture|sticker|video|file)\.?$)",RegexOptions.IgnoreCase);
        return new InboxRow{id=name,title=name,count=count,unread=count>0,preview=preview,IsGroup=group,incoming=incoming,timestamp=fields[end].Trim()};
    }
    internal static InboxPage Read(Func<InboxRow,bool> photo=null,bool monitor=false,LineClockReader clocks=null){
        var api=(IUIAutomation2)new CUIAutomation8();
        api.AutoSetFocus=0;api.ConnectionTimeout=1200;api.TransactionTimeout=1500;
        if(api.AutoSetFocus!=0)return InboxPage.Failed("route");
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                 "LINE","bin","current","LINE.exe");
        Element root=null;
        IntPtr handle=IntPtr.Zero;
        string instance=null;
        foreach(var proc in Process.GetProcessesByName("LINE"))using(proc){
            if(proc.MainWindowHandle==IntPtr.Zero||!String.Equals(proc.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))continue;
            if(root!=null)return InboxPage.Failed("route");
            handle=proc.MainWindowHandle;
            instance=proc.Id+"/"+proc.StartTime.ToUniversalTime().Ticks+"/"+handle;
            root=api.ElementFromHandle(handle);
            if(root.CurrentProcessId!=proc.Id||root.CurrentClassName!="AllInOneWindow")return InboxPage.Failed("route");
        }
        if(root==null)return InboxPage.Failed("closed");
        var panels=root.FindAll(Desc,api.CreatePropertyCondition(30012,"MainChatPanel"));
        if(panels.Length!=1)return InboxPage.Failed("empty");
        var panel=panels.GetElement(0);
        var fields=panel.FindAll(Desc,api.CreatePropertyCondition(30012,"LcTextField"));
        if(fields.Length!=1)return InboxPage.Failed("empty");
        var search=fields.GetElement(0).GetCurrentPattern(10002) as IUIAutomationValuePattern;
        if(search==null||!String.IsNullOrEmpty(search.CurrentValue))return InboxPage.Failed("search");
        var lists=panel.FindAll(Children,api.CreatePropertyCondition(30012,"LcListView"));
        if(lists.Length!=1)return InboxPage.Failed("empty");
        var list=lists.GetElement(0);
        if(list.CurrentControlType!=50008)return InboxPage.Failed("empty");
        // Bulk properties cover the list LINE already exposes via accessibility.
        // No scrolling, selection, or calls into a conversation view.
        var cache=api.CreateCacheRequest();
        foreach(int prop in new[]{30000,30001,30002,30005,30012})cache.AddProperty(prop);
        var items=list.FindAllBuildCache(Children,api.CreatePropertyCondition(30003,50000),cache);
        int process=root.CurrentProcessId;
        var visible=list.CurrentBoundingRectangle;
        var rows=new List<InboxRow>();
        var candidates=new Dictionary<InboxRow,Element>();
        var clockTargets=new Dictionary<InboxRow,Element>();
        bool canDraw=LinePhoto.CanDraw(handle);
        for(int i=0;i<items.Length;i++){
            var e=items.GetElement(i);
            if(e.CachedProcessId!=process||!String.IsNullOrEmpty(e.CachedClassName))continue;
            var row=Parse(e.CachedName);
            if(row==null)continue;
            try{
                var key=e.GetCachedPropertyValue(30000) as int[];
                if(key!=null&&key.Length>0)
                    row.LineToken=instance+"/"+String.Join(".",key)+(row.IsGroup?"/group/":"/direct/")+row.title;
            }catch(COMException){ /* Do not reuse a picture without a stable row handle. */ }
            var box=e.CachedBoundingRectangle;
            row.above=visible.top-box.top;
            row.below=box.bottom-visible.bottom;
            rows.Add(row);
            if(clocks!=null&&canDraw&&LineClockReader.Eligible(row,DateTime.Today)
                &&row.above<=0&&row.below<=0)clockTargets[row]=e;
            if(canDraw&&photo!=null&&photo(row)){
                int inset=(box.bottom-box.top)/10;
                if(row.above<=inset&&row.below<=inset)candidates.Add(row,e);
            }
        }
        foreach(var entry in candidates){
            var row=entry.Key;
            if(rows.Count(r=>r.id==row.id)!=1||!String.IsNullOrEmpty(search.CurrentValue))continue;
            try{
                if(!LinePhoto.InView(list,entry.Value))continue;
                row.PhotoAttempted=true;
                row.Avatar=LinePhoto.Read(handle,list,entry.Value,row);
            }catch(COMException){}catch(InvalidOperationException){}catch(ExternalException){}catch(ArgumentException){}
        }
        if(clocks!=null&&api.AutoSetFocus==0&&String.IsNullOrEmpty(search.CurrentValue)){
            clocks.Check(handle,list,rows,clockTargets);
        }
        if(api.AutoSetFocus!=0||!String.IsNullOrEmpty(search.CurrentValue))return InboxPage.Failed("search");
        var page=new InboxPage{state=rows.Count>0?"ready":"empty",rows=rows};
        if(monitor&&canDraw&&items.Length>0){
            try{page.idleAnchor=LineAvatarSweep.Anchor(handle,list,items.GetElement(0));}
            catch(COMException){}catch(InvalidOperationException){}
        }
        return page;
    }
}

// LINE sometimes exposes a date via accessibility while drawing the hour
// and minute separately. Only inspect the clock corner of an existing row.
// No window activation, selection, scrolling, or persisted screen captures.
sealed class LineClockReader {
    sealed class Sample {
        public string label;
        public int hits;
        public DateTime retry;
    }
    readonly Dictionary<string,Sample> seen=new Dictionary<string,Sample>();
    static readonly Regex Label=new Regex(@"\A(上午|下午)([1-9]|1[0-2]):[0-5][0-9]\z");
    internal static bool Eligible(InboxRow r,DateTime today){
        return r!=null&&!String.IsNullOrEmpty(r.LineToken)&&(r.unread||r.incoming)&&
           (r.timestamp==today.ToString("yyyy年M月d日",System.Globalization.CultureInfo.InvariantCulture)||r.timestamp=="今天"||r.timestamp=="Today");
    }
    internal static string Agree(IEnumerable<string> readings){
        var clock=readings.Where(x=>!String.IsNullOrWhiteSpace(x))
            .Select(x=>Regex.Replace(x.Normalize(System.Text.NormalizationForm.FormKC),@"\s",""))
            .Where(x=>Label.IsMatch(x)).ToList();
        return clock.Count>=3&&clock.Distinct().Count()==1?clock[0]:null;
    }
    Windows.Media.Ocr.OcrEngine engine;
    internal string Decode(Bitmap image){
        if(engine==null)engine=Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hant-TW"));
        if(engine==null)return null;
        var readings=new List<string>();
        var bg=image.GetPixel(image.Width-3,3);
        foreach(int zoom in new[]{3,4,5,6,7}){
            int w=image.Width*zoom+40,h=image.Height*zoom+40;
            byte[] bytes=Enumerable.Repeat((byte)255,w*h).ToArray();
            try{
                for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){
                    var c=image.GetPixel(x,y);
                    byte value=(byte)Math.Max(0,255-Math.Abs(c.R-bg.R)-Math.Abs(c.G-bg.G)-Math.Abs(c.B-bg.B));
                    for(int j=0;j<zoom;j++)for(int i=0;i<zoom;i++)
                        bytes[(20+y*zoom+j)*w+20+x*zoom+i]=value;
                }
                using(var bmp=new Windows.Graphics.Imaging.SoftwareBitmap(Windows.Graphics.Imaging.BitmapPixelFormat.Gray8,w,h)){
                    bmp.CopyFromBuffer(bytes.AsBuffer());
                    var result=engine.RecognizeAsync(bmp).AsTask().GetAwaiter().GetResult();
                    readings.Add(result.Text);
                }
            }finally{Array.Clear(bytes,0,bytes.Length);}
        }
        return Agree(readings);
    }
    internal void Check(IntPtr window,Element list,List<InboxRow> rows,Dictionary<InboxRow,Element> targets){
        int budget=2;
        var alive=new HashSet<string>();
        var today=DateTime.Today;
        foreach(var entry in targets){
            var row=entry.Key;
            if(rows.Count(r=>r.id==row.id)!=1)continue;
            var key=NotificationHistory.Key(new InboxRow{id=row.LineToken+"\n"+today.Ticks+"\n"+row.count+"\n"+row.preview});
            alive.Add(key);
            Sample sample;
            if(!seen.TryGetValue(key,out sample))seen[key]=sample=new Sample();
            if(sample.hits<2&&budget>0&&DateTime.UtcNow>=sample.retry){
                budget--;
                string clock=null;
                try{clock=LinePhoto.ReadClock(window,list,entry.Value,row,this);}
                catch(Exception){engine=null;} // Optional OCR must not take the source offline.
                if(clock==null||sample.label!=null&&clock!=sample.label){
                    sample.hits=0;sample.label=null;sample.retry=DateTime.UtcNow.AddMinutes(2);
                }else{sample.label=clock;sample.hits++;}
            }
            if(sample.hits>=2&&today==DateTime.Today){
                row.timestamp=sample.label;
                row.ScreenClock=true;
            }
        }
        foreach(var key in seen.Keys.Where(k=>!alive.Contains(k)).ToArray())seen.Remove(key);
    }
}

// Neither a display name nor a row position alone identifies a LINE contact.
// Only reuse an image while the same live element remains in the list.
sealed class LinePhotoMemory {
    sealed class Picture {
        internal string photo;
        internal DateTime at;
    }
    Dictionary<string,Picture> entries=new Dictionary<string,Picture>();
    internal int Count {get{return entries.Count;}}
    internal void Clear(){entries.Clear();}
    internal Func<InboxRow,bool> Warmup(){
        var current=new HashSet<string>(entries.Where(e=>e.Value.at>DateTime.UtcNow.AddMinutes(-3)).Select(e=>e.Key));
        return r=>r.LineToken!=null&&!current.Contains(r.LineToken);
    }
    internal void Update(InboxPage page){
        if(page.state!="ready"||page.rows==null){Clear();return;}
        var next=new Dictionary<string,Picture>();
        foreach(var row in page.rows){
            if(row.LineToken==null)continue;
            if(page.rows.Count(r=>r.title==row.title)!=1||page.rows.Count(r=>r.LineToken==row.LineToken)!=1){
                row.Avatar=null;continue;
            }
            Picture existing;
            if(row.Avatar!=null)next[row.LineToken]=new Picture{photo=row.Avatar,at=DateTime.UtcNow};
            else if(!row.PhotoAttempted&&entries.TryGetValue(row.LineToken,out existing)){
                next[row.LineToken]=existing;
                row.Avatar=existing.photo;
            }
        }
        entries=next;
    }
}

// Ask the verified LINE client to draw into a row-sized off-screen bitmap.
// Never copy the desktop or use the full-window rendering mode: it ignores
// the viewport offset on this client and returns unrelated pixels.
static class LinePhoto {
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr h,ref Point p);
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("gdi32.dll")]static extern bool SetViewportOrgEx(IntPtr dc,int x,int y,IntPtr ignored);
    [DllImport("gdi32.dll")]static extern int SaveDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern bool RestoreDC(IntPtr dc,int id);
    static Rectangle Box(Element e){
        var r=e.CurrentBoundingRectangle;
        return Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom);
    }
    internal static bool CanDraw(IntPtr window){return IsWindowVisible(window)&&!IsIconic(window);}
    internal static bool InView(Element list,Element item){
        return item.CurrentIsOffscreen==0&&Fits(Box(list),Box(item));
    }
    internal static bool Fits(Rectangle area,Rectangle row){
        int inset=row.Height/10;
        return row.Height>0&&area.Contains(Rectangle.FromLTRB(row.Left,row.Top+inset,row.Right,row.Bottom-inset));
    }
    static bool Same(InboxRow x,InboxRow y){
        return x!=null&&x.title==y.title&&x.preview==y.preview&&x.count==y.count&&x.IsGroup==y.IsGroup;
    }
    internal static string ReadClock(IntPtr h,Element list,Element element,InboxRow requested,LineClockReader reader){
        int pid,front;
        if(!CanDraw(h)||GetWindowThreadProcessId(h,out pid)==0||element.CurrentProcessId!=pid||
           list.CurrentProcessId!=pid||GetWindowThreadProcessId(GetForegroundWindow(),out front)==0||front==pid)return null;
        var bounds=Box(list);var row=Box(element);int side=row.Height;
        if(!bounds.Contains(row)||Math.Abs(row.Left-bounds.Left)>2||row.Width<2*side||
            side<60||side>190||Math.Abs(side-GetDpiForWindow(h)*.75)>3)return null;
        var label=element.CachedName;
        if(!Same(LineInbox.Parse(label),requested)||element.CurrentName!=label||element.CurrentIsOffscreen!=0)return null;
        int width=side*97/72,height=side*27/72;
        var origin=new Point(row.Right-width,row.Top+side*6/72);
        if(!ScreenToClient(h,ref origin)||origin.X<0||origin.Y<0)return null;
        using(var image=new Bitmap(width,height,PixelFormat.Format24bppRgb)){
            using(var g=Graphics.FromImage(image)){
                var dc=g.GetHdc();int saved=SaveDC(dc);
                try{
                    if(saved==0||!SetViewportOrgEx(dc,-origin.X,-origin.Y,IntPtr.Zero)||!PrintWindow(h,dc,1))return null;
                }finally{if(saved!=0)RestoreDC(dc,saved);g.ReleaseHdc(dc);}
            }
            if(!CanDraw(h)||Box(element)!=row||Box(list)!=bounds||element.CurrentName!=label)return null;
            var clock=reader.Decode(image);
            return CanDraw(h)&&Box(element)==row&&Box(list)==bounds&&element.CurrentName==label?clock:null;
        }
    }
    internal static string Read(IntPtr h,Element list,Element element,InboxRow requested){
        int pid;
        if(!IsWindowVisible(h)||IsIconic(h)||GetWindowThreadProcessId(h,out pid)==0||
           element.CurrentProcessId!=pid||list.CurrentProcessId!=pid||element.CurrentIsOffscreen!=0)return null;
        var bounds=Box(list);
        var row=Box(element);
        int side=row.Height;
        if(!Fits(bounds,row)||Math.Abs(row.Left-bounds.Left)>2||side<60||side>300||
           row.Width<side*2||Math.Abs(side-GetDpiForWindow(h)*.75)>3||
           !Same(LineInbox.Parse(element.CurrentName),requested))return null;
        int inset=bounds.Contains(row)?0:side/10;
        var origin=new Point(row.Left,row.Top+inset);
        if(!ScreenToClient(h,ref origin)||origin.X<0||origin.Y<0)return null;
        using(var pixels=new Bitmap(side,side-2*inset,PixelFormat.Format24bppRgb)){
            using(var g=Graphics.FromImage(pixels)){
                var dc=g.GetHdc();
                int saved=SaveDC(dc);
                try{
                    if(saved==0||!SetViewportOrgEx(dc,-origin.X,-origin.Y,IntPtr.Zero)||
                       !PrintWindow(h,dc,1 /* PW_CLIENTONLY */))return null;
                }finally{if(saved!=0)RestoreDC(dc,saved);g.ReleaseHdc(dc);}
            }
            if(IsIconic(h)||!IsWindowVisible(h)||Box(element)!=row||Box(list)!=bounds||
               !Same(LineInbox.Parse(element.CurrentName),requested))return null;
            if(inset==0)return Crop(pixels);
            // A few pixels of row padding may lie outside the viewport.
            // Do not capture neighbouring controls to fill those strips.
            using(var square=new Bitmap(side,side,PixelFormat.Format24bppRgb)){
                using(var g=Graphics.FromImage(square)){
                    g.Clear(pixels.GetPixel(3,3));
                    g.DrawImageUnscaled(pixels,0,inset);
                }
                return Crop(square);
            }
        }
    }
    internal static string Crop(Bitmap pixels){
        // 72 logical-pixel row: centre at (45,36), radius about 26.
        // Require a circular non-background patch, with quiet outer margins.
        int side=pixels.Height;
        if(side!=pixels.Width||side<60||side>300)return null;
        var bg=pixels.GetPixel(3,3);
        int inside=0,outside=0,quadrants=0;
        for(int j=0;j<36;j++)for(int i=0;i<36;i++){
            double dx=i-22,dy=j-17.5,d2=dx*dx+dy*dy;
            var c=pixels.GetPixel((2*i+1)*side/72,(2*j+1)*side/72);
            if(Math.Abs(c.R-bg.R)+Math.Abs(c.G-bg.G)+Math.Abs(c.B-bg.B)<30)continue;
            if(d2<144){inside++;quadrants|=1<<((dx>0?1:0)+(dy>0?2:0));}
            if(d2>225)outside++;
        }
        if(inside<70||outside>24||quadrants!=15)return null;
        int size=(int)Math.Round(side*2.0/3);
        var src=new Rectangle((int)Math.Round(side*.625-size*.5),(side-size)/2,size,size);
        using(var thumb=new Bitmap(72,72))
        using(var output=new MemoryStream()){
            using(var canvas=Graphics.FromImage(thumb)){
                canvas.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                canvas.DrawImage(pixels,new Rectangle(0,0,72,72),src,GraphicsUnit.Pixel);
            }
            thumb.Save(output,ImageFormat.Jpeg);
            return "data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
        }
    }
}
