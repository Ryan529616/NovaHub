using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// A separate, atomic DPAPI envelope per source. Only retained notifications
// with the owner's messages around them and local reply drafts, never UIA handles.
sealed partial class NotificationHistory {
    internal const int Limit=512; // Per platform, including list snapshots.
    const int MaxJson=16777216, MaxBytes=33554432;
    internal long Removed(string source){return data.ContainsKey(source)?data[source].removed:0;}
    internal void Evicted(string source,int count){data[source].removed+=count;}
    internal sealed class Entry {
        public string key,title,preview,windowsKey,threadKey,igRecipient,reply;
        public List<HistoryLine> trail;
        public string fbOwner;
        public string lineSync,lineId,lineBody;
        public string messengerBody;
        public string igId,igBody;
        public long messengerOrder;
        public int lineBatch,lineAttempts,lineOrder;
        public long lineAfter,lineRetry;
        public long at,sourceAt,clockCheckAt;
        public MessengerTiming.Window ageWindow;
        public long nativeAt,windowsAt,firstSeenAt;
        public bool observed,screenClock;
        public int resolution;
        public bool dayOnly,estimated,listOnly,igRoute;
        public int nativeCount;
        public bool unread,imported,paired,group,business;
    }
    internal sealed class Mark {
        public string digest;
        public int count;
        public long at;
    }
    internal sealed class InboxChoice {
        public bool pinned,muted;
        public long remindAt;
    }
    internal sealed class Record {
        public int version=1;
        public int clockVersion;
        public List<Entry> entries=new List<Entry>();
        public Dictionary<string,Mark> pending=new Dictionary<string,Mark>();
        public Dictionary<string,string> choices=new Dictionary<string,string>();
        public Dictionary<string,InboxChoice> inbox=new Dictionary<string,InboxChoice>();
        public Dictionary<string,string> igNames=new Dictionary<string,string>();
        public Dictionary<string,string> igDisplayNames=new Dictionary<string,string>();
        public List<string> igGroups=new List<string>();
        public List<string> windows=new List<string>();
        // By conversation. See SentMessages.cs.
        public Dictionary<string,List<SentLine>> sent=new Dictionary<string,List<SentLine>>();
        public long last,removed;
        public long lineSince;
        public bool pauseSync;
        public long instagramSince;
        internal Record ForPruning(){
            // Save replaces entries/windows and prunes these collections in place.
            var next=(Record)MemberwiseClone();
            next.inbox=new Dictionary<string,InboxChoice>(inbox);
            next.choices=new Dictionary<string,string>(choices);
            next.igNames=new Dictionary<string,string>(igNames);
            next.igDisplayNames=new Dictionary<string,string>(igDisplayNames);
            next.igGroups=new List<string>(igGroups);
            next.sent=new Dictionary<string,List<SentLine>>(sent);
            return next;
        }
    }
    readonly string folder;
    readonly Dictionary<string,Record> data=new Dictionary<string,Record>();
    readonly HashSet<string> unreadable=new HashSet<string>();
    readonly HashSet<string> errors=new HashSet<string>();
    internal bool InstagramPaused {get{return data["instagram"].pauseSync;} set{data["instagram"].pauseSync=value;}}
    internal long InstagramSince {get{return data["instagram"].instagramSince;} set{data["instagram"].instagramSince=value;}}
    internal static string InstagramMessage(string viewer,string thread,string message){
        return Digest("ig-message\n"+viewer+"\n"+thread+"\n"+message);
    }
    internal int Loaded;
    internal bool Error {get{return errors.Count!=0;}}
    internal bool NeedsClocks(string source){return data[source].clockVersion==0&&data[source].entries.Count!=0;}
    internal Dictionary<string,long> Last {get{return data.ToDictionary(p=>p.Key,p=>p.Value.last);}}
    internal string FileFor(string source){
        if(!SocialNotifications.Sources.Contains(source))throw new ArgumentException("source");
        return Path.Combine(folder,"previews-"+source+".bin");
    }
    static byte[] Purpose(string source){return Encoding.UTF8.GetBytes("AgentHub/Preview/1/"+source);}
    static string Digest(string input){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(input)));
    }
    internal NotificationHistory(string directory){folder=directory;}
    internal void Load(string source,List<SocialItem> rows,HashSet<string> seen){
        var file=FileFor(source);
        data[source]=new Record();
        if(!File.Exists(file))return;
        try{
            if(new FileInfo(file).Length>MaxBytes)throw new InvalidDataException();
            var plain=ProtectedData.Unprotect(File.ReadAllBytes(file),Purpose(source),DataProtectionScope.CurrentUser);
            Record saved;
            try{saved=new JavaScriptSerializer{MaxJsonLength=MaxJson}.Deserialize<Record>(Encoding.UTF8.GetString(plain));}
            finally{Array.Clear(plain,0,plain.Length);}
            if(saved==null||saved.version!=1||saved.entries==null||saved.windows==null||saved.pending==null||
               saved.igNames==null||saved.igDisplayNames==null||saved.igGroups==null||saved.choices==null||
               saved.inbox==null||saved.inbox.Count>Limit||saved.inbox.Values.Any(c=>c==null||c.remindAt<0||c.remindAt>253402300799999L)||
               saved.entries.Count>Limit||saved.entries.Any(x=>x==null||!HistoryLine.Valid(x.trail)||!SocialNotifications.ValidReply(x.reply)||String.IsNullOrEmpty(x.key)||
               !(x.key.StartsWith(source+"-")||x.key.StartsWith("inbox-"))||x.title==null||x.preview==null)||
               saved.entries.Select(x=>x.key).Distinct().Count()!=saved.entries.Count)throw new InvalidDataException();
            saved.sent=Checked(saved.sent);
            data[source]=saved;
            seen.UnionWith(saved.windows.Where(k=>k!=null&&k.StartsWith(source+"-")));
            foreach(var x in saved.entries){
                rows.Add(new SocialItem{source=source,key=x.key,title=x.title,preview=x.preview,reply=x.reply,trail=x.trail,fbOwner=x.fbOwner,at=x.at,sourceAt=x.sourceAt,dayOnly=x.dayOnly,clockCheckAt=x.clockCheckAt,
                    lineSync=x.lineSync,lineId=x.lineId,lineBody=x.lineBody,lineBatch=x.lineBatch,lineAttempts=x.lineAttempts,
                    lineOrder=x.lineOrder,lineAfter=x.lineAfter,lineRetry=x.lineRetry,
                    igId=x.igId,igBody=x.igBody,messengerBody=x.messengerBody,messengerOrder=x.messengerOrder,
                    nativeAt=x.nativeAt,windowsAt=x.windowsAt,firstSeenAt=x.firstSeenAt,observed=x.observed,resolution=x.resolution,screenClock=x.screenClock,
                    unread=x.unread,imported=x.imported,paired=x.paired,nativeCount=x.nativeCount,windowsKey=x.windowsKey,threadKey=x.threadKey,
                    group=x.group,business=x.business,estimated=x.estimated,listOnly=x.listOnly,
                    igRoute=source=="instagram"&&x.igRoute&&x.threadKey!=null,igRecipient=x.igRecipient});
                InboxTime.Restore(rows[rows.Count-1]);
                if(source=="messenger"){
                    var item=rows[rows.Count-1];
                    item.ageWindow=MessengerTiming.Restored(item,x.ageWindow);
                }
                if(x.key.StartsWith(source+"-"))seen.Add(x.key);
                if(x.windowsKey!=null)seen.Add(x.windowsKey);
            }
            Loaded+=saved.entries.Count;
        }catch(Exception){
            // Do not overwrite a damaged or inaccessible archive with a partial snapshot.
            unreadable.Add(source);errors.Add(source);
        }
    }
    internal static string Key(InboxRow r){return Digest((r.IsGroup?"g":"d")+"\n"+r.id);}
    internal static string InstagramAccount(string id){
        if(String.IsNullOrEmpty(id)||id.Length<4||id.Length>24||id[0]=='0'||id.Any(c=>c<'0'||c>'9'))return null;
        return Digest("instagram-viewer\n"+id);
    }
    internal static string Viewer(string source,string id){
        var key=InstagramAccount(id);
        return source=="instagram"?key:source=="messenger"&&key!=null?Digest("fb-viewer\n"+id):null;
    }
    internal static string TemporaryName(string hash){
        var code=Convert.FromBase64String(Digest("label\n"+hash));
        return "IG 私訊 "+BitConverter.ToString(code,0,3).Replace("-","");
    }
    internal void LinkInstagram(SocialItem item,string hash){
        var choices=data["instagram"].choices;
        string old;
        if(choices.TryGetValue(item.key,out old)){
            if(old=="ignore"||!choices.ContainsKey(hash))choices[hash]=old;
            choices.Remove(item.key);
        }
        item.igRoute=true;item.threadKey=hash;
    }
    internal string InstagramName(string hash){
        string name;return data["instagram"].igNames.TryGetValue(hash,out name)?name:null;
    }
    internal string InstagramDisplayName(string hash){
        string name;return data["instagram"].igDisplayNames.TryGetValue(hash,out name)?name:null;
    }
    // An observed list title is distinct from an explicit local override.
    internal bool UpdateInstagramDisplayName(string hash,string name){
        if(InstagramDisplayName(hash)==name)return false;
        data["instagram"].igDisplayNames[hash]=name;
        return true;
    }
    internal bool InstagramGroup(string hash){return data["instagram"].igGroups.Contains(hash);}
    internal void MoveInstagramListKey(string from,string to,string viewer){
        var d=data["instagram"];
        if(viewer!=null)MoveChoice(d.inbox,from+"\n"+viewer,to+"\n"+viewer);
        List<SentLine> own;
        if(d.sent.TryGetValue(from,out own)){
            d.sent.Remove(from);
            foreach(var line in own)KeepSent("instagram",to,line);
        }
        string rule;
        if(d.choices.TryGetValue(from,out rule)){
            if(rule=="ignore"||!d.choices.ContainsKey(to))d.choices[to]=rule;
            d.choices.Remove(from);
        }
        Mark mark;
        if(d.pending.TryGetValue(from,out mark)){
            if(!d.pending.ContainsKey(to)||d.pending[to].at<mark.at)d.pending[to]=mark;
            d.pending.Remove(from);
        }
    }
    internal void SetInstagram(string hash,string name,bool group){
        var d=data["instagram"];
        if(String.IsNullOrEmpty(name))d.igNames.Remove(hash);
        else d.igNames[hash]=name;
        d.igGroups.Remove(hash);
        if(group)d.igGroups.Add(hash);
    }
    internal string Choice(string source,string scope){
        string choice;
        return data[source].choices.TryGetValue(scope,out choice)?choice:null;
    }
    internal Dictionary<string,string> Choices(string source){
        return new Dictionary<string,string>(data[source].choices);
    }
    internal void Choose(string source,string scope,string action){
        var choices=data[source].choices;
        if(action=="auto")choices.Remove(scope);
        else choices[scope]=action;
    }
    // This key never crosses the WebView. Unknown receipts are independent,
    // even if two display names are identical. IG also needs an account digest.
    static string InboxScope(SocialItem row,string viewer){
        if(row.threadKey==null)return row.key;
        if(row.source!="instagram")return row.threadKey;
        var owner=row.igRecipient??viewer;
        return owner==null?row.key:row.threadKey+"\n"+owner;
    }
    static void MoveChoice(Dictionary<string,InboxChoice> choices,string from,string to){
        InboxChoice old;
        if(from==to||!choices.TryGetValue(from,out old))return;
        if(!choices.ContainsKey(to))choices[to]=old;
        choices.Remove(from);
    }
    internal void ApplyChoice(SocialItem item,string viewer){
        var choices=data[item.source].inbox;
        var scope=InboxScope(item,viewer);
        // A Windows-only receipt can later acquire an exact conversation ID.
        MoveChoice(choices,item.key,scope);
        InboxChoice setting;
        choices.TryGetValue(scope,out setting);
        item.pinned=setting!=null&&setting.pinned;
        item.muted=setting!=null&&setting.muted;
        item.remindAt=setting==null?0:setting.remindAt;
    }
    internal bool Organize(SocialItem item,string action,long when,List<SocialItem> rows,HashSet<string> seen){
        if(unreadable.Contains(item.source))return false;
        var source=item.source;
        var owner=source=="instagram"?PreviewPhotos.InstagramOwner(rows):null;
        ApplyChoice(item,owner);
        var scope=InboxScope(item,owner);
        var choices=data[source].inbox;
        InboxChoice old;
        choices.TryGetValue(scope,out old);
        var value=new InboxChoice{pinned=item.pinned,muted=item.muted,remindAt=item.remindAt};
        if(action=="pin")value.pinned=!value.pinned;
        if(action=="mute")value.muted=!value.muted;
        if(action=="remind")value.remindAt=when;
        if(value.pinned||value.muted||value.remindAt!=0)choices[scope]=value;
        else choices.Remove(scope);
        Save(source,rows,seen);
        if(errors.Contains(source)){
            if(old==null)choices.Remove(scope);else choices[scope]=old;
        }
        // Keep the current UI in sync when even the last preference is cleared.
        foreach(var row in rows.Where(i=>i.source==source))ApplyChoice(row,owner);
        return !errors.Contains(source);
    }
    internal long LineSince {get{return data["line"].lineSince;}set{data["line"].lineSince=value;}}
    internal bool LinePaused {get{return data["line"].pauseSync;}set{data["line"].pauseSync=value;}}
    internal Mark LastLine(InboxRow r){
        Mark m;
        return data["line"].pending.TryGetValue(Key(r),out m)?m:null;
    }
    // shown answers whether a saved message of this chat already has this text. Asked only for a lower badge.
    internal bool Observe(string source,InboxRow r,long now,out bool dirty,Func<InboxRow,bool> shown=null){
        var marks=data[source].pending;
        string id=Key(r);
        dirty=false;
        if(!r.unread){dirty=marks.Remove(id);return false;}
        var digest=Digest(r.preview);
        Mark last;
        if(marks.TryGetValue(id,out last)&&(last.digest==digest&&last.count>=r.count||
           last.count>r.count&&r.count>0&&shown!=null&&shown(r))){
            if(last.count!=r.count){last.count=r.count;last.digest=digest;dirty=true;}
            return false;
        }
        marks[id]=new Mark{digest=digest,count=r.count,at=now};
        dirty=true;
        if(marks.Count>4096)marks.Remove(marks.OrderBy(x=>x.Value.at).First().Key);
        return true;
    }
    internal void Received(string source,long at){data[source].last=Math.Max(data[source].last,at);}
    // A record that has to survive a power cut waits for the disk, first with its bytes, then with its name.
    internal static int Flushed;
    // A brief reader can deny replacement on Windows. Retry only while both
    // names still exist. Never delete the prior snapshot to force a save.
    internal static void CommitSnapshot(string temp,string file){
        if(!File.Exists(file)){File.Move(temp,file);return;}
        for(int i=0;;i++){
            try{File.Replace(temp,file,null);return;}
            catch(IOException ex){
                int code=ex.HResult&0xffff;
                if(i>=4||(code!=32&&code!=1175)||!File.Exists(temp)||!File.Exists(file))throw;
                System.Threading.Thread.Sleep(6<<i);
            }
        }
    }
    static void ToDisk(FileStream file){file.Flush(true);Flushed++;}
    internal void Save(string source,List<SocialItem> rows,HashSet<string> seen,bool durable=false){
        if(unreadable.Contains(source))return;
        var file=FileFor(source);
        var temp=file+".new";
        try{
            var state=data[source];
            if(state.inbox.Count>0){
                var viewer=source=="instagram"?PreviewPhotos.InstagramOwner(rows):null;
                var retained=new HashSet<string>();
                foreach(var row in rows.Where(i=>i.source==source)){
                    ApplyChoice(row,viewer);
                    retained.Add(InboxScope(row,viewer));
                }
                foreach(string id in state.inbox.Keys.Where(k=>!retained.Contains(k)).ToList())state.inbox.Remove(id);
            }
            state.clockVersion=1;
            state.entries=rows.Where(x=>x.source==source).Select(x=>new Entry{key=x.key,title=x.title,preview=x.preview,reply=x.reply,trail=x.trail,fbOwner=x.fbOwner,clockCheckAt=x.clockCheckAt,
                lineSync=x.lineSync,lineId=x.lineId,lineBody=x.lineBody,lineBatch=x.lineBatch,lineAttempts=x.lineAttempts,
                lineOrder=x.lineOrder,lineAfter=x.lineAfter,lineRetry=x.lineRetry,
                igId=x.igId,igBody=x.igBody,messengerBody=x.messengerBody,messengerOrder=x.messengerOrder,
                ageWindow=source=="messenger"?x.ageWindow:null,
                nativeAt=x.nativeAt,windowsAt=x.windowsAt,firstSeenAt=x.firstSeenAt,observed=x.observed,resolution=x.resolution,screenClock=x.screenClock,
                unread=x.unread,at=x.at,sourceAt=x.sourceAt,dayOnly=x.dayOnly,nativeCount=x.nativeCount,imported=x.imported,paired=x.paired,windowsKey=x.windowsKey,threadKey=x.threadKey,
                business=x.business,group=x.group,estimated=x.estimated,listOnly=x.listOnly,igRoute=x.igRoute,igRecipient=x.igRecipient}).ToList();
            var liveScopes=new HashSet<string>(state.entries.Select(x=>x.threadKey??x.key));
            foreach(string k in state.choices.Keys.Where(k=>!liveScopes.Contains(k)).ToList())state.choices.Remove(k);
            foreach(string k in state.igNames.Keys.Where(k=>!liveScopes.Contains(k)).ToList())state.igNames.Remove(k);
            foreach(string k in state.igDisplayNames.Keys.Where(k=>!liveScopes.Contains(k)).ToList())state.igDisplayNames.Remove(k);
            state.igGroups.RemoveAll(k=>!liveScopes.Contains(k));
            state.sent=Accompanying(state.sent,rows.Where(x=>x.source==source));
            state.windows=seen.Where(k=>k.StartsWith(source+"-")).ToList();
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=MaxJson}.Serialize(state));
            try{
                var encrypted=ProtectedData.Protect(bytes,Purpose(source),DataProtectionScope.CurrentUser);
                // A writer must never replace a usable archive with one the reader rejects.
                if(encrypted.Length>MaxBytes||state.entries.Count>Limit)throw new InvalidDataException();
                Directory.CreateDirectory(folder);
                using(var disk=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){
                    disk.Write(encrypted,0,encrypted.Length);
                    if(durable)ToDisk(disk);
                }
                CommitSnapshot(temp,file);
                if(durable)using(var disk=new FileStream(file,FileMode.Open,FileAccess.Write,FileShare.Read))ToDisk(disk);
                errors.Remove(source);
            }finally{Array.Clear(bytes,0,bytes.Length);}
        }catch(Exception){errors.Add(source);}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch(Exception){errors.Add(source);}}
    }
    internal bool WriteReply(SocialItem item,string text,List<SocialItem> rows,HashSet<string> seen){
        if(unreadable.Contains(item.source))return false;
        string old=item.reply;
        item.reply=text;
        Save(item.source,rows,seen);
        if(!errors.Contains(item.source))return true;
        item.reply=old;
        return false;
    }
    internal bool Prune(string source,List<SocialItem> kept,HashSet<string> seen){
        if(Error||unreadable.Contains(source))return false;
        var previous=data[source];
        data[source]=previous.ForPruning();
        Save(source,kept,seen);
        if(!Error)return true;
        data[source]=previous;
        return false;
    }
    internal void Clear(string source){
        var file=FileFor(source);
        data[source]=new Record();
        try{
            if(File.Exists(file))File.Delete(file);
            if(File.Exists(file+".new"))File.Delete(file+".new");
            unreadable.Remove(source);errors.Remove(source);
        }catch(Exception){errors.Add(source);}
    }
}
