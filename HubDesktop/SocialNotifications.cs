using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Xml;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

// WinRT returns the browser's title and body but omits its attribution.
// Resolve only the source and scoped image of an active WinRT toast.
// Never enumerate history, return XML, or infer origin from message text.
sealed class BrowserOrigin : IDisposable {
    const string Library="winsqlite3.dll";
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] file,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int n,out IntPtr statement,IntPtr tail);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_int64(IntPtr s,int i,long n);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr s);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_int(IntPtr s,int col);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr s,int col);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes16(IntPtr s,int col);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr s,int col);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_reset(IntPtr s);
    [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr s);
    IntPtr db,statement;
    static byte[] Bytes(string s){return Encoding.UTF8.GetBytes(s+"\0");}
    static string Query(){
        var when=new StringBuilder();
        foreach(var entry in new[]{Tuple.Create("instagram.com",1),Tuple.Create("messenger.com",2),
                                  Tuple.Create("threads.com",3),Tuple.Create("threads.net",3)}){
            foreach(string prefix in new[]{"","www."}){
                string host=prefix+entry.Item1;
                when.Append(" WHEN instr(substr(x,1,instr(x,'<visual')), '|https://"+host+"/|')>0"+
                    " AND instr(x,'placement=\"attribution\">"+host+"</text>')>0 THEN "+entry.Item2);
            }
        }
        return "SELECT CASE"+when+" ELSE 0 END,x FROM ("+
            "SELECT cast(n.Payload AS TEXT) x FROM Notification n JOIN NotificationHandler h ON h.RecordId=n.HandlerId "+
            "WHERE n.Id=?1 AND n.ArrivalTime=?2 AND n.Type='toast' AND n.PayloadType='Xml' "+
            "AND h.PrimaryId=CASE ?3 WHEN 1 THEN 'Chrome' WHEN 2 THEN 'MSEdge' END)";
    }
    internal BrowserOrigin(string file){
        // SQLITE_OPEN_READONLY. Busy, mismatched schema or unresolved identity: skip it.
        try{
            if(sqlite3_open_v2(Bytes(file),out db,1,IntPtr.Zero)==0&&
               sqlite3_prepare_v2(db,Bytes(Query()),-1,out statement,IntPtr.Zero)==0)return;
        }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        Dispose();
    }
    internal bool Ready {get{return statement!=IntPtr.Zero;}}
    internal long Version(){
        if(!Ready)return -1;
        IntPtr version;
        // A change hint only. Every item still requires an active WinRT notification.
        const string sql="SELECT max(n.ArrivalTime) FROM Notification n JOIN NotificationHandler h ON n.HandlerId=h.RecordId "+
            "WHERE n.Type='toast' AND h.PrimaryId IN ('Chrome','MSEdge','Facebook.InstagramBeta_8xx8rvfyw5nnt!App',"+
            "'FACEBOOK.317180B0BB486_8xx8rvfyw5nnt!App','Instagram.ThreadsanInstagramapp_j6x8nmkwhnr18!App',"+
            "'NAVER.WIN32_LINEwin8_8ptj331gd3tyt!LINE')";
        if(sqlite3_prepare_v2(db,Bytes(sql),-1,out version,IntPtr.Zero)!=0)return -1;
        try{return sqlite3_step(version)==100?sqlite3_column_int64(version,0):-1;}
        finally{sqlite3_finalize(version);}
    }
    internal string Match(string app,uint id,long stamp){
        string ignored;
        return Match(app,id,stamp,null,out ignored);
    }
    internal string Match(string app,uint id,long stamp,string[] disabled,out string avatar){
        string ignored;
        return Match(app,id,stamp,disabled,out avatar,out ignored);
    }
    internal string Match(string app,uint id,long stamp,string[] disabled,out string avatar,out string igToken){
        igToken=null;
        avatar=null;
        int browser=app=="Chrome"?1:app=="MSEdge"?2:0;
        if(!Ready||browser==0)return null;
        try{
            if(sqlite3_bind_int64(statement,1,id)!=0||sqlite3_bind_int64(statement,2,stamp)!=0||
               sqlite3_bind_int64(statement,3,browser)!=0||sqlite3_step(statement)!=100)return null;
            int which=sqlite3_column_int(statement,0);
            string source=which==1?"instagram":which==2?"messenger":which==3?"threads":null;
            if(source==null)return null;
            string xml=null;
            if(disabled!=null&&!disabled.Contains(source)){
                int size=sqlite3_column_bytes16(statement,1);
                if(size>0&&size<=131072)xml=Marshal.PtrToStringUni(sqlite3_column_text16(statement,1),size/2);
            }
            if(sqlite3_step(statement)!=101)return null;
            if(xml!=null){
                avatar=ToastImage.Read(app,xml);
                igToken=InstagramTargets.Token(app,source,xml);
            }
            return source;
        }finally{sqlite3_reset(statement);}
    }
    public void Dispose(){
        if(statement!=IntPtr.Zero){sqlite3_finalize(statement);statement=IntPtr.Zero;}
        if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}
    }
}

static class ToastImage {
    // Chrome retains its PNG for only a few seconds. Copy just the icon of
    // this verified toast, never the large content/attachment image.
    internal static string Read(string app,string xml){
        if(app!="Chrome"&&app!="MSEdge")return null;
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            app=="Chrome"?@"Google\Chrome":@"Microsoft\Edge","User Data","Notification Resources");
        return ReadFrom(root,xml);
    }
    static int Dimension(byte[] b,int i){
        if(b[i]!=0||b[i+1]!=0)return 0;
        return b[i+2]*256+b[i+3];
    }
    internal static string ReadFrom(string folder,string xml){
        if(String.IsNullOrEmpty(xml)||xml.Length>65536)return null;
        try{
            var doc=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{
                XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=65536
            }))doc.Load(reader);
            var icons=doc.SelectNodes("/toast/visual/binding/image[@placement='appLogoOverride']/@src");
            if(icons.Count!=1)return null;
            var path=icons[0].Value;
            if(!path.StartsWith(folder+"\\",StringComparison.OrdinalIgnoreCase)||
               !Regex.IsMatch(path.Substring(folder.Length+1),@"\A[A-Za-z0-9_.-]{1,160}\.tmp\z",RegexOptions.IgnoreCase)||
               !File.Exists(path)||(File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0||
               (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(stream.Length<33||stream.Length>1048576)return null;
                var h=new byte[24];
                if(stream.Read(h,0,h.Length)!=h.Length||
                    !h.Take(16).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82}))return null;
                int width=Dimension(h,16);
                if(width<24||width>1024||width!=Dimension(h,20))return null;
                stream.Position=0;
                using(var image=Image.FromStream(stream,false,true))
                using(var thumb=new Bitmap(72,72))
                using(var output=new MemoryStream()){
                    using(var canvas=Graphics.FromImage(thumb)){
                        canvas.Clear(Color.White);
                        canvas.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        canvas.DrawImage(image,0,0,72,72);
                    }
                    thumb.Save(output,ImageFormat.Jpeg);
                    return "data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
                }
            }
        }catch(IOException){}catch(XmlException){}catch(UnauthorizedAccessException){}
         catch(ArgumentException){}catch(ExternalException){}catch(OutOfMemoryException){}
        return null;
    }
}

// LINE can show the last line of a conversation without identifying its author.
// This is only a transient caption on an existing receipt, never another message.
sealed class LineCaption {
    public string text;
    public long at;
    public bool dayOnly;
    // Confirmed as the owner's own message by the chat itself.
    public bool mine;
}
sealed class SocialItem {
    public string key,source,title,preview,avatar;
    public bool individual {get{return lineId!=null||igId!=null;}}
    internal SocialItem WithPhoto(string reference){
        var copy=(SocialItem)MemberwiseClone();
        copy.avatar=reference;
        return copy;
    }
    public string conversation;
    // Only a transient selector and presence flag reach the owner inbox.
    public string replySlot;
    public bool hasReply;
    internal int replyVersion;
    internal string reply,fbOwner;
    internal List<HistoryLine> trail;
    public List<HistoryLine> exchanges {get{return replySlot==null?null:trail;}}
    // The owner's messages from the original app, on one row per chat. Filled for each packet.
    public List<SentLine> sent;
    public bool fbConfirmed,sendHeld;
    internal bool igRoute;
    internal string igRecipient;
    internal string igPhotoOwner;
    public bool igPending,igGroup,igConfirmed;
    public string igName,igLabel;
    public int igSummaryCount;
    internal string igId;
    public string igBody;
    public string avatarKind;
    public int nativeCount;
    public bool imported;
    internal string windowsKey,threadKey;
    internal bool group,business;
    public bool explicitKeep,forThread,direct;
    public string ignored;
    internal string notificationPhoto;
    internal string lineToken;
    public string lineSync,lineBody;
    public LineCaption lineCaption;
    public int lineOrder;
    public string messengerBody;
    public long messengerOrder;
    internal string lineId;
    internal int lineBatch,lineAttempts;
    internal long lineAfter,lineRetry;
    public long at,sourceAt;
    internal long clockCheckAt;
    internal MessengerTiming.Window ageWindow;
    public long nativeAt,windowsAt,firstSeenAt;
    public bool observed;
    public bool screenClock;
    public int resolution;
    public bool dayOnly,estimated,listOnly;
    public bool unread;
    public bool pinned,muted;
    public long remindAt;
    internal bool paired;
}

sealed partial class SocialNotifications {
    internal static readonly string[] Sources={"instagram","messenger","line","threads"};
    internal static string Native(string app){
        switch(app){
            case "Facebook.InstagramBeta_8xx8rvfyw5nnt!App":return "instagram";
            case "FACEBOOK.317180B0BB486_8xx8rvfyw5nnt!App":return "messenger";
            case "Instagram.ThreadsanInstagramapp_j6x8nmkwhnr18!App":return "threads";
            case "NAVER.WIN32_LINEwin8_8ptj331gd3tyt!LINE":return "line";
            default:return null;
        }
    }
    internal static string Plain(string value,int limit){
        string s=Regex.Replace(value??"", @"[\s\u0000-\u001f\u202a-\u202e\u2066-\u2069]+"," ").Trim();
        if(s.Length<=limit)return s;
        int end=Char.IsHighSurrogate(s[limit-1])?limit-1:limit;
        // .NET Framework predates extended emoji grapheme breaking. Back up
        // rather than leave half a modifier, a flag or a joined family.
        while(end>0){
            int prev=end-1;
            if(prev>0&&Char.IsSurrogatePair(s,prev-1))prev--;
            int next=Char.IsSurrogatePair(s,end)?Char.ConvertToUtf32(s,end):s[end];
            int last=Char.IsSurrogatePair(s,prev)?Char.ConvertToUtf32(s,prev):s[prev];
            var kind=System.Globalization.CharUnicodeInfo.GetUnicodeCategory(s,end);
            if(next==0x200d||last==0x200d||next>=0x1f3fb&&next<=0x1f3ff||
               next>=0xe0020&&next<=0xe007f||
               kind==System.Globalization.UnicodeCategory.NonSpacingMark||
               kind==System.Globalization.UnicodeCategory.EnclosingMark||
               kind==System.Globalization.UnicodeCategory.SpacingCombiningMark){end=prev;continue;}
            if(next>=0x1f1e6&&next<=0x1f1ff&&last>=0x1f1e6&&last<=0x1f1ff){
                int start=end;
                while(start>=2&&s[start-2]=='\ud83c'&&s[start-1]>='\udde6'&&s[start-1]<='\uddff')start-=2;
                if((end-start)%4!=0)end=prev;
            }
            break;
        }
        return s.Substring(0,end)+"…";
    }
    internal static SocialItem Item(string source,uint id,DateTimeOffset time,IList<string> text){
        if(!Sources.Contains(source)||text.Count==0)return null;
        var title=Plain(text[0],80);
        var preview=text.Count>1?Plain(text[1],150):"";
        if(title==""&&preview=="")return null;
        long receipt=time.ToUnixTimeMilliseconds();
        return new SocialItem{key=source+"-"+id+"-"+time.ToFileTime(),source=source,
            at=receipt,windowsAt=receipt,sourceAt=receipt,firstSeenAt=Millis(),title=title,preview=preview};
    }
    internal sealed class Snapshot {
        internal string state="ready";
        internal long version=-1;
        internal bool linked;
        internal readonly List<SocialItem> items=new List<SocialItem>();
    }
    static readonly string Database=Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),@"Microsoft\Windows\Notifications\wpndatabase.db");
    internal static async Task<Snapshot> Scan(string[] disabled,long previous=-1,HashSet<string> linked=null){
        var result=new Snapshot();
        if(disabled.Length==Sources.Length){result.state="paused";return result;}
        var listener=UserNotificationListener.Current;
        if(listener.GetAccessStatus()!=UserNotificationListenerAccessStatus.Allowed){
            result.state="denied";return result;
        }
        using(var hint=new BrowserOrigin(Database)){
            result.version=hint.Version();
            if(previous>=0&&previous==result.version)return null;
        }
        var active=await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask().ConfigureAwait(false);
        if(listener.GetAccessStatus()!=UserNotificationListenerAccessStatus.Allowed){
            result.state="denied";return result;
        }
        BrowserOrigin browser=null;
        var igTokens=new Dictionary<string,SocialItem>();
        try{
            foreach(var n in active.OrderByDescending(t=>t.CreationTime)){
                try{
                    string app=n.AppInfo.AppUserModelId;
                    string source=Native(app),icon=null,token=null;
                    if(app=="Chrome"||app=="MSEdge"){
                        if(browser==null)browser=new BrowserOrigin(Database);
                        if(!browser.Ready){result.state="limited";continue;}
                        source=browser.Match(app,n.Id,n.CreationTime.ToFileTime(),disabled,out icon,out token);
                    }
                    if(source==null||disabled.Contains(source))continue;
                    var binding=n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                    if(binding==null)continue;
                    var item=Item(source,n.Id,n.CreationTime,binding.GetTextElements().Take(2).Select(t=>t.Text).ToList());
                    if(item!=null){
                        item.avatar=icon;result.items.Add(item);
                        if(token!=null)igTokens[token]=igTokens.ContainsKey(token)?null:item;
                    }
                }catch(COMException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
            }
        }finally{if(browser!=null)browser.Dispose();}
        if(linked!=null)foreach(var token in igTokens.Where(p=>p.Value!=null&&linked.Contains(p.Value.key)).Select(p=>p.Key).ToArray())
            igTokens.Remove(token);
        InstagramTargets.Resolve(igTokens);
        return result;
    }

    readonly string prefs;
    readonly HashSet<string> disabled=new HashSet<string>();
    readonly HashSet<string> seen=new HashSet<string>();
    readonly List<SocialItem> rows=new List<SocialItem>();
    readonly Dictionary<string,string> states=new Dictionary<string,string>();
    // Ephemeral, per-source observations of the inbox list. A successful
    // scan is independent of notification delivery or a complete history.
    readonly Dictionary<string,long> attempts=new Dictionary<string,long>();
    readonly Dictionary<string,long> successes=new Dictionary<string,long>();
    readonly Dictionary<string,long> retries=new Dictionary<string,long>();
    internal void Retry(string name,long when){if(when>0)retries[name]=when;else retries.Remove(name);}
    internal bool AccountMismatch(string name){return states.ContainsKey(name)&&states[name]=="account";}
    sealed class ConnectionCheck {
        public int consecutive,interruptions;
        public long lastProblem,recovered;
        public string reason;
        internal void Observe(string state,long at){
            if(state=="ready"){
                if(consecutive>0)recovered=at;
                consecutive=0;return;
            }
            if(state=="starting"||state=="signingIn"||state=="review"||state=="paused")return;
            if(consecutive++==0)interruptions++;
            lastProblem=at;
            switch(state){
                case "closed":case "offline":case "login":case "route":case "prompt":
                case "account":case "search":case "empty":case "timeout":reason=state;break;
                default:reason="error";break;
            }
        }
    }
    readonly Dictionary<string,ConnectionCheck> checksBySource=new Dictionary<string,ConnectionCheck>();
    internal object ListChecks(){
        return new {attempts=attempts,successes=successes,retries=retries,diagnostics=checksBySource};
    }
    internal object SyncPulse(){
        return new {type="hub-inbox-checks-v1",revision=revision,checks=ListChecks(),lastReceived=history.Last};
    }
    readonly Dictionary<string,int> arrived=new Dictionary<string,int>();
    readonly Dictionary<string,int> imported=new Dictionary<string,int>();
    readonly Dictionary<string,int> nativeUnread=new Dictionary<string,int>();
    readonly NotificationHistory history;
    readonly Dictionary<string,Dictionary<string,string>> icons=new Dictionary<string,Dictionary<string,string>>();
    readonly InstagramPhotos instagram=new InstagramPhotos();
    Dictionary<string,string> igPrevious=new Dictionary<string,string>();
    int igListRows,igIdentifiedRows;
    string igAccount="unknown";
    internal bool InstagramUnverified {get{return igAccount=="mismatch";}}
    internal readonly LinePhotoMemory LinePhotos=new LinePhotoMemory();
    readonly ToastPhotos cache;
    readonly LinePreviewPhotos lineArchive;
    readonly Dictionary<string,PreviewPhotos> inboxArchives=new Dictionary<string,PreviewPhotos>();
    int linePhotosLinked;
    internal readonly LineRefreshPlan lineRefresh;
    internal readonly LineTiming lineTiming=new LineTiming();
    readonly MessengerTiming messengerTiming=new MessengerTiming();
    int restored;
    bool cacheError;
    internal long baseline=DateTimeOffset.UtcNow.ToFileTime();
    internal long lastVersion=-1,refresh;
    int generation;
    bool running;
    internal string State="starting";
    internal int Unread {get{return rows.Count(x=>x.unread&&x.ignored==null);}}
    internal int Count {get{return rows.Count;}}
    internal int Version {get{return generation;}}
    // The page supplies an existing notification key, never a contact name
    // or a LINE identifier. Only one direct, currently enabled LINE thread.
    internal LineTiming.Query LineThread(string key,bool automatic=false){
        if(history.Error||!Enabled("line"))return null;
        var row=rows.Find(x=>x.key==key);
        if(row==null||row.source!="line"||!row.direct||row.ignored!=null||row.threadKey==null||
           row.group||row.business||row.avatarKind=="lineGroup"||String.IsNullOrWhiteSpace(row.title)||
           rows.Any(x=>x.source=="line"&&x.title==row.title&&x.threadKey!=null&&x.threadKey!=row.threadKey))return null;
        if(row.title.IndexOfAny(new[]{'*','?'})>=0||row.title.EndsWith("…")||String.IsNullOrWhiteSpace(row.preview)||
           !automatic&&(row.preview.Length>=150||row.preview.EndsWith("…")||row.preview.EndsWith("...")))return null;
        if(automatic)return new LineTiming.Query{key=row.key,thread=row.threadKey,title=row.title,version=generation,preview=row.preview};
        long at=MessageTime(row);
        if(at<=0)return null;
        var day=DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime.Date;
        long low=row.dayOnly?new DateTimeOffset(day).ToUnixTimeMilliseconds():at-90000;
        long high=row.dayOnly?new DateTimeOffset(day.AddDays(1)).ToUnixTimeMilliseconds()-1:
            row.resolution==60?at+59999:at+10000;
        return new LineTiming.Query{key=row.key,thread=row.threadKey,title=row.title,version=generation,
            preview=row.preview,low=low,high=Math.Min(row.at+10000,high)};
    }
    internal bool Enabled(string name){return !disabled.Contains(name);}
    int revision;
    object rendered;
    internal bool Receipt(string text){
        var p=text.Split(':');
        int count,decoded,dock,visible,failed,recent=0,recentPhotos=0;
        if((p.Length!=8&&p.Length!=10&&p.Length!=11)||p[0]!="social"||p[1]!="images"||p[2]!=revision.ToString()||
           !Int32.TryParse(p[3],out count)||!Int32.TryParse(p[4],out decoded)||
           !Int32.TryParse(p[5],out dock)||!Int32.TryParse(p[6],out visible)||!Int32.TryParse(p[7],out failed)||
           count<0||count>rows.Count||decoded<0||decoded>count||dock<0||dock>Math.Min(3,rows.Count)||visible<0||visible>decoded||
           failed<0||failed>count)return false;
        if(p.Length>=10&&(!Int32.TryParse(p[8],out recent)||!Int32.TryParse(p[9],out recentPhotos)||
            recent<0||recent>Math.Min(5,rows.Count)||recentPhotos<0||recentPhotos>recent))return false;
        string order=p.Length==11?p[10]:"";
        if(p.Length==11&&(order.Length!=recent||order.Any(c=>"LIMT".IndexOf(c)<0)))return false;
        rendered=new {list=count,decoded=decoded,dock=dock,visible=visible,failed=failed,recent=recent,recentPhotos=recentPhotos,
            recentSources=order.Select(c=>c=='L'?"line":c=='I'?"instagram":c=='M'?"messenger":"threads").ToArray()};
        return true;
    }
    internal object Diagnostics(){
        return new {links=Sources.ToDictionary(s=>s,s=>SocialLinks.Count(s)),lastOpen=lastOpen,sources=states,checks=ListChecks(),received=arrived,imported=imported,nativeUnread=nativeUnread,
            reviewReady=new{instagram=rows.Where(i=>i.igConfirmed&&i.replySlot!=null).Select(i=>i.threadKey).Distinct().Count(),
                messenger=rows.Where(i=>i.fbConfirmed&&i.replySlot!=null).Select(i=>i.threadKey).Distinct().Count()},
            totals=Sources.ToDictionary(s=>s,s=>rows.Count(x=>x.source==s)),
            readPreviews=Sources.ToDictionary(s=>s,s=>rows.Count(x=>x.source==s&&x.listOnly)),
            igTargets=rows.Count(i=>i.igRoute),igConversations=rows.Where(i=>i.igRoute).Select(i=>i.threadKey).Distinct().Count(),
            igListRows,igIdentifiedRows,igAccount,
            instagramSync=InstagramStatus(),igSummaryRows=rows.Count(x=>x.igSummaryCount>0),
            igNamed=rows.Where(i=>i.igRoute&&history.InstagramDisplayName(i.threadKey)!=null).Select(i=>i.threadKey).Distinct().Count(),
            unread=Sources.ToDictionary(s=>s,s=>rows.Count(x=>x.source==s&&x.unread&&x.ignored==null)),
            ignored=Sources.ToDictionary(s=>s,s=>rows.Count(x=>x.source==s&&x.ignored!=null)),
            reasons=rows.Where(x=>x.ignored!=null).GroupBy(x=>x.ignored).ToDictionary(g=>g.Key,g=>g.Count()),
            active=rows.Count(x=>x.ignored==null),
            historyLoaded=history.Loaded,historyError=history.Error,unique=rows.Select(i=>i.key).Distinct().Count(),
            lineTiming=lineTiming.Diagnostics(),lineSync=SyncStatus(),lineCaptions=rows.Count(i=>i.lineCaption!=null),
            sent=Sources.ToDictionary(s=>s,s=>history.SentCount(s)),sentReads=sentReads,
            messengerTiming=messengerTiming.Diagnostics(rows),messengerSync=MessengerStatus(),
            linePhotosSaved=lineArchive.Count,linePhotosRestored=lineArchive.Restored,linePhotosLinked,linePhotosError=lineArchive.Error,
            linePhotosMissing=rows.Count(i=>i.source=="line"&&i.ignored==null&&i.avatar==null),lineRefresh=lineRefresh.Diagnostics(),
            listPhotos=icons.ToDictionary(p=>p.Key,p=>p.Value.Count),
            inboxPhotos=inboxArchives.ToDictionary(p=>p.Key,p=>new {saved=p.Value.Count,restored=p.Value.Restored,error=p.Value.Error}),
            attached=rows.Count(x=>x.avatar!=null),latest=rows.Count>0&&rows[0].avatar!=null,rendered=rendered,
            instagramLogoReference=instagram.HasLogo,lineInMemory=LinePhotos.Count,cacheRestored=restored,cacheError=cacheError,
            photoSources=rows.Where(x=>x.avatarKind!=null).GroupBy(x=>x.avatarKind).ToDictionary(g=>g.Key,g=>g.Count())};
    }
    internal void ResetSource(string name){
        retries.Remove(name);
        states.Remove(name);icons.Remove(name);
        nativeUnread.Remove(name);
        SocialLinks.Forget(name);
        if(name=="messenger"){verifiedFacebook.Clear();fbViewer=null;}
        if(name=="instagram"){confirmedInstagram.Clear();instagram.Clear();igPrevious.Clear();igWatching=igEligible=igListRows=igIdentifiedRows=0;igAccount="unknown";}
        if(name=="line"){LinePhotos.Clear();lineRefresh.Reset();lineTiming.Reset();lineSync.Reset();looks.Clear();UpdateLineCaptions(null,0);}
        if(name=="messenger"){messengerTiming.Clear();watchingMessenger=false;lastMessengerSequence=0;}
    }
    internal SocialNotifications(string folder,bool startOff=false){
        cache=new ToastPhotos(folder);
        lineRefresh=new LineRefreshPlan(folder);
        history=new NotificationHistory(folder);
        prefs=Path.Combine(folder,"social-disabled.txt");
        try{
            if(File.Exists(prefs))disabled.UnionWith(File.ReadAllLines(prefs).Intersect(Sources));
            else if(startOff)disabled.UnionWith(Sources); // the owner switches each one on
        }
        catch(IOException){disabled.UnionWith(Sources);}
        catch(UnauthorizedAccessException){disabled.UnionWith(Sources);}
        foreach(var source in Sources){
            if(disabled.Contains(source))continue;
            history.Load(source,rows,seen);
        }
        lineArchive=new LinePreviewPhotos(folder);
        if(Enabled("line")&&!history.Error){
            lineArchive.Restore(rows);
            lineArchive.Sync(rows);
        }
        foreach(var source in new[]{"threads","messenger","instagram"}){
            var archive=new PreviewPhotos(folder,source);
            inboxArchives[source]=archive;
            if(!Enabled(source)){archive.Clear();continue;}
            if(history.Error)continue;
            archive.Restore(rows);
            archive.Sync(rows);
        }
        foreach(var item in rows)NotificationRules.Classify(item,history);
        Trim();
        ApplyChoices();
        if(!history.Error)foreach(var source in Sources.Where(Enabled))
            if(history.NeedsClocks(source))history.Save(source,rows,seen);
    }
    internal bool CalibrateLine(InboxPage page,long now){
        if(!Enabled("line")||history.Error){lineTiming.Reset();return false;}
        PrepareConversations();
        return lineTiming.Step(page,rows,now,generation,delegate{
            history.Save("line",rows,seen);
            return !history.Error;
        });
    }
    static readonly Regex InstagramDigest=new Regex(
        @"\A(?:(?:你有|您有|你收到|您收到)?\s*(?<n>[1-9][0-9]{0,4})\+?\s*(?:則|条|條)\s*(?:新訊息|新消息|新信息)|(?:you have )?(?<n>[1-9][0-9]{0,4})\+?\s+new messages?)[。.!！]?\z",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static int InstagramSummary(SocialItem x){
        if(x.source!="instagram"||x.igId!=null||x.windowsAt>0||x.key==null||!x.key.StartsWith("inbox-"))return 0;
        var m=InstagramDigest.Match((x.preview??"").Trim());
        return m.Success?Int32.Parse(m.Groups["n"].Value):0;
    }
    void PrepareConversations(){
        ApplyChoices();
        // Alias a verified thread by an existing, non-identifying notification
        // key. Never send the persistent thread hash or the LINE row token.
        foreach(var group in rows.Where(i=>i.threadKey!=null).GroupBy(i=>new {i.source,i.threadKey})){
            bool conflict=group.Key.source=="instagram"&&DifferentRecipients(group);
            string alias=conflict?null:(group.LastOrDefault(x=>x.lineId==null||x.nativeCount>0)??group.Last()).key;
            // A notification can belong to a real thread without representing
            // an individual. Never put a group or business into the people list.
            bool direct=!group.Any(i=>i.group||i.business||i.avatarKind=="lineGroup");
            bool linked=!conflict&&group.Key.source=="instagram"&&group.Any(i=>i.igRoute);
            string name=linked?history.InstagramName(group.Key.threadKey):null;
            string resolved=linked?history.InstagramDisplayName(group.Key.threadKey):null;
            bool excluded=linked&&history.InstagramGroup(group.Key.threadKey);
            string label=linked?name??resolved??NotificationHistory.TemporaryName(group.Key.threadKey):null;
            foreach(var item in group){
                item.conversation=alias;
                item.igConfirmed=linked&&direct&&!excluded&&confirmedInstagram.Contains(item.threadKey)
                    &&item.igRecipient!=null&&item.ignored==null&&!history.Error&&!history.InstagramPaused;
                // A list count has no message body. Never attach the text of a prior push.
                if(item.source=="instagram")item.igSummaryCount=InstagramSummary(item);
                item.igLabel=label;item.igName=name;item.igGroup=excluded;
                item.igPending=linked&&name==null&&resolved==null&&!excluded;
                item.direct=!conflict&&direct&&!excluded&&(linked||!PlatformLabel(item.source,item.title))&&
                    (!item.explicitKeep||NotificationRules.Reason(item.title,"",false,false)==null);
            }
        }
    }
    static bool DifferentRecipients(IEnumerable<SocialItem> items){
        return items.Where(i=>i.igRecipient!=null).Select(i=>i.igRecipient).Distinct().Take(2).Count()>1;
    }
    string arrivalKey;
    long arrivalAt;
    // Everything new in the latest reading. arrivalKey is only the newest of them.
    readonly HashSet<string> arrivals=new HashSet<string>();
    // A Windows toast already has its own system notification. Only ask the
    // tray for a fallback on a new inbox-only delivery, never on imports. Oldest first.
    internal string[] NewAlerts(string source){
        return rows.Where(x=>arrivals.Contains(x.key)&&x.key.StartsWith("inbox-")&&x.source==source&&x.unread&&!x.muted&&!x.imported&&
                      (source!="messenger"&&source!="instagram"||x.threadKey!=null&&!x.group&&!x.business)&&
                      !x.listOnly&&!x.paired&&x.ignored==null).Select(x=>x.key).Reverse().ToArray();
    }
    // The same name and words the inbox shows, or nothing once the message was read, muted or ignored.
    internal TipNote Note(string key){
        var x=rows.Find(i=>i.key==key);
        if(x==null||!x.unread||x.muted||x.ignored!=null)return null;
        string name=x.source!="instagram"||x.threadKey==null?x.title:
            history.InstagramName(x.threadKey)??history.InstagramDisplayName(x.threadKey)??x.title;
        return new TipNote{key=key,source=x.source,name=PlatformLabel(x.source,name)?"":name,
            text=x.lineBody??x.messengerBody??x.igBody??x.preview,photo=x.avatar};
    }
    internal long readDelay=10000;
    // The platform's own list shows a conversation as read, so its messages were read there.
    // That list can trail a delivery by a few seconds. Wait until it has settled, and give a
    // message it may not have caught up with yet a full minute.
    internal bool ReadOnPlatform(string source,InboxPage page,long now){
        var read=page.rows.Where(r=>r.ReadSince>0&&r.ReadSince<=now-readDelay).ToLookup(NotificationHistory.Key,r=>r.ReadSince);
        bool any=false;
        foreach(var i in rows.Where(i=>i.source==source&&i.unread&&i.ignored==null&&i.threadKey!=null&&
                (i.igRecipient==null||i.igRecipient==page.ViewerKey)))
            if(read[i.threadKey].Any(since=>i.at<=since||i.at<=now-60000)){i.unread=false;any=true;}
        return any;
    }
    internal int UnreadFor(string source){
        return rows.Count(x=>x.source==source&&x.unread&&x.ignored==null);
    }
    // Send identical avatars once. Prefer recent photos when long histories have many unique faces.
    internal static SocialItem[] CompactPhotos(IEnumerable<SocialItem> items,List<string> photos){
        var refs=new Dictionary<string,string>();
        int remaining=6*1024*1024;
        return items.Select(item=>{
            if(String.IsNullOrEmpty(item.avatar))return item;
            string token;
            if(!refs.TryGetValue(item.avatar,out token)){
                if(item.avatar.Length>remaining)return item.WithPhoto(null);
                remaining-=item.avatar.Length;
                token="@"+photos.Count;
                refs[item.avatar]=token;
                photos.Add(item.avatar);
            }
            return item.WithPhoto(token);
        }).ToArray();
    }
    internal object Packet(bool pop,bool arrivedNow=false,bool agreed=true,string signing=null,bool compact=false){
        var photos=new List<string>();
        rendered=null;
        PrepareConversations();
        PrepareReplies(agreed);
        PrepareSent();
        var key=arrivedNow&&rows.Any(i=>i.key==arrivalKey&&!i.muted)?arrivalKey:null;
        if(key==null)pop=false;
        return new {type="hub-social-v1",agreed=agreed,signing=signing,login=Sources.ToDictionary(s=>s,s=>AppHome.SignedIn(s)),revision=++revision,state=State,items=compact?CompactPhotos(rows,photos):rows.ToArray(),photos=photos,off=disabled.ToArray(),pop=pop,arrival=key,opens=true,sources=states,
            lastReceived=history.Last,checks=ListChecks(),usage=agreed?StorageUsage():null,historyError=history.Error||lineArchive.Error||inboxArchives.Values.Any(p=>p.Error),
            lineSync=SyncStatus(),messengerSync=MessengerStatus(),instagramSync=InstagramStatus()};
    }
    static long Millis(){return (DateTimeOffset.UtcNow.ToFileTime()-116444736000000000L)/10000L;}
    void ApplyChoices(){
        var owner=PreviewPhotos.InstagramOwner(rows);
        foreach(var item in rows)history.ApplyChoice(item,owner);
    }
    bool Add(SocialItem item,bool inbox,long since=0){
        NotificationRules.Classify(item,history);
        // De-duplicate the OS and inbox paths only. Two real messages from
        // the same source channel may legitimately have identical text.
        // A row found after a gap in the list readings may have had its Windows notification at any time since.
        var other=rows.FirstOrDefault(x=>!x.paired&&x.source==item.source&&
            (item.source!="instagram"||x.igRecipient==null||item.igRecipient==null||x.igRecipient==item.igRecipient)&&
            (x.igId==null||item.igRoute&&x.threadKey==item.threadKey&&x.nativeAt>0&&
              (item.igRecipient==null||x.igRecipient==item.igRecipient)&&Math.Abs(x.nativeAt-item.at)<=30000)&&
            (x.threadKey==null||item.threadKey==null||x.threadKey==item.threadKey)&&
            (Math.Abs(x.at-item.at)<=90000||since>0&&x.at>=since-90000&&x.at<=item.at||((x.imported||item.imported)&&x.preview.Length>0&&
             !PlatformLabel(x.source,x.title)&&(inbox?x:item).at<=(baseline-116444736000000000L)/10000L))&&
            x.key.StartsWith("inbox-")!=inbox&&x.preview==item.preview&&
            (x.title==item.title||(item.igRoute||x.igRoute)&&x.threadKey==item.threadKey||(item.source=="instagram"&&
            (x.avatarKind=="igMatched"||item.avatarKind=="igMatched")&&x.avatar==item.avatar)));
        if(other!=null){
            other.paired=true;
            if(item.igRoute){
                history.LinkInstagram(other,item.threadKey);
                other.igRecipient=item.igRecipient;
            }
            other.windowsKey=inbox?other.key:item.key;
            InboxTime.Merge(other,item);
            if(!inbox&&other.imported)other.listOnly=false;
            if(inbox){
                other.nativeCount=item.nativeCount;
                if(item.messengerOrder>0){
                    other.messengerOrder=item.messengerOrder;
                }
                if(item.messengerBody!=null)other.messengerBody=item.messengerBody;
                if(item.lineSync=="pending"){
                    other.lineSync=item.lineSync;other.lineBatch=item.lineBatch;other.lineAfter=item.lineAfter;
                }
                other.lineToken=item.lineToken;
                other.threadKey=item.threadKey;
                other.group=item.group;other.business=item.business;
                if(item.imported&&item.unread&&!item.listOnly)other.unread=true;
            }
            if(item.avatarKind=="igMatched"||other.avatarKind!="igMatched"&&
               (other.avatar==null||inbox&&item.avatar!=null)){
                other.avatar=item.avatar;other.avatarKind=item.avatarKind;
                other.notificationPhoto=item.notificationPhoto;
            }
            if(inbox&&item.source=="instagram")other.title=item.title;
            NotificationRules.Classify(other,history);
            history.ApplyChoice(other,other.source=="instagram"?PreviewPhotos.InstagramOwner(rows):null);
            return false;
        }
        rows.Add(item);
        history.ApplyChoice(item,item.source=="instagram"?PreviewPhotos.InstagramOwner(rows):null);
        bool notify=item.unread&&!item.imported&&item.ignored==null&&!item.muted&&!(inbox&&since>0&&Announced(item,since));
        if(notify)arrivals.Add(item.key);
        if(notify&&(arrivalKey==null||item.at>=arrivalAt)){arrivalKey=item.key;arrivalAt=item.at;}
        return notify;
    }
    // Windows already announced this chat while its list could not be read, in words of its own. The row is new, the alert is not.
    bool Announced(SocialItem item,long since){
        return rows.Any(x=>x!=item&&!x.paired&&x.source==item.source&&x.title==item.title&&!x.key.StartsWith("inbox-")&&
            (x.threadKey==null||item.threadKey==null||x.threadKey==item.threadKey)&&x.at>=since-90000&&x.at<=item.at);
    }
    void SyncInboxPhotos(string source){
        PreviewPhotos archive;
        if(!history.Error&&inboxArchives.TryGetValue(source,out archive))archive.Sync(rows);
    }
    bool ForgetInstagramPhotos(string keepOwner){
        bool changed=false;
        foreach(var row in rows.Where(i=>i.source=="instagram"&&i.avatarKind=="instagramInbox"&&
            (keepOwner==null||i.igPhotoOwner!=keepOwner||i.igRecipient!=null&&i.igRecipient!=keepOwner))){
            row.avatar=row.avatarKind=row.igPhotoOwner=null;
            changed=true;
        }
        return changed;
    }
    void Trim(){
        rows.Sort((a,b)=>a.at!=b.at?b.at.CompareTo(a.at):a.messengerOrder!=b.messengerOrder?b.messengerOrder.CompareTo(a.messengerOrder):a.lineOrder!=b.lineOrder?
            b.lineOrder.CompareTo(a.lineOrder):String.CompareOrdinal(a.key,b.key));
        if(rows.Count<=NotificationHistory.Limit)return;
        foreach(var group in rows.GroupBy(x=>x.source).ToArray()){
            int excess=group.Count()-NotificationHistory.Limit;
            if(excess<=0)continue;
            // Reclaim old read snapshots first. Keep capacity and eviction counters independent.
            var discard=new HashSet<SocialItem>(group.OrderBy(x=>Held(x)?6:x.reply!=null?5:x.trail!=null&&x.trail.Count>0?4:x.unread&&x.ignored==null?3:
                x.remindAt>0||x.pinned?2:x.listOnly||x.ignored!=null?0:1)
                .ThenBy(x=>MessageTime(x)).ThenBy(x=>x.at).Take(excess));
            rows.RemoveAll(discard.Contains);
            history.Evicted(group.Key,discard.Count);
            history.Save(group.Key,rows,seen);
            SyncInboxPhotos(group.Key);
            if(group.Key=="line"&&!history.Error)lineArchive.Sync(rows);
        }
    }
    static bool PlatformLabel(string source,string title){
        return String.Equals(source,title,StringComparison.OrdinalIgnoreCase)
            ||(source=="messenger"&&String.Equals(title,"Facebook",StringComparison.OrdinalIgnoreCase));
    }
    internal Func<InboxRow,bool> WaitingLinePhotos(){
        // A user can leave LINE minimized for hours. Retry while the original
        // preview is still present in our bounded, in-memory notification list.
        var waiting=rows.Where(i=>i.source=="line"&&i.avatar==null&&i.ignored==null)
            .Select(i=>new {i.title,i.preview,i.lineToken}).ToList();
        return r=>waiting.Any(i=>i.lineToken!=null?i.lineToken==r.LineToken:i.title==r.title&&i.preview==r.preview);
    }
    static string PhotoKind(string source,InboxRow r){
        if(r.Avatar==null)return null;
        if(source=="line")return r.IsGroup?"lineGroup":"lineContact";
        return source+"Inbox";
    }
    internal Func<InboxRow,bool> LineAllowed(){
        var choices=history.Choices("line");
        return r=>{
            string action;
            if(choices.TryGetValue(NotificationHistory.Key(r),out action))return action=="keep";
            return NotificationRules.Reason(r.title,r.preview,r.IsGroup,r.business)==null;
        };
    }
    bool MatchLine(SocialItem item,InboxRow row){
        if(item.ignored!=null||row.LineToken==null||item.threadKey==null||
           item.threadKey!=NotificationHistory.Key(row)||item.title!=Plain(row.title,80))return false;
        return lineArchive.SameElement(item,row)||(item.lineToken==null&&item.preview==Plain(row.preview,150));
    }
    internal HashSet<string> LineTargets(InboxPage page,bool full){
        var allowed=LineAllowed();
        var targets=new HashSet<string>();
        if(!Enabled("line")||history.Error||lineArchive.Error||page.state!="ready")return targets;
        var live=rows.Where(x=>x.source=="line"&&x.ignored==null&&(full||x.avatar==null)).ToLookup(x=>x.threadKey);
        foreach(var g in page.rows.GroupBy(x=>x.title)){
            if(g.Count()!=1)continue;
            var r=g.First();
            if(r.LineToken!=null&&allowed(r)&&live[NotificationHistory.Key(r)].Any(item=>MatchLine(item,r)))
                targets.Add(r.LineToken);
        }
        return targets;
    }
    // Commit only on the desktop owner thread. Recheck the live notice after
    // the background worker returns and never write a notification/read state.
    internal int UpdateLinePictures(IEnumerable<InboxRow> captured){
        if(!Enabled("line")||history.Error||lineArchive.Error)return 0;
        int changed=0;
        var current=rows.Where(x=>x.source=="line"&&x.ignored==null).ToLookup(x=>x.threadKey);
        foreach(var r in captured.Where(r=>r.Avatar!=null)){
            foreach(var item in current[NotificationHistory.Key(r)]){
                if(!MatchLine(item,r))continue;
                if(item.avatar!=r.Avatar||item.avatarKind!=PhotoKind("line",r)){
                    item.avatar=r.Avatar;item.avatarKind=PhotoKind("line",r);changed++;
                }
                item.lineToken=r.LineToken;
            }
        }
        if(changed>0)lineArchive.Sync(rows);
        return changed;
    }
    internal static long MessageTime(SocialItem x){return x.sourceAt>0||x.imported?x.sourceAt:x.at;}
    static DateTime LocalDay(long at){return DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime.Date;}
    bool UpdateLineCaptions(List<InboxRow> list,long now){
        var next=new Dictionary<SocialItem,LineCaption>();
        if(list!=null){
            var linked=rows.Where(x=>x.source=="line"&&x.threadKey!=null).ToLookup(x=>x.threadKey);
            foreach(var g in list.GroupBy(r=>r.id)){
                var r=g.First();
                if(g.Count()!=1||!r.stableListPreview||r.unread||r.IsGroup||r.group||r.business||
                   String.IsNullOrEmpty(r.LineToken)||String.IsNullOrWhiteSpace(r.preview)||
                   String.IsNullOrEmpty(r.title)||r.title.Length>80||PlatformLabel("line",r.title))continue;
                var thread=linked[NotificationHistory.Key(r)];
                if(thread.Any(i=>i.group||i.business||i.avatarKind=="lineGroup"||i.title!=r.title))continue;
                var prior=thread.Where(i=>i.ignored==null).OrderByDescending(MessageTime).ThenByDescending(i=>i.lineOrder).ThenByDescending(i=>i.at).FirstOrDefault();
                if(prior==null)continue;
                string preview=Plain(r.preview,150);
                if(preview==prior.preview||preview==prior.lineBody||NotificationRules.Reason(r.title,preview,false,false)!=null)continue;
                var clock=new SocialItem{at=now,imported=true};
                if(!InboxTime.Stamp("line",r,clock,now))continue;
                long last=MessageTime(prior);
                // A date-only stamp is a day, not a midnight message. The list
                // wins a same-day tie only after two matching observations.
                if(clock.dayOnly?LocalDay(clock.sourceAt)<LocalDay(last):clock.sourceAt/60000<last/60000)continue;
                if(clock.dayOnly&&r.LiveChange&&r.FirstSeenAt>=last&&LocalDay(r.FirstSeenAt)==LocalDay(clock.sourceAt)){
                    clock.sourceAt=r.FirstSeenAt;
                }
                var caption=new LineCaption{text=preview,at=clock.sourceAt,dayOnly=clock.dayOnly};
                caption.mine=OwnCaption(prior.threadKey,caption);
                next[prior]=caption;
            }
        }
        bool changed=false;
        foreach(var row in rows.Where(x=>x.source=="line")){
            LineCaption value;
            next.TryGetValue(row,out value);
            var old=row.lineCaption;
            if(old==value||old!=null&&value!=null&&old.text==value.text&&old.at==value.at&&old.dayOnly==value.dayOnly&&old.mine==value.mine)continue;
            row.lineCaption=value;changed=true;
        }
        return changed;
    }
    // The new list text can arrive a poll before the image. Carry the photo
    // only when replacing the exact same preview in the same conversation.
    static void KeepSnapshotPhoto(SocialItem item,SocialItem old,string verifiedViewer=null){
        if(old==null||item.avatar!=null||old.avatar==null||old.avatarKind!=item.source+"Inbox"||
           (item.source!="threads"&&item.source!="messenger"&&item.source!="instagram")||item.source!=old.source||
           item.threadKey==null||item.threadKey!=old.threadKey)return;
        // A later read preview has its own receipt key. Reuse only the verified thread photo,
        // and on Instagram only after the current viewer has also been checked.
        if(item.key!=old.key&&item.source=="instagram"&&(verifiedViewer==null||verifiedViewer!=old.igPhotoOwner))return;
        if(item.source=="instagram"){
            if(old.igPhotoOwner==null||item.igRecipient!=null&&item.igRecipient!=old.igPhotoOwner)return;
            item.igPhotoOwner=old.igPhotoOwner;
        }
        item.avatar=old.avatar;item.avatarKind=old.avatarKind;
    }
    bool RememberIncoming(string source,InboxRow r,long observed,int order,string verifiedViewer){
        if(!r.incoming||r.unread||r.IsGroup||r.group||r.business||String.IsNullOrWhiteSpace(r.preview)||
           String.IsNullOrWhiteSpace(r.title)||PlatformLabel(source,r.title))return false;
        string id=NotificationHistory.Key(r);
        var thread=rows.Where(x=>x.source==source&&x.threadKey==id).ToList();
        if(thread.Any(x=>x.business||x.group||x.avatarKind=="lineGroup")||
           history.Choice(source,id)=="ignore"||NotificationRules.Reason(r.title,r.preview,false,false)!=null)return false;
        string text=Plain(r.preview,150),title=Plain(r.title,80);
        // A read badge can disappear in the same tick as a delivery. Don't
        // create a second list-only snapshot of that already retained event.
        if(source=="messenger"&&thread.Any(x=>x.messengerOrder>0&&x.preview==text&&
            Math.Abs(x.at-r.FirstSeenAt)<15000))return false;
        var item=new SocialItem{key="inbox-"+Guid.NewGuid().ToString("N"),source=source,threadKey=id,
            title=title,preview=text,imported=true,listOnly=true,at=observed-order,lineToken=r.LineToken};
        if(source=="messenger"&&r.preview!=text)item.messengerBody=Plain(r.preview,512);
        if(!InboxTime.Stamp(source,r,item,observed))return false;
        InboxTime.ObserveArrival(r,item);
        var previous=thread.OrderByDescending(MessageTime).ThenByDescending(x=>x.at).FirstOrDefault();
        if(previous!=null){
            if(source=="messenger"&&RepairMessengerPreview(r,item,previous,thread,observed))return true;
            // An older list snapshot can now render emoji that were absent
            // from innerText. Re-formatting it must not turn it into a new
            // receipt or refresh an unrelated historical row.
            if(source=="messenger"&&!String.IsNullOrEmpty(r.withoutEmoji)&&
               previous.preview==Plain(r.withoutEmoji,150)&&
               (item.sourceAt<=observed-86400000L||previous.listOnly&&item.estimated&&
                item.sourceAt-MessageTime(previous)<=1000L*item.resolution))return false;
            long prior=MessageTime(previous);
            if(previous.preview==text){
                // Relative dates change on their own. Re-reading the same row
                // must not bump its timestamp, notify, or duplicate a real alert.
                // The website clock may be a few seconds ahead of the local
                // toast. This is a list snapshot of the latest message, not
                // another OS event. Never collapse two real notifications.
                bool sameReceipt=previous.windowsAt>0&&item.nativeAt>0&&
                    Math.Abs(previous.windowsAt-item.nativeAt)<=10000&&
                    thread.Count(x=>x.windowsAt>0&&x.preview==text&&Math.Abs(x.windowsAt-item.nativeAt)<=10000)==1;
                if(prior==0||item.nativeAt>0&&previous.nativeAt==0&&(sameReceipt||previous.windowsAt==0&&item.nativeAt<=previous.at)){
                    if(item.sourceAt>previous.at+60000&&item.estimated)return false;
                    return InboxTime.Merge(previous,item);
                }
                if(item.estimated||item.sourceAt<=prior||item.dayOnly&&item.sourceAt-prior<86400000)return false;
            }
            if(prior>item.sourceAt)return false;
        }
        // Keep prior incoming text if a later, distinct read event was observed.
        // Equal or unresolved clocks may be corrections to the same snapshot.
        var snapshot=thread.Where(x=>x.listOnly).OrderByDescending(MessageTime).FirstOrDefault();
        if(snapshot!=null&&snapshot.reply==null&&snapshot.trail==null&&item.sourceAt<=MessageTime(snapshot)){
            item.key=snapshot.key;
            rows.Remove(snapshot);
        }
        if(source=="line")lineArchive.Reuse(r);
        item.avatar=source=="instagram"&&instagram.IsLogo(InstagramPhotos.Sample(r.Avatar))?null:r.Avatar;
        item.avatarKind=PhotoKind(source,r);
        KeepSnapshotPhoto(item,snapshot,verifiedViewer);
        Add(item,true);
        return true;
    }
    static bool InstagramThread(string id){
        return Regex.IsMatch(id??"",@"\A/direct/t/[1-9][0-9]{0,39}\z");
    }
    string PrepareInstagram(InboxPage page,out bool migrated){
        migrated=false;
        var list=page.identities==null?page.rows:page.rows.Concat(page.identities).ToList();
        igListRows=list.Count;
        var bound=rows.Where(i=>i.igRoute).ToList();
        var owners=bound.Select(i=>i.igRecipient).Where(k=>k!=null).Distinct().ToList();
        var keys=new HashSet<string>(bound.Select(i=>i.threadKey));
        string account=page.ViewerKey==null||owners.Count==0?"unknown":owners.Contains(page.ViewerKey)?"matched":"mismatch";
        var uses=list.SelectMany(r=>new[]{r.id,r.alt}.Where(InstagramThread).Distinct()).ToLookup(id=>id);
        // The current push URL uses thread_key. Prefer it even before a
        // notification arrives. Keep an explicit prior match on thread_fbid.
        foreach(var row in list){
            if(!InstagramThread(row.id)||!InstagramThread(row.alt)||row.id==row.alt)continue;
            var original=NotificationHistory.Key(row);
            var alt=NotificationHistory.Key(new InboxRow{id=row.alt});
            if(uses[row.id].Count()>1||uses[row.alt].Count()>1||keys.Contains(original)&&keys.Contains(alt)){
                row.id="";continue;
            }
            if(keys.Contains(original))continue;
            if(account=="matched"){
                var old=rows.Where(x=>x.source=="instagram"&&!x.igRoute&&x.threadKey==original).ToList();
                if(old.Count>0){
                    history.MoveInstagramListKey(original,alt,page.ViewerKey);
                    foreach(var entry in old){
                        entry.threadKey=alt;
                        NotificationRules.Classify(entry,history);
                    }
                    migrated=true;
                }
            }
            row.id=row.alt;
        }
        page.rows.RemoveAll(r=>String.IsNullOrEmpty(r.id));
        igIdentifiedRows=list.Where(r=>InstagramThread(r.id)).GroupBy(r=>r.id).Count(g=>g.Count()==1);
        return account;
    }
    bool MatchInstagramNames(List<InboxRow> list,string viewer){
        // Only an unambiguous thread ID observed twice can name a push.
        // A contact's last line may be an outgoing message or a status.
        // Neither is copied into the push or used as evidence of a new arrival.
        var candidates=list.Where(r=>InstagramThread(r.id))
            .GroupBy(NotificationHistory.Key).Where(g=>g.Count()==1)
            .ToDictionary(g=>g.Key,g=>g.Single());
        var next=new Dictionary<string,string>();
        bool changed=false;
        var targets=rows.Where(i=>i.igRoute).ToLookup(i=>i.threadKey);
        foreach(var pair in candidates){
            var r=pair.Value;
            string hash=pair.Key,title=Plain(r.title,80);
            if(title.Length==0||PlatformLabel("instagram",title)||!targets.Contains(hash))continue;
            if(targets[hash].Any(t=>t.igRecipient!=null&&t.igRecipient!=viewer))continue;
            string state=title+"\n"+(r.group||r.IsGroup)+"\n"+r.business;
            next[hash]=state;
            string before;
            if(!igPrevious.TryGetValue(hash,out before)||state!=before)continue;
            changed|=history.UpdateInstagramDisplayName(hash,title);
            foreach(var target in targets[hash]){
                if((r.group||r.IsGroup)&&!target.group){target.group=true;changed=true;}
                if(r.business&&!target.business){target.business=true;changed=true;}
                NotificationRules.Classify(target,history);
            }
        }
        igPrevious=next;
        return changed;
    }
    // Fewer unread with other words: either the earlier ones were read elsewhere and this one is new, or the last
    // one was taken back and an earlier one shows again. The list clock tells a repeated sentence from the old one.
    bool Shown(string source,InboxRow r,long now){
        string key=NotificationHistory.Key(r),text=Plain(r.preview,150);
        if(Regex.IsMatch(text,"收回(?:了)?(?:一則)?訊息|unsent a message",RegexOptions.IgnoreCase))return true;
        var clock=new SocialItem{at=now};
        InboxTime.Stamp(source,r,clock,now);
        return rows.Any(i=>i.source==source&&i.threadKey==key&&i.preview==text&&(clock.nativeAt==0||clock.nativeAt-MessageTime(i)<60000));
    }
    // The saved rows belong to a known Messenger account, but this page did not say whose list it shows.
    // That is not a different account yet: keep both apart and read again.
    internal bool Unconfirmed(string source,InboxPage page){
        return source=="messenger"&&page.state=="ready"&&page.rows!=null&&page.ViewerKey==null&&
            rows.Any(i=>i.source==source&&i.fbOwner!=null);
    }
    internal void Accept(string source,InboxPage page,InboxChanges changes,Action<bool> emit){
        arrivalKey=null;arrivals.Clear();
        if(!Enabled(source))return;
        bool migrated=false;
        if(source=="instagram"&&page.state=="ready"&&page.rows!=null){
            igAccount=PrepareInstagram(page,out migrated);
            if(igAccount=="mismatch"){
                // Do not import a different WebView account. Keep Windows
                // notifications, existing local previews and user settings.
                changes.Clear();instagram.Clear();icons.Remove(source);
                nativeUnread[source]=page.rows.Count(i=>i.unread);
                page=InboxPage.Failed("account");
            }
        }
        if(Unconfirmed(source,page))page=InboxPage.Failed("starting");
        if(source=="messenger"&&page.state=="ready"&&page.rows!=null&&page.ViewerKey!=null&&
           rows.Any(i=>i.source==source&&i.fbOwner!=null&&i.fbOwner!=page.ViewerKey)){
            // Do not pollute the archived owner's history or routes on an
            // account switch in a shared WebView profile.
            changes.Clear();SocialLinks.Forget(source);icons.Remove(source);
            page=InboxPage.Failed("account");
        }
        if(page.state=="ready"&&page.rows!=null)SocialLinks.Learn(source,page);
        bool changed=migrated||!states.ContainsKey(source)||states[source]!=page.state;
        if(source=="instagram"&&(page.state=="account"||page.state=="login")){
            changed|=ForgetInstagramPhotos(null);
            if(inboxArchives[source].Count>0)inboxArchives[source].Clear();
        }
        states[source]=page.state;
        if(source=="messenger")changed|=ObserveFacebook(page);
        if(source=="instagram"){
            changed|=ObserveInstagramIdentity(page);
            int watching=page.state=="ready"&&page.rows!=null?page.rows.Count(r=>r.IgDelivery!=null):0;
            changed|=igWatching!=watching||igEligible!=page.IgEligible;
            igWatching=watching;igEligible=page.IgEligible;
        }
        if(source=="instagram"&&(page.state!="ready"||page.rows==null))igPrevious.Clear();
        if(source=="messenger"&&(page.state!="ready"||page.rows==null)){messengerTiming.Clear();watchingMessenger=false;}
        bool pop=false;
        if(source=="line"){
            LinePhotos.Update(page);
            if(page.state!="ready"||page.rows==null){icons.Remove(source);changed|=UpdateLineCaptions(null,0);}
            else if(page.rows.Any(r=>r.PhotoAttempted&&r.Avatar!=null))
                changed|=UpdateLinePictures(page.rows.Where(r=>r.PhotoAttempted))>0;
        }
        if(page.state=="ready"&&page.rows!=null){
            int unreadRows=page.rows.Count(x=>x.unread);
            if(!nativeUnread.ContainsKey(source)||nativeUnread[source]!=unreadRows)changed=true;
            nativeUnread[source]=unreadRows;
            bool archivePhotos=inboxArchives.ContainsKey(source),updatedPhoto=false;
            string viewer=source=="instagram"&&igAccount=="matched"&&page.ViewerKey==PreviewPhotos.InstagramOwner(rows)
                ?page.ViewerKey:null;
            if(archivePhotos){
                // A duplicated ID is ambiguous even if only one image finished loading.
                var candidates=source=="instagram"&&page.identities!=null?page.rows.Concat(page.identities):page.rows;
                foreach(var g in candidates.GroupBy(r=>r.id).Where(g=>String.IsNullOrEmpty(g.Key)||g.Count()!=1))
                    foreach(var row in g)row.Avatar=null;
            }
            if(source=="instagram"){
                if(instagram.Update(page)){
                    foreach(var existing in rows.Where(i=>i.source==source))
                        changed|=instagram.Resolve(existing);
                }
                // Check each image once per list row, not once per historical message.
                foreach(var r in page.rows.Where(x=>x.Avatar!=null)){
                    var pixels=InstagramPhotos.Sample(r.Avatar);
                    if(pixels==null||instagram.IsLogo(pixels))r.Avatar=null;
                }
            }
            var photos=page.rows.GroupBy(x=>Plain(x.title,80)).Where(g=>g.Count()==1&&!PlatformLabel(source,g.Key)&&g.First().Avatar!=null)
                .ToDictionary(g=>g.Key,g=>g.First().Avatar);
            if(!icons.ContainsKey(source)||photos.Count!=icons[source].Count)changed=true;
            icons[source]=photos;
            var byThread=page.rows.Where(x=>x.Avatar!=null).GroupBy(NotificationHistory.Key)
                .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First());
            bool attachedLine=false;
            foreach(var item in rows.Where(i=>i.source==source&&i.ignored==null&&(i.avatar==null||archivePhotos&&i.threadKey!=null))){
                if(source=="instagram")continue; // Bind after list updates and viewer checks.
                if(item.threadKey!=null&&source!="line"){
                    InboxRow linked;
                    if(byThread.TryGetValue(item.threadKey,out linked)&&
                       (item.avatar!=linked.Avatar||item.avatarKind!=PhotoKind(source,linked))){
                        item.avatar=linked.Avatar;item.avatarKind=PhotoKind(source,linked);updatedPhoto=changed=true;
                    }
                    continue;
                }
                if(source=="line"){
                    var match=page.rows.Where(x=>x.Avatar!=null&&
                        (item.threadKey==null||item.threadKey==NotificationHistory.Key(x))&&
                        (item.lineToken!=null?x.LineToken==item.lineToken:
                            Plain(x.title,80)==item.title&&Plain(x.preview,150)==item.preview)).ToList();
                    if(match.Count==1&&page.rows.Count(r=>r.title==item.title)==1){
                        item.avatar=match[0].Avatar;item.avatarKind=PhotoKind(source,match[0]);
                        item.lineToken=match[0].LineToken;attachedLine=changed=true;
                    }
                    continue;
                }
                string pic;
                if(photos.TryGetValue(item.title,out pic)){item.avatar=pic;changed=true;}
            }
            if(source=="line"&&!history.Error){
                int linked=lineArchive.AttachVerified(rows,page);
                if(linked>0){linePhotosLinked+=linked;attachedLine=changed=true;}
            }
            bool dirty=migrated;
            long now=Millis();
            if(source=="line"&&!history.Error&&history.LineSince==0){history.LineSince=now;dirty=true;}
            var alreadyRead=new List<InboxRow>();
            var confirmed=new List<InboxRow>();
            var updates=changes.Observe(page.rows,r=>{
                bool modified;history.Observe(source,r,now,out modified);dirty|=modified;
            },alreadyRead.Add,confirmed.Add,now);
            if(source=="messenger")changed|=CollectMessenger(page,updates,changes,now);
            var covered=new HashSet<InboxRow>();
            if(source=="instagram"&&CollectInstagram(page,now,covered,ref pop))dirty=changed=true;
            foreach(var r in confirmed){
                string key=NotificationHistory.Key(r);
                var existing=rows.Where(i=>i.source==source&&i.threadKey==key).OrderByDescending(i=>i.at).FirstOrDefault();
                if(existing==null||existing.nativeAt!=0||existing.nativeCount!=r.count||
                   (existing.title!=Plain(r.title,80)&&!existing.igRoute)||existing.preview!=Plain(r.preview,150))continue;
                var extra=new SocialItem{at=existing.at,imported=existing.imported,firstSeenAt=existing.firstSeenAt};
                if(InboxTime.Stamp(source,r,extra,now)&&InboxTime.Merge(existing,extra))dirty=changed=true;
            }
            int offset=0;
            foreach(var r in updates){
                bool modified;
                var prior=source=="line"?history.LastLine(r):null;
                bool accept=history.Observe(source,r,now,out modified,x=>Shown(source,x,now));
                dirty|=modified;
                if(!accept||covered.Contains(r))continue;
                var counter=r.Initial?imported:arrived;
                if(!counter.ContainsKey(source))counter[source]=0;
                counter[source]++;
                history.Received(source,now);
                if(source=="line"&&page.rows.Count(x=>x.title==r.title)==1&&LineAllowed()(r))lineArchive.Reuse(r);
                if(source=="instagram"&&instagram.IsLogo(InstagramPhotos.Sample(r.Avatar)))r.Avatar=null;
                var notice=new SocialItem{key="inbox-"+Guid.NewGuid().ToString("N"),source=source,unread=true,threadKey=NotificationHistory.Key(r),
                    imported=r.Initial,nativeCount=r.count,title=Plain(r.title,80),preview=Plain(r.preview,150),at=now-offset++,avatar=r.Avatar,
                    group=r.IsGroup||r.group,business=r.business,avatarKind=PhotoKind(source,r),lineToken=r.LineToken};
                InboxTime.Stamp(source,r,notice,now);
                if(source=="messenger"&&notice.preview!=r.preview)notice.messengerBody=Plain(r.preview,512);
                if(source=="messenger"&&r.receivedAt>0){
                    notice.at=r.receivedAt;notice.messengerOrder=r.sequence;
                    if(r.observedRead){notice.imported=true;notice.unread=false;}
                    messengerCollected++;
                }
                InboxTime.ObserveArrival(r,notice);
                // A native badge may follow a list preview. Keep the real
                // receipt and one copy of the message, never a second alert.
                var snapshot=rows.Where(x=>x.source==source&&x.threadKey==notice.threadKey&&x.listOnly)
                    .OrderByDescending(MessageTime).FirstOrDefault();
                if(snapshot!=null&&snapshot.reply==null&&snapshot.trail==null&&snapshot.preview==notice.preview&&
                   (notice.imported||notice.sourceAt<=0||Math.Abs(snapshot.sourceAt-notice.sourceAt)<60000)){
                    rows.Remove(snapshot);
                    notice.key=snapshot.key;
                    KeepSnapshotPhoto(notice,snapshot);
                    if(notice.imported||notice.sourceAt>0&&Math.Abs(snapshot.sourceAt-notice.sourceAt)<60000){
                        InboxTime.Merge(snapshot,notice);
                        notice.unread=false;notice.sourceAt=snapshot.sourceAt;notice.firstSeenAt=snapshot.firstSeenAt;
                        notice.nativeAt=snapshot.nativeAt;notice.windowsAt=snapshot.windowsAt;notice.observed=snapshot.observed;notice.screenClock=snapshot.screenClock;
                        notice.ageWindow=snapshot.ageWindow;
                        notice.resolution=snapshot.resolution;notice.estimated=snapshot.estimated;notice.dayOnly=snapshot.dayOnly;
                    }
                }
                if(source=="line")QueueLine(notice,r,prior,page);
                pop|=Add(notice,true,r.Since);
                if(source=="messenger"&&r.observedRead){
                    history.Observe(source,new InboxRow{id=r.id,unread=false},now,out modified);
                    dirty=true;
                }
                changed=true;
            }
            foreach(var r in alreadyRead){
                if(!covered.Contains(r)&&RememberIncoming(source,r,now,offset++,viewer))dirty=changed=true;
            }
            if(source=="instagram"){
                var list=page.identities==null?page.rows:page.rows.Concat(page.identities).ToList();
                if(MatchInstagramNames(list,page.ViewerKey))dirty=changed=true;
                // Also covers rows created or paired during this poll. A notification
                // image, a name match or a platform logo alone never proves ownership.
                if(viewer!=null){
                    foreach(var item in rows.Where(i=>i.source==source&&i.threadKey!=null&&i.ignored==null&&
                        (i.igRecipient==null||i.igRecipient==viewer))){
                        InboxRow verified;
                        if(!byThread.TryGetValue(item.threadKey,out verified)||!InstagramThread(verified.id))continue;
                        if(item.avatar==verified.Avatar&&item.avatarKind=="instagramInbox"&&item.igPhotoOwner==viewer)continue;
                        item.avatar=verified.Avatar;item.avatarKind="instagramInbox";item.igPhotoOwner=viewer;
                        updatedPhoto=changed=true;
                    }
                }
            }
            if(source=="messenger"&&BindFacebook())dirty=changed=true;
            if(SentFromList(source,page,viewer,now))dirty=changed=true;
            if(ReadOnPlatform(source,page,now))dirty=changed=true;
            Trim();
            if(source=="line")changed|=UpdateLineCaptions(page.rows,now);
            if(source=="messenger"&&messengerTiming.Observe(page.rows,rows,now))dirty=changed=true;
            if(dirty)history.Save(source,rows,seen);
            if(archivePhotos&&(dirty||updatedPhoto))SyncInboxPhotos(source);
            if(source=="line"&&(dirty||attachedLine)&&!history.Error)lineArchive.Sync(rows);
        }
        // Report only completed reads. Auth prompts, retries and a suspended
        // WebView must not advance the most recent successful read.
        if(page.state!="signingIn"&&page.state!="starting"&&page.state!="review"&&page.state!="paused"){
            attempts[source]=Millis();
            ConnectionCheck check;
            if(!checksBySource.TryGetValue(source,out check))checksBySource[source]=check=new ConnectionCheck();
            check.Observe(page.state=="ready"&&page.rows==null?"empty":page.state,attempts[source]);
        }
        if(page.state=="ready"&&page.rows!=null)successes[source]=attempts[source];
        if(page.state=="account")successes.Remove(source);
        if(changed)emit(pop);
    }
    internal bool Apply(Snapshot batch){
        arrivalKey=null;arrivals.Clear();
        bool added=false;
        State=batch.state;
        if(State=="denied"){
            rows.RemoveAll(x=>x.reply==null&&x.trail==null&&!x.key.StartsWith("inbox-")&&!x.paired);seen.Clear();
            foreach(var item in rows.Where(x=>x.reply!=null||x.trail!=null)){
                if(!item.key.StartsWith("inbox-"))seen.Add(item.key);
                if(item.windowsKey!=null)seen.Add(item.windowsKey);
            }
            foreach(var s in Sources.Where(Enabled)){history.Save(s,rows,seen);SyncInboxPhotos(s);}
            return false;
        }
        var dirty=new HashSet<string>();
        foreach(var item in batch.items.OrderBy(x=>x.at)){
            if(disabled.Contains(item.source))continue;
            if(!seen.Add(item.key)){
                var existing=rows.Find(x=>x.key==item.key||x.windowsKey==item.key);
                if(item.igRoute&&existing!=null&&(!existing.igRoute||existing.igRecipient==null&&item.igRecipient!=null)&&
                   (existing.threadKey==null||existing.threadKey==item.threadKey)){
                    history.LinkInstagram(existing,item.threadKey);
                    existing.igRecipient=item.igRecipient;
                    NotificationRules.Classify(existing,history);
                    batch.linked=true;
                    dirty.Add("instagram");
                }
                if(item.avatar!=null){
                    if(existing!=null&&existing.avatar==null){
                        if(existing.source=="instagram"){
                            existing.notificationPhoto=item.avatar;
                            instagram.Resolve(existing);
                        }else existing.avatar=item.avatar;
                    }
                }
                continue;
            }
            item.unread=item.at>(baseline-116444736000000000L)/10000L;
            dirty.Add(item.source);
            history.Received(item.source,item.at);
            Dictionary<string,string> book;
            string pic;
            if(item.source=="instagram"){
                item.notificationPhoto=item.avatar;
                instagram.Resolve(item);
            }else if(item.source!="line"&&item.avatar==null&&icons.TryGetValue(item.source,out book)&&book.TryGetValue(item.title,out pic))item.avatar=pic;
            added|=Add(item,false);
        }
        if(batch.linked)foreach(var item in rows.Where(x=>x.source=="instagram"&&x.threadKey!=null))
            NotificationRules.Classify(item,history);
        Trim();
        // Keep identities only while the OS or our bounded view still contains them.
        seen.IntersectWith(batch.items.Select(x=>x.key).Concat(rows.Select(x=>x.key)).Concat(rows.Select(x=>x.windowsKey)));
        foreach(var s in dirty)history.Save(s,rows,seen);
        if(dirty.Contains("instagram")){
            batch.linked|=ForgetInstagramPhotos(PreviewPhotos.InstagramOwner(rows));
            SyncInboxPhotos("instagram");
        }
        return added;
    }
    // After the clock was set back, what arrives next would look older than this run and count as read.
    internal void ClockBack(long now){
        long time=now*10000L+116444736000000000L;
        if(time<baseline)baseline=time-TimeSpan.FromMinutes(1).Ticks;
    }
    // -1 reads the whole notification list again, at least once a minute.
    internal long ScanFrom(long now){return InboxRecovery.Reached(now,refresh,60000)?-1:lastVersion;}
    internal async Task Poll(Action<bool> emit){
        if(running)return;
        running=true;
        try{
            var off=disabled.ToArray();
            int gen=generation;
            string previous=State;
            int count=rows.Count;
            int photos=rows.Count(x=>x.avatar!=null);
            Snapshot batch;
            ClockBack(Millis());
            long version=ScanFrom(Millis());
            var linked=new HashSet<string>(rows.Where(x=>x.igRoute&&x.igRecipient!=null).Select(x=>x.windowsKey??x.key));
            try{batch=await Task.Run(()=>Scan(off,version,linked));}
            catch(Exception){batch=new Snapshot{state="error"};}
            if(gen!=generation||batch==null)return;
            lastVersion=batch.state=="ready"?batch.version:-1;
            refresh=Millis()+60000;
            if(batch.state=="ready"||batch.state=="denied"||batch.state=="paused"){
                cacheError=false;
                int supplied=batch.items.Count(x=>x.avatar!=null);
                foreach(var source in Sources){
                    try{
                        if(disabled.Contains(source)||batch.state!="ready")cache.Clear(source);
                        else cache.Sync(source,batch.items);
                    }catch(IOException){cacheError=true;}catch(UnauthorizedAccessException){cacheError=true;}
                     catch(System.Security.Cryptography.CryptographicException){cacheError=true;}
                }
                restored=batch.items.Count(x=>x.avatar!=null)-supplied;
            }
            bool added=Apply(batch);
            if(added||batch.linked||previous!=State||count!=rows.Count||photos!=rows.Count(x=>x.avatar!=null))emit(added);
        }finally{running=false;}
    }
    internal bool Command(string cmd){
        if(String.IsNullOrEmpty(cmd))return false;
        if(cmd.StartsWith("pin:")||cmd.StartsWith("mute:")||cmd.StartsWith("remind:")){
            var parts=cmd.Split(':');
            bool reminder=parts[0]=="remind";
            if(parts.Length!=(reminder?3:2))return false;
            var item=rows.Find(i=>i.key==parts[1]);
            if(item==null||!Enabled(item.source))return false;
            long when=0;
            if(reminder&&(parts[2].Length>15||parts[2].Any(c=>c<'0'||c>'9')||!Int64.TryParse(parts[2],System.Globalization.NumberStyles.None,
               System.Globalization.CultureInfo.InvariantCulture,out when)||when>253402300799999L))return false;
            return history.Organize(item,parts[0],when,rows,seen);
        }
        if(cmd=="recheck-messenger"){
            if(!Enabled("messenger")||!AccountMismatch("messenger"))return false;
            generation++;
            return true;
        }
        if(cmd=="recheck-ig"){
            if(!Enabled("instagram"))return false;
            generation++;
            return true;
        }
        if(cmd.StartsWith("ig:")){
            var args=cmd.Split(new[]{':'},4);
            if(args.Length!=4||(args[1]!="0"&&args[1]!="1")||args[3].Length>24||args[3].Any(Char.IsControl))return false;
            var x=rows.Find(i=>i.source=="instagram"&&i.key==args[2]&&i.threadKey!=null);
            if(x==null||!rows.Any(i=>i.igRoute&&i.threadKey==x.threadKey&&i.source=="instagram"))return false;
            history.SetInstagram(x.threadKey,Plain(args[3],24),args[1]=="1");
            history.Save("instagram",rows,seen);
        }else if(cmd=="read"||cmd.StartsWith("read-source:")){
            var filter=cmd=="read"?null:cmd.Substring(12);
            if(filter!=null&&!Sources.Contains(filter))return false;
            foreach(var s in Sources.Where(x=>Enabled(x)&&(filter==null||x==filter))){
                foreach(var i in rows.Where(x=>x.source==s&&x.ignored==null))i.unread=false;
                history.Save(s,rows,seen);
            }
        }else if(cmd=="ig-sync-pause"||cmd=="ig-sync-resume"){
            if(!Enabled("instagram")||history.Error)return false;
            history.InstagramPaused=cmd=="ig-sync-pause";
            history.InstagramSince=igStarted=Millis();
            igEligible=igWatching=0;
            history.Save("instagram",rows,seen);
            generation++;
        }else if(cmd=="line-sync-pause"||cmd=="line-sync-resume"){
            if(!Enabled("line")||history.Error)return false;
            history.LinePaused=cmd=="line-sync-pause";
            history.LineSince=Millis();
            lineSync.Reset();
            foreach(var x in rows.Where(i=>i.lineSync=="pending"))x.lineSync="preview";
            history.Save("line",rows,seen);
            generation++;
        }else if(cmd.StartsWith("read-thread:")){
            var item=rows.Find(i=>i.key==cmd.Substring(12));
            if(item==null||item.threadKey==null||item.ignored!=null||!Enabled(item.source))return false;
            if(item.source=="instagram"&&DifferentRecipients(rows.Where(i=>i.source==item.source&&i.threadKey==item.threadKey)))return false;
            foreach(var i in rows.Where(i=>i.source==item.source&&i.threadKey==item.threadKey&&i.ignored==null&&i.at<=item.at))
                i.unread=false;
            history.Save(item.source,rows,seen);
        }else if(cmd.StartsWith("rule:")){
            var a=cmd.Split(':');
            if(a.Length!=3||!new[]{"ignore","keep","auto"}.Contains(a[1]))return false;
            var item=rows.Find(x=>x.key==a[2]);
            if(item==null)return false;
            string scope=NotificationRules.Scope(item);
            history.Choose(item.source,scope,a[1]);
            foreach(var r in rows.Where(x=>x.source==item.source&&NotificationRules.Scope(x)==scope))
                NotificationRules.Classify(r,history);
            history.Save(item.source,rows,seen);
            generation++;
        }else if(cmd.StartsWith("read:")){
            var match=rows.Find(i=>i.key==cmd.Substring(5));
            if(match==null)return false;
            match.unread=false;
            history.Save(match.source,rows,seen);
        }else if(cmd.StartsWith("toggle:")){
            string name=cmd.Substring(7);
            if(!Sources.Contains(name))return false;
            var next=new HashSet<string>(disabled);
            if(!next.Remove(name))next.Add(name);
            Directory.CreateDirectory(Path.GetDirectoryName(prefs));
            File.WriteAllLines(prefs,next.ToArray());
            generation++;
            disabled.Clear();disabled.UnionWith(next);
            attempts.Remove(name);successes.Remove(name);retries.Remove(name);checksBySource.Remove(name);
            if(name=="messenger"){watchingMessenger=false;lastMessengerSequence=0;messengerCollected=messengerDiscarded=messengerRepaired=0;}
            if(name=="instagram"){
                igStarted=Millis();igWatching=igEligible=igMatched=igAdded=igBackfilled=0;igAtCapacity=false;
            }
            if(inboxArchives.ContainsKey(name))inboxArchives[name].Clear();
            if(disabled.Contains(name)){
                history.Clear(name);imported.Remove(name);arrived.Remove(name);
                if(name=="line")lineArchive.Clear();
                try{cache.Clear(name);}
                catch(IOException){cacheError=true;}catch(UnauthorizedAccessException){cacheError=true;}
            }else history.Clear(name);
            rows.RemoveAll(x=>x.source==name);
            seen.RemoveWhere(k=>k.StartsWith(name+"-",StringComparison.Ordinal));
            lastVersion=-1;
        }else return false;
        return true;
    }
}
