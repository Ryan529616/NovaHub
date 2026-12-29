// Bounded background refresh and the explicit one-shot maintenance tool.
// Only positions the verified, covered LINE inbox. No cursor, keyboard, clicks,
// selection, conversation panes or reading the LINE account store.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using UIA;
using E=UIA.IUIAutomationElement;

// A full successful check is due at most every six hours, including across
// restarts. New unfilled notifications bypass that interval, not the idle gate.
sealed class LineRefreshPlan {
    readonly string stamp;
    string anchor;
    DateTime idleSince,lastSample,retryAfter,fullDue;
    bool full;
    internal LineAvatarSweep.ReturnPoint Pending {get;private set;}
    public string state="waiting";
    int scans,changed,moves,targets,captured,markerChanges;
    bool restored,focusSame;
    internal LineRefreshPlan(string folder){
        stamp=Path.Combine(folder,"line-photo-refreshed");
        try{
            var last=File.GetLastWriteTimeUtc(stamp);
            if(last<=DateTime.UtcNow)fullDue=last.AddHours(6);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal object Diagnostics(){
        return new {state=state,scans=scans,targets=targets,captured=captured,updated=changed,
            moves=moves,restored=restored,returnPending=Pending!=null,focusSame=focusSame,markerChanges=markerChanges};
    }
    internal void Reset(){anchor=null;Pending=null;state="waiting";}
    internal bool Due(string frame,DateTime now,out bool checkAll){
        // The clock was set back: no wait here is longer than half an hour.
        if(retryAfter-now>TimeSpan.FromMinutes(30))retryAfter=now;
        checkAll=now>=fullDue;
        if(Pending!=null&&frame!=null&&Pending.anchor!=frame)Pending=null;
        if(frame==null||frame!=anchor||now<lastSample||now-lastSample>TimeSpan.FromSeconds(12)){
            idleSince=now;anchor=frame;
        }
        lastSample=now;
        return anchor!=null&&(now>=retryAfter||Pending!=null)&&now-idleSince>=TimeSpan.FromSeconds(60);
    }
    internal void Start(bool checkAll){state="running";full=checkAll;scans++;}
    internal void Finish(LineAvatarSweep.Result r,int updates,DateTime now){
        state=r.status;targets=r.targets;captured=r.pictures.Count;changed=updates;
        Pending=r.pending;
        moves=r.moves;restored=r.start==r.end;focusSame=r.sameFocus;markerChanges=r.changed;
        anchor=null;
        retryAfter=now.AddMinutes(r.status=="complete"?2:r.status=="partial"?30:5);
        if(full&&r.status=="complete"){
            fullDue=now.AddHours(6);
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(stamp));
                File.WriteAllBytes(stamp,new byte[0]);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

static class LineAvatarSweep {
    const TreeScope Desc=TreeScope.TreeScope_Descendants,Children=TreeScope.TreeScope_Children;
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",SetLastError=true)]
    static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr wp,IntPtr lp,uint flags,uint ms,out IntPtr result);

    static int Pid(IntPtr h){int p;GetWindowThreadProcessId(h,out p);return p;}
    static Rectangle Rect(E e){
        var r=e.CurrentBoundingRectangle;return Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom);
    }
    static bool Covered(IntPtr h,Rectangle area){
        for(int i=0;i<7;i++)for(int j=0;j<9;j++){
            var p=new Point(area.Left+(i*2+1)*area.Width/14,area.Top+(j*2+1)*area.Height/18);
            if(GetAncestor(WindowFromPoint(p),2)==h)return false;
        }
        return true;
    }
    static bool Wheel(IntPtr h,int pid,Rectangle area,int delta){
        var p=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
        if(p.X<short.MinValue||p.X>short.MaxValue||p.Y<short.MinValue||p.Y>short.MaxValue||
           Pid(h)!=pid||Pid(GetForegroundWindow())==pid||!IsWindowEnabled(h)||!LinePhoto.CanDraw(h))return false;
        foreach(int k in new[]{1,2,4,16,17,18})if(GetAsyncKeyState(k)<0)return false;
        IntPtr result;
        return SendMessageTimeout(h,0x020A,new IntPtr(delta<<16),new IntPtr((p.Y<<16)|(p.X&65535)),
                                  0x0022,400,out result)!=IntPtr.Zero;
    }
    static E Only(E root,TreeScope scope,IUIAutomation2 api,string name){
        var group=root.FindAll(scope,api.CreatePropertyCondition(30012,name));
        if(group.Length!=1)throw new InvalidOperationException();
        return group.GetElement(0);
    }
    static Dictionary<string,int> Markers(InboxPage page){
        if(page.state!="ready"||page.rows.Any(r=>r.LineToken==null))throw new InvalidOperationException();
        return page.rows.ToDictionary(r=>r.LineToken,r=>r.count);
    }
    static int Changed(Dictionary<string,int> a,Dictionary<string,int> b){
        return a.Count(o=>!b.ContainsKey(o.Key)||b[o.Key]!=o.Value)+b.Keys.Except(a.Keys).Count();
    }
    internal sealed class Result {
        internal string status="unsafe";
        internal int moves,start,end,changed,targets;
        internal bool sameFocus;
        internal ReturnPoint pending;
        internal readonly Dictionary<string,InboxRow> pictures=new Dictionary<string,InboxRow>();
        internal bool Valid {get{return status=="complete"||status=="partial";}}
    }
    internal sealed class ReturnPoint {
        internal string anchor;
        internal int origin;
        internal int[] undo;
    }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    static bool Inactive(IntPtr h,Rectangle area){
        var fg=GetForegroundWindow();
        Point cursor;
        if(fg==IntPtr.Zero||Pid(fg)==Pid(h)||!GetCursorPos(out cursor)||!LinePhoto.CanDraw(h)||
           !IsWindowEnabled(h)||Pid(WindowFromPoint(cursor))==Pid(h)||!Covered(h,area))return false;
        foreach(int k in new[]{1,2,4,16,17,18})if(GetAsyncKeyState(k)<0)return false;
        return true;
    }
    static string Frame(IntPtr h,Rectangle area,E first){
        return Pid(h)+"/"+h+"/"+area+"/"+String.Join(".",first.GetRuntimeId())+"/"+(area.Top-Rect(first).Top);
    }
    internal static string Anchor(IntPtr h,E list,E first){
        var area=Rect(list);
        if(!Inactive(h,area))return null;
        var sel=list.GetCurrentPattern(10001) as IUIAutomationSelectionPattern;
        if(sel==null||sel.GetCurrentSelection().Length!=0)return null;
        return Frame(h,area,first);
    }
    // Drive a short reversible excursion from the actual start. Do not run
    // into either scroll limit from the middle: a clipped wheel cannot be
    // undone by the opposite delta. Leave tiny edge fragments for next time.
    internal static int Step(int remaining,int rowHeight,bool edgeOrigin){
        if(remaining<=0||rowHeight<=0)return 0;
        if(edgeOrigin||remaining>=5*rowHeight)return 240;
        if(remaining*2>=5*rowHeight)return 120;
        if(remaining*4>=3*rowHeight)return 30;
        if(remaining*3>=rowHeight)return 10;
        if(remaining*7>=rowHeight)return 3;
        return remaining*14>=rowHeight?1:0;
    }
    internal static Result Scan(string expected,HashSet<string> targets,Func<bool> cancel,ReturnPoint resume=null){
        var report=new Result{targets=targets.Count};
        if(targets.Count==0&&resume==null)return report;
        try{
            using(var gate=new Mutex(false,@"Local\AgentHubLineAvatarScan")){
                try{if(!gate.WaitOne(0))return report;}catch(AbandonedMutexException){}
                try{Collect(expected,targets,cancel,report,resume);}
                finally{gate.ReleaseMutex();}
            }
        }catch(Exception){report.status="error";}
        return report;
    }
    static void Collect(string expected,HashSet<string> targets,Func<bool> cancel,Result report,ReturnPoint resume){
        if(cancel())return;
        var api=(IUIAutomation2)new CUIAutomation8();
        api.AutoSetFocus=0;api.ConnectionTimeout=1200;api.TransactionTimeout=1500;
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                 "LINE","bin","current","LINE.exe");
        using(var proc=Process.GetProcessesByName("LINE").Single(p=>p.MainWindowHandle!=IntPtr.Zero)){
            if(!String.Equals(proc.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return;
            var h=proc.MainWindowHandle;
            var root=api.ElementFromHandle(h);
            if(root.CurrentProcessId!=proc.Id||root.CurrentClassName!="AllInOneWindow")return;
            var panel=Only(root,Desc,api,"MainChatPanel");
            var search=Only(panel,Desc,api,"LcTextField").GetCurrentPattern(10002) as IUIAutomationValuePattern;
            var list=Only(panel,Children,api,"LcListView");
            var selected=list.GetCurrentPattern(10001) as IUIAutomationSelectionPattern;
            var items=list.FindAll(Children,api.CreatePropertyCondition(30003,50000));
            var area=Rect(list);
            if(items.Length==0||list.CurrentControlType!=50008||selected==null||search==null)return;
            var first=items.GetElement(0);
            var last=items.GetElement(items.Length-1);
            if(expected==null||Anchor(h,list,first)!=expected)return;
            var startWindow=GetForegroundWindow();
            int height=Rect(first).Height;
            if(height<60||height>300||area.Height<height*4)return;
            Func<int> offset=()=>Rect(list).Top-Rect(first).Top;
            Func<bool> safe=()=>api.AutoSetFocus==0&&!proc.HasExited&&Pid(h)==proc.Id&&
                Inactive(h,area)&&Rect(list)==area&&String.IsNullOrEmpty(search.CurrentValue)&&
                selected.GetCurrentSelection().Length==0;
            int origin=report.start=report.end=offset();
            int limit=Rect(last).Bottom-Rect(first).Top-area.Height;
            if(origin<0||limit<origin||!safe())return;
            var baseline=LineInbox.Read();
            var before=Markers(baseline);
            if(!targets.IsSubsetOf(before.Keys)||offset()!=origin)return;
            if(resume!=null){
                if(expected!=resume.anchor||resume.origin<0||resume.origin>limit)return;
                int current=origin;
                report.start=resume.origin;
                foreach(var delta in resume.undo){
                    if(current==resume.origin||!safe()||current!=offset()||cancel()||
                       Math.Sign(delta)!=Math.Sign(current-resume.origin)||!Wheel(h,proc.Id,area,delta))break;
                    Thread.Sleep(245);report.moves++;
                    current=offset();
                }
                report.end=offset();
                report.changed=Changed(before,Markers(LineInbox.Read()));
                report.sameFocus=startWindow==GetForegroundWindow();
                report.status=report.end==resume.origin?"returned":"positionChanged";
                return;
            }
            bool edge=origin==0||origin==limit;
            var timer=Stopwatch.StartNew();
            bool interrupted=false;
            int expectedPosition=origin;
            Func<InboxRow,bool> need=r=>r.LineToken!=null&&targets.Contains(r.LineToken)&&!report.pictures.ContainsKey(r.LineToken);
            foreach(int direction in new[]{1,-1}){
                var undo=new Stack<int>();
                try{
                    while(true){
                        if(cancel()||timer.Elapsed.TotalSeconds>75||report.moves>=110||!safe()||
                           GetForegroundWindow()!=startWindow||offset()!=expectedPosition){interrupted=true;break;}
                        var page=LineInbox.Read(need);
                        if(Changed(before,Markers(page))!=0||!safe()||offset()!=expectedPosition){interrupted=true;break;}
                        foreach(var r in page.rows.Where(x=>x.Avatar!=null&&need(x)))
                            report.pictures[r.LineToken]=r;
                        if(report.pictures.Count==targets.Count)break;
                        if(!page.rows.Any(r=>need(r)&&(direction>0?r.below:r.above)>height/10))break;
                        int remaining=direction>0?limit-expectedPosition:expectedPosition;
                        int amount=Step(remaining,height,edge);
                        if(amount==0)break;
                        int delta=-direction*amount;
                        if(cancel()||GetForegroundWindow()!=startWindow||!safe()||!Wheel(h,proc.Id,area,delta)){
                            interrupted=true;break;
                        }
                        undo.Push(-delta);report.moves++;
                        Thread.Sleep(280);
                        int next=offset();
                        if(next==expectedPosition){undo.Pop();break;}
                        if(direction*(next-expectedPosition)<0){interrupted=true;break;}
                        expectedPosition=next;
                    }
                }finally{
                    // A successful excursion must restore the exact offset,
                    // even on cancellation. Never undo a user's own scroll.
                    while(undo.Count>0){
                        if(!safe()||offset()!=expectedPosition){interrupted=true;break;}
                        if(!Wheel(h,proc.Id,area,undo.Peek())){interrupted=true;break;}
                        undo.Pop();
                        Thread.Sleep(245);
                        expectedPosition=offset();
                        if(expectedPosition==origin)break;
                    }
                    report.end=offset();
                    if(undo.Count>0&&report.end!=origin&&report.end==expectedPosition&&Rect(list)==area&&
                       LinePhoto.CanDraw(h)&&!proc.HasExited){
                        // Yield immediately. Retry only after another idle interval and
                        // only while the same window, list and exact offset still match.
                        report.pending=new ReturnPoint{anchor=Frame(h,area,first),origin=origin,undo=undo.ToArray()};
                    }
                }
                if(interrupted||report.end!=origin||report.pictures.Count==targets.Count)break;
            }
            report.sameFocus=startWindow==GetForegroundWindow();
            report.changed=Changed(before,Markers(LineInbox.Read()));
            report.end=offset();
            if(report.end!=origin){report.status="positionChanged";return;}
            if(report.changed!=0){report.status="listChanged";return;}
            if(interrupted||cancel()||!report.sameFocus||!safe()){report.status="interrupted";return;}
            report.status=report.pictures.Count==targets.Count?"complete":"partial";
        }
    }
}
