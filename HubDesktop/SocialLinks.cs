using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using UIA;

// Where a notification leads on its own platform. Conversation ids stay in this
// process: the page only names a notification, and the history keeps its hash.
static class SocialLinks {
    static readonly Dictionary<string,string> paths=new Dictionary<string,string>();
    static readonly Dictionary<string,Regex> routes=new Dictionary<string,Regex>{
        {"instagram",new Regex(@"\A/direct/t/[1-9][0-9]{0,39}\z",RegexOptions.CultureInvariant)},
        {"messenger",new Regex(@"\A/messages/(?:e2ee/)?t/[0-9]{1,40}\z",RegexOptions.CultureInvariant)},
        {"threads",new Regex(@"\A/messages/(?:t/)?[0-9]{1,40}\z",RegexOptions.CultureInvariant)}
    };
    static bool Valid(string source,string path){
        Regex route;
        return path!=null&&routes.TryGetValue(source,out route)&&route.IsMatch(path);
    }
    internal static void Remember(string source,string thread,string path){
        path=(path??"").TrimEnd('/');
        if(thread==null||!Valid(source,path))return;
        lock(paths)paths[source+"\n"+thread]=path;
    }
    internal static void Learn(string source,InboxPage page){
        foreach(var row in new[]{page.rows,page.identities,page.messengerEvents}.Where(x=>x!=null).SelectMany(x=>x)){
            if(String.IsNullOrEmpty(row.id))continue;
            // Instagram opens on thread_key. thread_fbid is only the older name of the same row.
            string path=source=="instagram"&&Valid(source,row.alt)?row.alt:row.id;
            Remember(source,NotificationHistory.Key(row),path);
        }
    }
    internal static void Forget(string source){
        lock(paths)foreach(var key in paths.Keys.Where(k=>k.StartsWith(source+"\n",StringComparison.Ordinal)).ToArray())paths.Remove(key);
    }
    internal static int Count(string source){
        lock(paths)return paths.Keys.Count(k=>k.StartsWith(source+"\n",StringComparison.Ordinal));
    }
    internal static bool Known(string source,string thread){
        if(thread==null)return false;
        lock(paths)return paths.ContainsKey(source+"\n"+thread);
    }
    // Fixed hosts and digits only. Nothing from a message can reach the address.
    internal static string Address(string source,string thread){
        string path=null;
        if(thread!=null)lock(paths)paths.TryGetValue(source+"\n"+thread,out path);
        if(source=="instagram")return "https://www.instagram.com"+(path??"/direct/inbox")+"/";
        if(source=="messenger")return "https://www.facebook.com"+(path??"/messages")+"/";
        if(source=="threads")return "https://www.threads.com"+(path??"/messages")+"/";
        return null;
    }
}

sealed partial class SocialNotifications {
    internal sealed class Target {
        internal string key,source,thread,address;
        internal bool exact;
    }
    internal Target Destination(string key){
        var item=rows.Find(x=>x.key==key);
        if(item==null||item.ignored!=null||!Enabled(item.source))return null;
        return new Target{key=key,source=item.source,thread=item.threadKey,address=SocialLinks.Address(item.source,item.threadKey),
            exact=SocialLinks.Known(item.source,item.threadKey)};
    }
    internal string NewestUnread(string source){
        var item=rows.Where(x=>x.source==source&&x.unread&&!x.muted&&x.ignored==null&&!x.listOnly).OrderByDescending(x=>x.at).FirstOrDefault();
        return item==null?null:item.key;
    }
    string lastOpen;
    // The owner now has the conversation itself on screen, so the whole thread is read.
    // When only the inbox could be shown, the other lines of that thread stay unread.
    internal void Opened(Target to,string result){
        lastOpen=to.source+":"+result;
        if(result=="failed")return;
        var item=rows.Find(x=>x.key==to.key);
        if(item==null)return;
        if(result=="opened"&&item.threadKey!=null){
            foreach(var x in rows.Where(x=>x.source==item.source&&x.threadKey==item.threadKey&&x.ignored==null))x.unread=false;
        }else item.unread=false;
        history.Save(item.source,rows,seen);
    }
}

// The one place that acts on LINE, and only after a click in the Hub: bring its
// window forward and press the row whose identity matches. Never types or searches.
static class LineWindow {
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int mode);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    static string Folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LINE","bin");}}
    static IntPtr Find(){
        string path=Path.Combine(Folder,"current","LINE.exe");
        foreach(var proc in Process.GetProcessesByName("LINE"))using(proc){
            try{
                if(proc.MainWindowHandle!=IntPtr.Zero&&String.Equals(proc.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                    return proc.MainWindowHandle;
            }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
        return IntPtr.Zero;
    }
    internal static string Open(string thread){
        var window=Find();
        bool started=window==IntPtr.Zero;
        if(started){
            string launcher=Path.Combine(Folder,"LineLauncher.exe");
            if(!File.Exists(launcher))return "failed";
            AllowSetForegroundWindow(-1);
            try{using(Process.Start(new ProcessStartInfo(launcher){UseShellExecute=false,WorkingDirectory=Folder})){}}
            catch(System.ComponentModel.Win32Exception){return "failed";}
            for(int i=0;i<40&&window==IntPtr.Zero;i++){Thread.Sleep(250);window=Find();}
            if(window==IntPtr.Zero)return "failed";
        }
        if(IsIconic(window))ShowWindow(window,9);
        SetForegroundWindow(window);
        if(thread==null)return "inbox";
        for(int i=0;i<(started?16:3);i++){
            if(i>0)Thread.Sleep(300);
            try{if(Press(window,thread))return "opened";}
            catch(COMException){}catch(InvalidOperationException){}
        }
        return "inbox";
    }
    // Two chats can carry the same name. Then neither is the right one to press.
    internal static int Pick(IList<string> labels,string thread){
        int found=-1;
        for(int i=0;i<labels.Count;i++){
            var row=LineInbox.Parse(labels[i]);
            if(row==null||NotificationHistory.Key(row)!=thread)continue;
            if(found>=0)return -1;
            found=i;
        }
        return found;
    }
    static bool Press(IntPtr window,string thread){
        var api=(IUIAutomation2)new CUIAutomation8();
        api.AutoSetFocus=0;api.ConnectionTimeout=1200;api.TransactionTimeout=1500;
        var root=api.ElementFromHandle(window);
        if(root.CurrentClassName!="AllInOneWindow")return false;
        var panels=root.FindAll(TreeScope.TreeScope_Descendants,api.CreatePropertyCondition(30012,"MainChatPanel"));
        if(panels.Length!=1)return false;
        var lists=panels.GetElement(0).FindAll(TreeScope.TreeScope_Children,api.CreatePropertyCondition(30012,"LcListView"));
        if(lists.Length!=1)return false;
        var cache=api.CreateCacheRequest();
        cache.AddProperty(30005);
        var items=lists.GetElement(0).FindAllBuildCache(TreeScope.TreeScope_Children,api.CreatePropertyCondition(30003,50000),cache);
        var labels=new List<string>();
        for(int i=0;i<items.Length;i++)labels.Add(items.GetElement(i).CachedName);
        int at=Pick(labels,thread);
        if(at<0)return false;
        var item=items.GetElement(at);
        var press=item.GetCurrentPattern(10000) as IUIAutomationInvokePattern;
        // The list may have moved since it was read. Press only the row that was matched.
        if(press==null||item.CurrentName!=labels[at])return false;
        press.Invoke();
        return true;
    }
}
