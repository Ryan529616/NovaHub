using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed class InboxRow {
    public string id {get;set;}
    public string alt {get;set;}
    public string title {get;set;}
    public string preview {get;set;}
    public string withoutEmoji {get;set;}
    // The last message without its "You:", when the list says the owner wrote it.
    public string sent {get;set;}
    public bool unread {get;set;}
    // Still drawn as unread although the line shows a status, such as typing, instead of a message.
    public bool marked {get;set;}
    public string image {get;set;}
    public int count {get;set;}
    public bool business {get;set;}
    public bool group {get;set;}
    public bool incoming {get;set;}
    public string timestamp {get;set;}
    public int resolution {get;set;}
    public long eventAt {get;set;}
    public long sequence {get;set;}
    internal long receivedAt;
    internal bool observedRead;
    internal bool stableListPreview;
    internal long FirstSeenAt,PreviousStableAt;
    internal bool LiveChange;
    internal bool ScreenClock;
    internal string Avatar;
    internal bool IsGroup;
    internal string LineToken;
    internal bool PhotoAttempted;
    internal InstagramDelivery IgDelivery;
    internal bool Initial;
    // When this change came to light after a gap in the readings: the last look before it. Otherwise 0.
    internal long Since;
    // Since when the list has shown this preview as read, without a break. 0 while it is unread.
    internal long ReadSince;
    internal int above,below;
}
sealed class InboxPage {
    public string state {get;set;}
    public string viewer {get;set;}
    internal string ViewerKey;
    // Candidate local conversation keys only. No message text, account ID or send capability.
    internal readonly HashSet<string> ConfirmedInstagram=new HashSet<string>();
    internal int IgEligible;
    public string brand {get;set;}
    public List<InboxRow> rows {get;set;}
    public List<InboxRow> identities {get;set;}
    public List<InboxRow> messengerEvents {get;set;}
    public bool messengerWatching {get;set;}
    public int messengerDropped {get;set;}
    internal byte[] SiteIcon;
    internal string idleAnchor;
    internal static InboxPage Failed(string state){return new InboxPage{state=state};}
}

// at remains the receipt clock for deduplication, retention and activity.
// Recover only timestamps from the inbox row itself, never from message text.
static class InboxTime {
    static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    static readonly string[] Dates={"yyyy年M月d日","yyyy/M/d","M/d/yyyy"};
    // A legacy 'at' may be the import clock. Recover a Windows receipt
    // only from its original file-time key, never from an import date.
    internal static void Restore(SocialItem item){
        string key=item.windowsKey??item.key;
        if(item.windowsAt==0&&key!=null&&key.StartsWith(item.source+"-",StringComparison.Ordinal)){
            long fileTime;
            if(Int64.TryParse(key.Substring(key.LastIndexOf('-')+1),NumberStyles.None,Invariant,out fileTime)
               &&fileTime>116444736000000000L&&fileTime<=2650467743999999999L)
                item.windowsAt=(fileTime-116444736000000000L)/10000L;
        }
        if(item.nativeAt==0&&item.sourceAt>0&&!item.estimated&&!item.dayOnly&&item.sourceAt!=item.windowsAt)
            item.nativeAt=item.sourceAt;
        if(item.firstSeenAt==0&&item.key.StartsWith("inbox-"))item.firstSeenAt=item.at;
        if(item.nativeAt==0&&item.windowsAt==0&&!item.imported&&item.sourceAt==0&&item.firstSeenAt>0)item.observed=true;
        SelectClock(item);
    }
    static void SelectClock(SocialItem item){
        if(item.nativeAt>0||item.windowsAt>0){
            item.ageWindow=null;
            item.sourceAt=item.nativeAt>0?item.nativeAt:item.windowsAt;
            item.dayOnly=item.observed=item.estimated=false;
            if(item.nativeAt==0)item.resolution=0;
        }else if(item.observed&&item.firstSeenAt>0){
            item.sourceAt=item.firstSeenAt;item.estimated=true;item.dayOnly=false;
        }
    }
    internal static bool Merge(SocialItem dest,SocialItem incoming){
        long old=dest.sourceAt,first=dest.firstSeenAt,os=dest.windowsAt,native=dest.nativeAt;
        if(incoming.firstSeenAt>0&&((first==0&&os==0)||incoming.firstSeenAt<first))dest.firstSeenAt=incoming.firstSeenAt;
        if(os==0)dest.windowsAt=incoming.windowsAt;
        if(old==0&&incoming.sourceAt>0){
            dest.sourceAt=incoming.sourceAt;dest.dayOnly=incoming.dayOnly;
            dest.estimated=incoming.estimated;dest.resolution=incoming.resolution;
            dest.observed=incoming.observed;
        }
        if(native==0&&incoming.nativeAt>0){dest.nativeAt=incoming.nativeAt;dest.resolution=incoming.resolution;dest.screenClock=incoming.screenClock;}
        SelectClock(dest);
        return old!=dest.sourceAt||first!=dest.firstSeenAt||os!=dest.windowsAt||native!=dest.nativeAt;
    }
    internal static void ObserveArrival(InboxRow row,SocialItem item){
        item.firstSeenAt=row.FirstSeenAt>0?row.FirstSeenAt:item.at;
        if(item.nativeAt>0||item.windowsAt>0||(!row.LiveChange&&item.imported))return;
        if(item.dayOnly&&DateTimeOffset.FromUnixTimeMilliseconds(item.sourceAt).LocalDateTime.Date!=
            DateTimeOffset.FromUnixTimeMilliseconds(item.firstSeenAt).LocalDateTime.Date)return;
        if(item.estimated&&row.timestamp!="ago:0")return;
        item.observed=true;item.resolution=0;SelectClock(item);
    }
    internal static bool Stamp(string source,InboxRow row,SocialItem item,long observed){
        if(item.sourceAt!=0||String.IsNullOrEmpty(row.timestamp)||row.timestamp.Length>48)return false;
        long stamp;
        if(source=="line"){
            var today=DateTimeOffset.FromUnixTimeMilliseconds(observed).LocalDateTime.Date;
            DateTime date;
            string text=row.timestamp;
            var clock=Regex.Match(text,@"^(?:(上午|下午|AM|PM)\s*)?([0-9]{1,2}):([0-5][0-9])(?:\s*(AM|PM))?$",RegexOptions.IgnoreCase);
            if(clock.Success){
                int hour=Int32.Parse(clock.Groups[2].Value,Invariant);
                if(clock.Groups[1].Success&&clock.Groups[4].Success)return false;
                string meridiem=(clock.Groups[1].Value+clock.Groups[4].Value).ToUpperInvariant();
                if(meridiem.Length>0){
                    if(hour<1||hour>12)return false;
                    hour=hour%12+(meridiem=="下午"||meridiem=="PM"?12:0);
                }else if(hour>23)return false;
                date=today.AddHours(hour).AddMinutes(Int32.Parse(clock.Groups[3].Value,Invariant));
                if(TimeZoneInfo.Local.IsInvalidTime(date)||TimeZoneInfo.Local.IsAmbiguousTime(date))return false;
                stamp=new DateTimeOffset(date).ToUnixTimeMilliseconds();
                if(stamp<=0||stamp>observed||stamp>item.at)return false;
                item.sourceAt=stamp;item.nativeAt=stamp;item.resolution=60;item.screenClock=row.ScreenClock;
                return true;
            }
            if(Regex.IsMatch(text,@"^(週|星期)[一二三四五六日]$")){
                if(DateTimeOffset.FromUnixTimeMilliseconds(item.at).LocalDateTime.Date!=today)return false;
                int days=((int)today.DayOfWeek-"日一二三四五六".IndexOf(text[text.Length-1])+7)%7;
                if(days==0)return false;
                text=today.AddDays(-days).ToString("yyyy/M/d",Invariant);
            }
            if(Regex.IsMatch(text,@"^\d{1,2}/\d{1,2}$")){
                var limit=DateTimeOffset.FromUnixTimeMilliseconds(item.at).LocalDateTime.Date;
                if(!DateTime.TryParseExact(limit.Year+"/"+text,"yyyy/M/d",Invariant,DateTimeStyles.None,out date))return false;
                if(date>limit&&!DateTime.TryParseExact((limit.Year-1)+"/"+text,"yyyy/M/d",Invariant,DateTimeStyles.None,out date))return false;
                text=date.ToString("yyyy/M/d",Invariant);
            }
            if(!DateTime.TryParseExact(text,Dates,Invariant,DateTimeStyles.None,out date)){
                // Relative labels are safe only while importing the current day's snapshot.
                if(DateTimeOffset.FromUnixTimeMilliseconds(item.at).LocalDateTime.Date!=today)return false;
                if(text=="今天"||text=="Today")date=today;
                else if(text=="昨天"||text=="Yesterday")date=today.AddDays(-1);
                else return false;
            }
            if(date>today||date>DateTimeOffset.FromUnixTimeMilliseconds(item.at).LocalDateTime.Date||date.Year<1971)return false;
            if(!item.imported&&date==today)return false;
            stamp=new DateTimeOffset(date).ToUnixTimeMilliseconds();
            item.dayOnly=true;item.resolution=86400;
        }else if(row.timestamp.StartsWith("ago:",StringComparison.Ordinal)){
            int seconds;
            if(!Int32.TryParse(row.timestamp.Substring(4),NumberStyles.None,Invariant,out seconds)||seconds>20*366*86400)return false;
            if(!item.imported&&seconds<60)return false;
            stamp=observed-1000L*seconds;
            if(stamp<=0||stamp>item.at+60000L)return false;
            stamp=Math.Min(item.at,stamp);
            item.estimated=true;
            item.resolution=row.resolution>0&&row.resolution<=31536000?row.resolution:0;
        }else{
            DateTimeOffset date;
            if(!Regex.IsMatch(row.timestamp,@"^\d{4}-\d{2}-\d{2}T\d\d:\d\d(?::\d\d(?:\.\d{1,7})?)?(?:Z|[+-]\d\d:\d\d)$")||
               !DateTimeOffset.TryParse(row.timestamp,Invariant,DateTimeStyles.None,out date))return false;
            stamp=date.ToUnixTimeMilliseconds();
            if(stamp<=0||stamp>item.at)return false;
            item.nativeAt=stamp;
        }
        item.sourceAt=stamp;
        return true;
    }
}

// Confirm changes in two consecutive snapshots. The first stable unread
// snapshot is a silent import, not an arrival or a request to mark as read.
sealed class InboxChanges {
    // Keep only comparison values for list entries, never a second store of previews.
    struct Seen {public bool unread,confirmedRead,reported;public int count;public long at;public string fingerprint,incoming;}
    HashSet<string> presentLast=new HashSet<string>();
    readonly Dictionary<string,Seen> previous=new Dictionary<string,Seen>();
    readonly Dictionary<string,string> pending=new Dictionary<string,string>();
    struct First {public string body,clock;public long time,since,readAt;public int unreadCount;public bool live;}
    Dictionary<string,First> markers=new Dictionary<string,First>();
    internal long lastPoll;
    string owner;
    readonly string salt=Guid.NewGuid().ToString("N");
    string Fingerprint(SHA256 digest,string text){
        return Convert.ToBase64String(digest.ComputeHash(Encoding.UTF8.GetBytes(salt+text)));
    }
    int samples;
    internal Func<InboxRow,bool> PhotoCandidates(){
        // Snapshot on the UI thread. The LINE reader runs on a worker and
        // must not observe mutations from a simultaneous source toggle.
        var copy=new Dictionary<string,string>(pending);
        return r=>{
            if(!r.unread||copy.Count==0)return false;
            using(var digest=SHA256.Create()){
                string signature;
                return copy.TryGetValue(Fingerprint(digest,r.id),out signature)
                    &&signature==Fingerprint(digest,r.preview+"\n"+r.count);
            }
        };
    }
    public void Clear(){previous.Clear();pending.Clear();presentLast.Clear();markers.Clear();samples=0;lastPoll=0;owner=null;}
    // The memory outlives the page, so it has to notice on its own that somebody else signed in.
    internal void For(string viewer){
        if(viewer==null)return;
        if(owner!=null&&owner!=viewer)Clear();
        owner=viewer;
    }
    internal void ConfirmMessenger(InboxRow r,long at){
        using(var digest=SHA256.Create()){
            string id=Fingerprint(digest,r.id);
            pending.Remove(id);
            previous[id]=new Seen{unread=true,count=r.count,at=at,fingerprint=Fingerprint(digest,r.preview+"\n"+r.count)};
        }
    }
    internal List<InboxRow> Observe(List<InboxRow> rows,Action<InboxRow> stableRead=null,Action<InboxRow> latestRead=null,
            Action<InboxRow> stableUnread=null,long observed=0){
        if(observed==0)observed=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var result=new List<InboxRow>();
        var unique=rows.GroupBy(x=>x.id).Where(g=>g.Count()==1).Select(g=>g.First()).ToList();
        if(previous.Count>4096)Clear();
        var clocks=new Dictionary<string,First>();
        using(var digest=SHA256.Create()){
        var present=new HashSet<string>();
        var ids=unique.Select(r=>Fingerprint(digest,r.id)).ToList();
        int overlap=ids.FindLastIndex(previous.ContainsKey);
        bool gap=lastPoll>0&&(observed<lastPoll||observed-lastPoll>15000),above=true;
        // After a gap, a list with nothing in common is not a continuation. Import it like a first one.
        if(gap&&overlap<0&&previous.Count>0&&ids.Count>0){Clear();gap=false;}
        for(int n=0;n<unique.Count;n++){
            Seen before;
            var r=unique[n];
            string id=ids[n];
            present.Add(id);
            bool known=previous.TryGetValue(id,out before);
            string signature=Fingerprint(digest,r.preview+"\n"+r.count);
            string body=Fingerprint(digest,r.preview);
            string clock=String.IsNullOrEmpty(r.timestamp)?null:Fingerprint(digest,signature+"\n"+r.title+"\n"+r.timestamp);
            First first;
            bool continuous=markers.TryGetValue(id,out first)&&lastPoll>0&&observed>=lastPoll&&observed-lastPoll<=15000;
            bool stable=continuous&&first.clock!=null&&clock==first.clock;
            // Consecutive stickers or repeated short replies can have identical
            // previews. A growing native count starts another observation.
            bool increment=continuous&&r.unread&&first.unreadCount>0&&r.count>first.unreadCount;
            if(!continuous||first.body!=body||increment){
                long since=!gap?0:first.body==body&&first.since>0?first.since:Math.Min(lastPoll,observed);
                first=new First{body=body,time=observed,since=since,live=continuous&&known&&samples>=2};
            }
            first.unreadCount=r.unread?r.count:0;
            r.ReadSince=first.readAt=r.unread||r.marked?0:first.readAt>0?first.readAt:observed;
            first.clock=clock;clocks[id]=first;
            r.FirstSeenAt=first.time;r.LiveChange=first.live;
            if(stable&&r.unread&&stableUnread!=null)stableUnread(r);
            string waiting;
            bool fresh=r.unread&&(!known||!before.unread||r.count!=before.count||signature!=before.fingerprint);
            if(known&&!fresh)above=false;
            if(fresh){
                if(pending.TryGetValue(id,out waiting)&&waiting==signature){
                    // Several chats can write during a gap. All of them stand above the first unchanged one.
                    r.Initial=samples<2||(!known&&n>0&&!(first.since>0&&above&&n<overlap));
                    r.PreviousStableAt=known?before.at:0;
                    r.Since=first.since;
                    result.Add(r);
                }
                else{pending[id]=signature;continue;}
            }
            bool read=!r.unread&&known&&!before.unread;
            r.stableListPreview=read&&stable&&presentLast.Contains(id);
            if(read&&!before.confirmedRead&&stableRead!=null)stableRead(r);
            // Reading the inbox on another device never creates a new alert.
            // A stable attributed preview can seed the recent list even if
            // the native app never showed an unread badge on this computer.
            string incoming=null;bool reported=false;
            if(!r.unread&&r.incoming&&!r.IsGroup&&!r.group&&!r.business&&!String.IsNullOrEmpty(r.timestamp)){
                incoming=Fingerprint(digest,r.title+"\n"+r.preview+"\n"+r.timestamp);
                if(read&&before.incoming==incoming&&presentLast.Contains(id)&&latestRead!=null){
                    if(!before.reported)latestRead(r);
                    reported=true;
                }
            }
            pending.Remove(id);
            first.since=0;clocks[id]=first;
            previous[id]=new Seen{unread=r.unread,confirmedRead=read,fingerprint=signature,count=r.count,incoming=incoming,reported=reported,at=observed};
        }
        foreach(var id in pending.Keys.Where(x=>!present.Contains(x)).ToArray())pending.Remove(id);
        presentLast=present;
        markers=clocks;lastPoll=observed;
        }
        samples++;
        return result;
    }
}

sealed class MetaInbox : IDisposable {
    readonly string site,home,folder;
    CoreWebView2Controller controller;
    string blocked;
    bool disposed;
    int blanks;
    byte[] siteIcon;
    DateTime nextIcon;
    internal MetaInbox(string name){
        site=name;
        home=name=="instagram"?"https://www.instagram.com/direct/inbox/":
            name=="threads"?"https://www.threads.com/messages":"https://www.facebook.com/messages/";
        folder=AppHome.Profile(name);
    }
    internal bool Allowed(string url){
        return !String.IsNullOrEmpty(url)&&(url.TrimEnd('/')==home.TrimEnd('/')||
            site=="threads"&&url.TrimEnd('/')=="https://www.threads.net/messages");
    }
    async Task Start(IntPtr handle){
        if(!Directory.Exists(Path.Combine(folder,"EBWebView","Default"))){blocked="login";return;}
        var env=await CoreWebView2Environment.CreateAsync(null,folder);
        if(disposed)return;
        var ctrl=await env.CreateCoreWebView2ControllerAsync(handle);
        if(disposed){ctrl.Close();return;}
        controller=ctrl;
        ctrl.IsVisible=false;
        // Keep the inbox in its verified layout on a DPI-aware desktop.
        // Raw pixels at 125% scaling collapse Instagram's list into icons.
        ctrl.BoundsMode=CoreWebView2BoundsMode.UseRasterizationScale;
        ctrl.Bounds=new Rectangle(0,0,site=="messenger"?505:1220,800);
        var w=ctrl.CoreWebView2;
        w.IsMuted=true;
        var s=w.Settings;
        s.AreHostObjectsAllowed=false;s.IsWebMessageEnabled=false;s.AreDevToolsEnabled=false;
        s.IsGeneralAutofillEnabled=false;s.IsPasswordAutosaveEnabled=false;s.AreDefaultScriptDialogsEnabled=false;
        w.NavigationStarting+=(o,e)=>{
            if(!Allowed(e.Uri)){
                e.Cancel=true;
                blocked=e.Uri.Contains("login")?"login":"route";
            }
        };
        w.SourceChanged+=(o,e)=>{if(!Allowed(w.Source)&&w.Source!="about:blank"){blocked="route";w.Stop();}};
        w.PermissionRequested+=(o,e)=>{e.State=CoreWebView2PermissionState.Deny;e.SavesInProfile=false;blocked="prompt";};
        w.LaunchingExternalUriScheme+=(o,e)=>e.Cancel=true;
        w.NewWindowRequested+=(o,e)=>e.Handled=true;
        w.DownloadStarting+=(o,e)=>e.Cancel=true;
        w.NotificationReceived+=(o,e)=>e.Handled=true;
        w.Navigate(home);
    }
    string igReader;
    internal async Task<InboxPage> Read(IntPtr handle,string script,SocialNotifications target=null){
        if(disposed||blocked!=null)return InboxPage.Failed(blocked??"paused");
        if(controller==null)await Start(handle);
        if(disposed||blocked!=null)return InboxPage.Failed(blocked??"paused");
        var w=controller.CoreWebView2;
        if(controller.IsVisible||!Allowed(w.Source))return InboxPage.Failed("starting");
        string raw=await w.ExecuteScriptAsync(script);
        if(disposed||blocked!=null||!Allowed(w.Source)||controller.IsVisible)return InboxPage.Failed(blocked??"route");
        var data=new JavaScriptSerializer{MaxJsonLength=900000}.Deserialize<InboxPage>(raw);
        if(data==null||data.state!="ready"){
            string state=data==null?"empty":data.state;
            if(state=="login"||state=="prompt"||state=="route")blocked=state;
            return InboxPage.Failed(++blanks<5&&state=="empty"?"starting":state);
        }
        blanks=0;
        data.ViewerKey=NotificationHistory.Viewer(site,data.viewer);
        if(site=="instagram"&&target!=null&&data.rows!=null){
            try{
                var query=target.InstagramQuery(data,data.viewer,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if(query!=null&&!controller.IsVisible&&Allowed(w.Source)){
                    if(igReader==null)igReader=SocialNotifications.InstagramScript();
                    var extra=await w.ExecuteScriptAsync(igReader+"("+query+")");
                    if(disposed||blocked!=null||!Allowed(w.Source)||controller.IsVisible)return InboxPage.Failed(blocked??"route");
                    SocialNotifications.BindInstagram(data,extra);
                }
            }catch(Exception){ /* Keep ordinary list notifications on layout or transport changes. */ }
        }
        data.viewer=null;
        if(site=="instagram"&&siteIcon==null&&data.brand!=null&&data.brand.Length<=24000)
            siteIcon=InstagramPhotos.Sample(data.brand);
        data.brand=null;
        if(site=="instagram"&&siteIcon==null&&DateTime.UtcNow>=nextIcon){
            nextIcon=DateTime.UtcNow.AddSeconds(15);
            try{
                using(var stream=await w.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)){
                    if(stream!=null){
                        using(var copy=new MemoryStream()){
                            stream.CopyTo(copy);
                            if(copy.Length>0&&copy.Length<1048576){
                                copy.Position=0;
                                siteIcon=InstagramPhotos.Sample(copy);
                            }
                        }
                    }
                }
            }catch(Exception){ /* A missing favicon must not stop the inbox. */ }
        }
        data.SiteIcon=siteIcon;
        foreach(var row in data.rows){
            if(!String.IsNullOrEmpty(row.image)&&row.image.Length<=24000&&Regex.IsMatch(row.image,@"\Adata:image/jpeg;base64,[A-Za-z0-9+/]+={0,2}\z"))row.Avatar=row.image;
            row.image=null;
        }
        if(disposed||blocked!=null||!Allowed(w.Source))return InboxPage.Failed(blocked??"route");
        return data;
    }
    public void Dispose(){
        disposed=true;
        if(controller!=null){try{controller.Close();}catch(Exception){}controller=null;}
    }
}

// One state machine per source. Only a successful list read resets failures.
sealed class InboxRecovery {
    readonly bool desktopList;
    internal InboxRecovery(bool desktop=false){desktopList=desktop;}
    int failures,starting;
    internal int Epoch {get;private set;}
    internal long RetryAt {get;private set;}
    internal bool Blocked {get;private set;}
    // A backwards wall-clock adjustment must not freeze a queue. No wait is longer than its own limit.
    internal static bool Reached(long now,long at,long longest){return now>=at||at-now>longest;}
    internal bool Due(long now){return !Blocked&&Reached(now,RetryAt,60000);}
    internal void Reset(){Epoch++;failures=starting=0;Blocked=false;RetryAt=0;}
    internal string Result(string state,long now){
        if(state=="starting"&&++starting>=8)state="error";
        if(state!="starting")starting=0;
        RetryAt=0;
        if(state=="ready")failures=0;
        // LINE can briefly expose a popup instead of the main chat list.
        // It is safe to re-inspect that list later. Browser navigation away
        // from an approved inbox, login and account changes still require action.
        if(state=="login"||state=="account"||state=="prompt"||state=="route"&&!desktopList||state=="signingIn")Blocked=true;
        if(state=="error"||state=="timeout"||state=="offline"||state=="empty"||
           desktopList&&(state=="route"||state=="closed"||state=="search")){
            RetryAt=now+Math.Min(60000,3000<<failures);
            failures=Math.Min(5,failures+1);
        }
        return state;
    }
    internal static async Task<InboxPage> Bounded(Task<InboxPage> read,int milliseconds){
        using(var cancel=new CancellationTokenSource()){
            if(await Task.WhenAny(read,Task.Delay(milliseconds,cancel.Token))==read){
                cancel.Cancel();
                return await read;
            }
        }
        ObserveLate(read);
        throw new TimeoutException();
    }
    static async void ObserveLate(Task<InboxPage> read){try{await read;}catch(Exception){}}
}

sealed class InboxSources : IDisposable {
    readonly SocialNotifications feed;
    readonly Action<bool> emit;
    readonly string script;
    readonly Form sink;
    readonly Dictionary<string,MetaInbox> pages=new Dictionary<string,MetaInbox>();
    readonly HashSet<string> inProgress=new HashSet<string>();
    readonly Dictionary<string,InboxRecovery> recovery=SocialNotifications.Sources.ToDictionary(s=>s,s=>new InboxRecovery(s=="line"));
    // What each list last showed. It outlives the page that read it: after a failed read or an official chat the
    // comparison goes on, so what came in meanwhile is still new. Only another account or a new consent clears it.
    internal readonly Dictionary<string,InboxChanges> seen=SocialNotifications.Sources.ToDictionary(s=>s,s=>new InboxChanges());
    LineClockReader lineClocks=new LineClockReader();
    volatile bool disposed;
    volatile int stopVersion;
    readonly HashSet<string> held=new HashSet<string>();
    readonly HashSet<string> relayBusy=new HashSet<string>();
    Task<LineAvatarSweep.Result> scanning;
    Task<InboxPage> lineRead;
    internal InboxSources(SocialNotifications target,Action<bool> output){
        feed=target;emit=output;
        using(var res=typeof(InboxSources).Assembly.GetManifestResourceStream("hub-inbox.js"))
        using(var reader=new StreamReader(res))script=reader.ReadToEnd();
        sink=new Form{ShowInTaskbar=false};
        var unused=sink.Handle;
    }
    void ClosePage(string name){
        MetaInbox p;
        if(pages.TryGetValue(name,out p)){pages.Remove(name);p.Dispose();}
    }
    internal void Reset(string name,bool sameAccount=false){
        recovery[name].Reset();
        ClosePage(name);
        if(!sameAccount)seen[name].Clear();
        if(name=="line"){stopVersion++;lineClocks=new LineClockReader();}
        feed.ResetSource(name);
    }
    // The sign-in window and the hidden inbox share one browser folder. Only one of them has it open.
    internal void Hold(string source,bool on,bool review=false){
        if(on)held.Add(source);else held.Remove(source);
        Reset(source,review);
        if(on)feed.Accept(source,InboxPage.Failed(review?"review":"signingIn"),seen[source],emit);
    }
    // The official chat is out of sight and cannot be closed yet. The source stays unread until it is.
    internal void Pause(string source,bool on){
        if(held.Contains(source))feed.Accept(source,InboxPage.Failed(on?"paused":"review"),seen[source],emit);
    }
    internal void Poll(){
        foreach(var source in SocialNotifications.Sources){
            if(held.Contains(source))continue;
            if(source!="line"&&!disposed&&feed.Enabled(source)){
                if(AppHome.Profiles.InUse(source)){
                    if(relayBusy.Add(source)){
                        Reset(source);
                        feed.Accept(source,InboxPage.Failed("signingIn"),seen[source],emit);
                    }
                    continue;
                }
                if(relayBusy.Remove(source))Reset(source);
            }
            if(disposed||!feed.Enabled(source)||!recovery[source].Due(Now())||!inProgress.Add(source))continue;
            Read(source);
        }
    }
    static long Now(){return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}
    internal void Record(string name,InboxPage page){
        var policy=recovery[name];
        var changes=seen[name];
        if(feed.Unconfirmed(name,page))page=InboxPage.Failed("starting");
        page.state=policy.Result(page.state,Now());
        if(policy.Blocked||policy.RetryAt>0)ClosePage(name);
        if(page.state=="login"||page.state=="account")changes.Clear();
        else if(page.state=="ready")changes.For(page.ViewerKey);
        feed.Retry(name,policy.RetryAt);
        feed.Accept(name,page,changes,emit);
        // The account check runs in Accept, after a successful browser read.
        if(feed.AccountMismatch(name)){policy.Result("account",Now());ClosePage(name);}
    }
    async void Read(string name){
        int version=feed.Version;
        int epoch=recovery[name].Epoch;
        try{
            if(sink.Visible)throw new InvalidOperationException();
            InboxPage page;
            if(name=="line"){
                var pending=seen[name].PhotoCandidates();
                var waiting=feed.WaitingLinePhotos();
                var warm=feed.LinePhotos.Warmup();
                var allowed=feed.LineAllowed();
                var clocks=lineClocks;
                // Never pile up UI Automation workers behind a nonresponsive
                // LINE window. A late page cannot become a fresh observation.
                if(lineRead!=null&&!lineRead.IsCompleted)throw new TimeoutException();
                lineRead=Task.Run(()=>LineInbox.Read(r=>(pending(r)||waiting(r)||warm(r))&&allowed(r),true,clocks));
                page=await InboxRecovery.Bounded(lineRead,20000);
                lineRead=null;
            }else{
                MetaInbox view;
                if(!pages.TryGetValue(name,out view))pages[name]=view=new MetaInbox(name);
                page=await InboxRecovery.Bounded(view.Read(sink.Handle,script,feed),20000);
                if(!pages.ContainsKey(name)||pages[name]!=view)return;
            }
            if(disposed||version!=feed.Version||epoch!=recovery[name].Epoch||!feed.Enabled(name))return;
            Record(name,page);
            if(name=="line"){
                // Advance only on fresh list samples. Neither the directory
                // lookup nor the read blocks the normal three-second poll.
                long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if(feed.SyncLine(page,now))emit(false);
                if(feed.CalibrateLine(page,now))emit(false);
                await RefreshLine(page,version);
            }
        }catch(Exception error){
            if(!disposed&&epoch==recovery[name].Epoch){
                ClosePage(name);
                if(name=="line")lineClocks=new LineClockReader();
                if(version==feed.Version&&feed.Enabled(name))Record(name,InboxPage.Failed(error is TimeoutException?"timeout":"error"));
            }
        }finally{inProgress.Remove(name);}
    }
    internal void CancelScan(){stopVersion++;}
    async Task RefreshLine(InboxPage page,int version){
        var plan=feed.lineRefresh;
        bool full;
        if(!plan.Due(page.idleAnchor,DateTime.UtcNow,out full))return;
        var resume=plan.Pending;
        var targets=resume==null?feed.LineTargets(page,full):new HashSet<string>();
        if(targets.Count==0&&resume==null)return;
        int token=stopVersion;
        plan.Start(full);
        emit(false);
        scanning=Task.Run(()=>LineAvatarSweep.Scan(page.idleAnchor,targets,()=>disposed||token!=stopVersion,resume));
        LineAvatarSweep.Result result;
        try{result=await scanning;}finally{scanning=null;}
        if(disposed)return;
        if(token!=stopVersion||version!=feed.Version||!feed.Enabled("line")){plan.Reset();return;}
        int updates=result.Valid?feed.UpdateLinePictures(result.pictures.Values):0;
        plan.Finish(result,updates,DateTime.UtcNow);
        emit(false);
    }
    public void Dispose(){
        disposed=true;
        // The worker uses only native calls, never the UI synchronization
        // context. Its finally block gets to return the list before exit.
        if(scanning!=null)scanning.GetAwaiter().GetResult();
        foreach(var page in pages.Values)page.Dispose();
        pages.Clear();sink.Dispose();
    }
}
