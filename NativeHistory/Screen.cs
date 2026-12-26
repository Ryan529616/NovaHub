using System;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Text.RegularExpressions;
using E=System.Windows.Automation.AutomationElement;
// Check the registered application ID before asking UI Automation for any
// browser document. No normal Chrome window, tab list or launch command.
static class InstalledApp {
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid fmt; public uint id; }
    [StructLayout(LayoutKind.Explicit,Size=24)] struct Value {
        [FieldOffset(0)]public ushort type;
        [FieldOffset(8)]public IntPtr pointer;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Store {
        [PreserveSig]int GetCount(out uint n);
        [PreserveSig]int GetAt(uint n,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out Value value);
    }
    [DllImport("shell32.dll")]static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out Store store);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value value);
    internal static bool Match(IntPtr hwnd,int pid,string agent){
        if(agent!="Duet"&&agent!="Muse")return false;
        try{
            using(var p=Process.GetProcessById(pid)){
                if(!string.Equals(p.ProcessName,"chrome",StringComparison.OrdinalIgnoreCase))return false;
                var expected=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    @"Google\Chrome\Application\chrome.exe");
                if(!string.Equals(p.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))return false;
            }
            Store store;var iid=typeof(Store).GUID;
            if(SHGetPropertyStoreForWindow(hwnd,ref iid,out store)!=0||store==null)return false;
            try{
                var key=new PropertyKey{fmt=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),id=5};
                Value v;
                if(store.GetValue(ref key,out v)!=0)return false;
                try{
                    if(v.type!=31||v.pointer==IntPtr.Zero)return false;
                    string id=Marshal.PtrToStringUni(v.pointer);
                    return agent=="Duet"?id=="Chrome._crx_fcdhnjejchcedehcdlbaefeldf":id=="Chrome._crx_hichoggbhebcgfpkjmohpcflhh";
                }finally{PropVariantClear(ref v);}
            }finally{Marshal.ReleaseComObject(store);}
        }catch(Exception){return false;}
    }
}
static class ScreenReader {
    delegate bool Callback(IntPtr h,IntPtr unused);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback,IntPtr unused);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr h,ref int n,StringBuilder s);
    static E[] All(E e,ControlType t){
        return e.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,t)).Cast<E>().ToArray();
    }
    static string Body(E doc,E article,bool dot){
        var group=article.FindAll(TreeScope.Children,new PropertyCondition(E.ControlTypeProperty,ControlType.Group));
        if(group.Count!=1)return null;
        var pattern=(TextPattern)doc.GetCurrentPattern(TextPattern.Pattern);
        var range=pattern.RangeFromChild(group[0]);
        if(dot){
            var actions=All(group[0],ControlType.Group).Where(x=>x.Current.Name=="訊息動作"||x.Current.Name=="Message actions").ToArray();
            if(actions.Length>1)return null;
            if(actions.Length==1){
                var cut=pattern.RangeFromChild(actions[0]);
                if(range.CompareEndpoints(TextPatternRangeEndpoint.End,cut,TextPatternRangeEndpoint.End)!=0)return null;
                range.MoveEndpointByRange(TextPatternRangeEndpoint.End,cut,TextPatternRangeEndpoint.Start);
            }
        }
        var text=range.GetText(65537).Replace("\r\n","\n").TrimEnd('\n');
        if(text.Length>65536||text.Contains("\0")||String.IsNullOrWhiteSpace(text))return null;
        return text;
    }
    static bool IsMain(E doc,string agent){
        if(agent=="Dot")return doc.Current.Name=="dot";
        var url=doc.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
        if(doc.Current.AutomationId!="RootWebArea")return false;
        if(agent=="Muse"){
            return url=="https://muse.ai/"&&Regex.IsMatch(doc.Current.Name??"",@"^(?:\([0-9]+\) )?(?:Meta )?Muse$")&&
                All(doc,ControlType.Edit).Count(e=>Regex.IsMatch(e.Current.Name??"",
                @"^(?:(?:Send (?:a )?message(?: to Muse)?|Message Muse)|傳送訊息(?:給 Muse)?|傳訊息給 Muse)$",RegexOptions.IgnoreCase))==1;
        }
        return Regex.IsMatch(doc.Current.Name??"",@"^(?:\([0-9]+\) )?Claude Duet(?: [-–—] Claude)?$")&&
            Regex.IsMatch(url??"","^https://claude[.]ai/(duet|messages)/?$")&&
            All(doc,ControlType.Edit).Count(e=>Regex.IsMatch(e.Current.Name??"",
            @"^(?:傳送訊息給 Claude Duet|傳訊息給 Claude Duet|Message Claude Duet|Send (?:a )?message to Claude Duet)$",RegexOptions.IgnoreCase))==1;
    }
    // Only inspect a main conversation that the owner already has loaded.
    // No window activation, scrolling, control invocation, navigation or input.
    internal static object Scan(string agent){
        bool muse=agent=="Muse";
        string name=muse?"Muse.Root":agent=="Dot"?"ChatGPT":"Claude";
        string family=muse?"Facebook.Muse_8xx8rvfyw5nnt":agent=="Dot"?"OpenAI.Codex_2p2nqsd0c76g0":"Claude_pzs8sxrjxfjjc";
        var pids=Process.GetProcessesByName(name).Where(p=>{
            int n=256;var f=new StringBuilder(n);
            try{return GetPackageFamilyName(p.Handle,ref n,f)==0&&f.ToString()==family;}
            catch{return false;}
        }).Select(p=>p.Id).ToArray();
        var windows=new System.Collections.Generic.List<IntPtr>();
        EnumWindows((h,u)=>{
            int pid;GetWindowThreadProcessId(h,out pid);
            var cls=new StringBuilder(256);GetClassName(h,cls,256);
            if(!pids.Contains(pid)){
                if(cls.ToString()=="Chrome_WidgetWin_1"&&IsWindowVisible(h)&&InstalledApp.Match(h,pid,agent))
                    windows.Add(h);
                return true;
            }
            if(muse?cls.ToString()=="WinUIDesktopWin32WindowClass"&&IsWindowVisible(h):
               cls.ToString()=="Chrome_WidgetWin_1"||Process.GetProcessById(pid).MainWindowHandle==h)windows.Add(h);
            return true;
        },IntPtr.Zero);
        if(windows.Count==0)return new{state="closed"};
        bool dot=agent=="Dot";
        var allDocs=windows.SelectMany(h=>All(E.FromHandle(h),ControlType.Document)).ToArray();
        var docs=allDocs.Where(d=>IsMain(d,agent)).ToArray();
        if(docs.Length!=1){
            if(windows.Any(w=>IsIconic(w)))return new{state="minimized"};
            return new{state=allDocs.Length==0?"no_view":"other_view"};
        }
        var doc=docs[0];
        if(!dot&&(All(doc,ControlType.ProgressBar).Length!=0||All(doc,ControlType.Button).Any(b=>
            Regex.IsMatch(b.Current.Name??"",@"^(?:Stop(?: generating| response)?|停止(?:產生|回應|生成)?|Retry sending|重新傳送)$",RegexOptions.IgnoreCase))))
            return new{state="changing"};
        E scope=doc;
        if(dot){
            var chats=All(doc,ControlType.Group).Where(e=>e.Current.Name=="對話"&&
                (e.Current.ClassName??"").Contains("messages-scroll")).ToArray();
            if(chats.Length!=1)return new{state="no_view"};
            scope=chats[0];
        }
        var articles=All(scope,ControlType.Group).Where(e=>e.Current.LocalizedControlType=="文章"||
            e.Current.LocalizedControlType=="article").ToArray();
        if(articles.Length<2||articles.Length>400)return new{state="unsupported"};
        var rows=new System.Collections.Generic.List<object>();
        foreach(var a in articles){
            string label=a.Current.Name;
            var classes=(a.Current.ClassName??"").Split(' ');
            string role=dot?(classes.Contains("self")&&label=="你"?"me":!classes.Contains("self")&&label=="dot"?"agent":null):
                (label=="您"||label=="你"||label=="You")?"me":
                (muse?(label=="Muse"||label=="Meta Muse"):(label=="Claude"||label=="Claude Duet"))?"agent":null;
            if(role==null||classes.Contains("pending"))continue;
            string body=Body(doc,a,dot);
            if(dot&&role=="me"&&body!=null&&body.StartsWith("你\n",StringComparison.Ordinal))body=body.Substring(2);
            if(body==null)continue;
            if(body.Contains("\uFFFC")){
                // Embedded controls are not part of the author's words. Never
                // use this lossy representation as text, even for a new bubble.
                if(agent=="Duet"&&role=="agent")rows.Add(new{role,body,anchorOnly=true});
                continue;
            }
            rows.Add(new{role,body});
        }
        if(!IsMain(doc,agent)||rows.Count<2)return new{state="unsupported"};
        return new{state="screen",view=string.Join(".",doc.GetRuntimeId()),data=new{rows,partial=true}};
    }
}
