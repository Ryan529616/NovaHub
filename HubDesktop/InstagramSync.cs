using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Transport objects live for one inbox poll. Raw thread and message IDs
// never go to the owner UI, diagnostics, or the encrypted archive.
sealed class InstagramEdge {
    public string uid {get;set;}
    public string text {get;set;}
    public long at {get;set;}
    public bool latest {get;set;}
}
sealed class InstagramDelivery {
    public string key {get;set;}
    public string fbid {get;set;}
    public long at {get;set;}
    public bool muted {get;set;}
    public List<InstagramEdge> entries {get;set;}
    public List<InstagramEdge> sent {get;set;}
}

sealed partial class SocialNotifications {
    long igStarted=Millis();
    HashSet<string> confirmedInstagram=new HashSet<string>();
    // Read-only identity pilot. Revoke on each failed, paused or ambiguous sample.
    bool ObserveInstagramIdentity(InboxPage page){
        var next=InstagramReady(page)&&igAccount=="matched"
            ?new HashSet<string>(page.ConfirmedInstagram):new HashSet<string>();
        bool changed=!confirmedInstagram.SetEquals(next);
        confirmedInstagram=next;
        return changed;
    }
    int igEligible,igWatching,igBackfilled,igMatched,igAdded;
    bool igAtCapacity;
    static readonly Regex EdgeId=new Regex(@"\A[!-~]{4,256}\z",RegexOptions.CultureInvariant);
    internal static string InstagramScript(){
        using(var file=typeof(SocialNotifications).Assembly.GetManifestResourceStream("hub-instagram.js"))
        using(var reader=new StreamReader(file))return reader.ReadToEnd();
    }
    internal object InstagramStatus(){
        return new {enabled=Enabled("instagram")&&!history.InstagramPaused,eligible=igEligible,watching=igWatching,
            confirmed=confirmedInstagram.Count,backfilled=igBackfilled,matched=igMatched,added=igAdded,atCapacity=igAtCapacity&&rows.Count(x=>x.source=="instagram")>=NotificationHistory.Limit,
            retained=rows.Count(i=>i.source=="instagram"&&i.igId!=null)};
    }
    bool InstagramReady(InboxPage page){
        if(!Enabled("instagram")||history.Error||history.InstagramPaused||page.state!="ready"||
           page.ViewerKey==null||page.rows==null)return false;
        var owners=rows.Where(x=>x.source=="instagram"&&x.igRoute&&x.igRecipient!=null)
            .Select(x=>x.igRecipient).Distinct().Take(2).ToList();
        return owners.Count==1&&owners[0]==page.ViewerKey;
    }
    bool IgPersonal(InboxRow r,string thread,string viewer){
        if(r.group||r.IsGroup||r.business||String.IsNullOrWhiteSpace(r.title)||PlatformLabel("instagram",r.title)||
           NotificationRules.Reason(r.title,r.preview,false,false)!=null||history.InstagramGroup(thread)||
           history.Choice("instagram",thread)=="ignore")return false;
        return !rows.Any(i=>i.source=="instagram"&&i.threadKey==thread&&
            (i.ignored!=null||i.group||i.business||i.igRecipient!=null&&i.igRecipient!=viewer));
    }
    // Approve BOTH aliases before reading any body. Skip collisions instead of
    // matching by name. Only pre-existing notified conversations get history.
    internal string InstagramQuery(InboxPage page,string viewer,long now){
        page.ConfirmedInstagram.Clear();
        if(!InstagramReady(page)||NotificationHistory.InstagramAccount(viewer)!=page.ViewerKey)return null;
        var uses=page.rows.Concat(page.identities??new List<InboxRow>())
            .SelectMany(r=>new[]{r.id,r.alt}.Where(InstagramThread).Distinct()).ToLookup(x=>x);
        var requests=new List<object>();
        foreach(var r in page.rows){
            if(!InstagramThread(r.id)||!InstagramThread(r.alt)||r.id==r.alt||uses[r.id].Count()!=1||uses[r.alt].Count()!=1)continue;
            var one=NotificationHistory.Key(r);
            var two=NotificationHistory.Key(new InboxRow{id=r.alt});
            if(!IgPersonal(r,one,page.ViewerKey)||!IgPersonal(r,two,page.ViewerKey))continue;
            var known=rows.Where(i=>i.source=="instagram"&&(i.threadKey==one||i.threadKey==two)).ToList();
            if(known.Where(i=>i.igRoute).Select(i=>i.threadKey).Distinct().Count()>1)continue;
            if(!r.unread&&known.Count==0)continue;
            foreach(var receipt in known.Where(i=>i.igRoute&&i.igRecipient==page.ViewerKey))
                page.ConfirmedInstagram.Add(receipt.threadKey);
            long since=Math.Max(now-86400000L,history.InstagramSince);
            if(!known.Any(i=>!i.listOnly&&i.at<=igStarted))since=Math.Max(since,igStarted);
            requests.Add(new {key=r.alt.Substring(10),fbid=r.id.Substring(10),since});
        }
        page.IgEligible=requests.Count;
        return requests.Count==0?null:new JavaScriptSerializer().Serialize(new {viewer,rows=requests});
    }
    internal static void BindInstagram(InboxPage page,string raw){
        if(String.IsNullOrEmpty(raw)||raw.Length>2097152)return;
        var deliveries=new JavaScriptSerializer{MaxJsonLength=2097152}.Deserialize<List<InstagramDelivery>>(raw);
        if(deliveries==null||deliveries.Count>page.IgEligible)return;
        var groups=deliveries.Where(d=>d!=null&&d.key!=null&&d.fbid!=null&&d.entries!=null&&d.entries.Count<=64&&
                (d.sent==null||d.sent.Count<=64))
            .ToLookup(d=>d.key);
        foreach(var r in page.rows){
            if(!InstagramThread(r.alt)||!InstagramThread(r.id))continue;
            var choice=groups[r.alt.Substring(10)];
            if(choice.Count()!=1)continue;
            var d=choice.First();
            if(d.fbid==r.id.Substring(10))r.IgDelivery=d;
        }
    }
    static bool SameInstagramText(SocialItem item,string preview){
        return item.preview==preview||item.preview!=null&&item.preview.Length>16&&
            item.preview.EndsWith("…",StringComparison.Ordinal)&&preview.StartsWith(item.preview.Substring(0,item.preview.Length-1),StringComparison.Ordinal);
    }
    static bool CoversPreview(InboxRow r,InstagramDelivery d,long now){
        var check=new SocialItem{at=now+5000};
        if(InboxTime.Stamp("instagram",r,check,now)&&check.nativeAt>0)return check.nativeAt==d.at;
        // Relative labels can lag the last activity by a minute. A count
        // is a status for this same inbox row, not an additional message.
        return d.entries.Any(e=>e!=null&&e.latest&&e.at==d.at&&
            (InstagramDigest.IsMatch(r.preview??"")||Plain(e.text,150)==Plain(r.preview,150)));
    }
    // Reconcile by stable ID, then a precise platform timestamp or a routed
    // Windows receipt. One receipt can account for at most one message.
    bool CollectInstagram(InboxPage page,long now,HashSet<InboxRow> covered,ref bool pop){
        bool dirty=false;
        if(igAccount!="matched"||!InstagramReady(page))return false;
        foreach(var r in page.rows){
            var d=r.IgDelivery;
            if(d==null||d.at>now+5000||d.at<now-86400000L||d.entries==null||d.entries.Count>64||
               r.id!="/direct/t/"+d.key&&r.id!="/direct/t/"+d.fbid)continue;
            var thread=NotificationHistory.Key(r);
            if(!IgPersonal(r,thread,page.ViewerKey))continue;
            var run=rows.Where(i=>i.source=="instagram"&&i.threadKey==thread).ToList();
            bool historical=run.Any(i=>!i.listOnly&&i.at<=igStarted);
            bool matches=CoversPreview(r,d,now);
            foreach(var e in d.entries.Where(e=>e!=null&&e.uid!=null&&EdgeId.IsMatch(e.uid))
                    .GroupBy(e=>e.uid).Where(g=>g.Count()==1).Select(g=>g.First()).Reverse()){
                if(e.at<now-86400000L||e.at<history.InstagramSince||e.at>d.at||e.at>now+5000||
                   !historical&&e.at<=igStarted||String.IsNullOrWhiteSpace(e.text)||e.text.Length>4096||
                   NotificationRules.Reason(r.title,e.text,false,false)!=null)continue;
                var id=NotificationHistory.InstagramMessage(page.ViewerKey,thread,e.uid);
                bool head=e.latest&&e.at==d.at&&matches;
                if(run.Any(x=>x.igRecipient==page.ViewerKey&&x.trail!=null&&x.trail.Any(m=>!m.mine&&m.id==id))){
                    if(head)covered.Add(r);
                    continue;
                }
                var known=run.FirstOrDefault(x=>x.igId==id);
                if(known!=null){
                    if(head)covered.Add(r);
                    // A verified edit updates the same row, never a new delivery.
                    if(known.nativeAt==e.at&&known.igBody!=e.text){
                        known.igBody=e.text;known.preview=Plain(e.text,150);dirty=true;
                    }
                    continue;
                }
                var preview=Plain(e.text,150);
                var available=run.Where(x=>x.igId==null&&x.ignored==null).ToList();
                var prior=available.Where(x=>x.nativeAt==e.at&&SameInstagramText(x,preview))
                    .OrderBy(x=>x.listOnly).FirstOrDefault()??
                    available.Where(x=>x.igRoute&&x.windowsAt>0&&Math.Abs(x.windowsAt-e.at)<=30000&&SameInstagramText(x,preview))
                    .OrderBy(x=>Math.Abs(x.windowsAt-e.at)).FirstOrDefault()??
                    available.FirstOrDefault(x=>x.nativeAt==e.at&&InstagramSummary(x)>0) ??
                    available.Where(x=>x.nativeAt==0&&x.windowsAt==0&&SameInstagramText(x,preview)&&Math.Abs(MessageTime(x)-e.at)<=10000)
                    .OrderBy(x=>Math.Abs(MessageTime(x)-e.at)).FirstOrDefault();
                if(prior==null&&e.at>igStarted&&!r.unread&&now-e.at<8000)continue;
                if(prior==null&&e.at<=igStarted&&rows.Count(x=>x.source=="instagram")>=NotificationHistory.Limit){igAtCapacity=true;continue;}
                bool live=prior==null&&e.at>igStarted&&r.unread;
                var item=prior??new SocialItem{key="inbox-"+Guid.NewGuid().ToString("N"),source="instagram",
                    title=Plain(r.title,80),threadKey=thread,igRecipient=page.ViewerKey,
                    at=e.at,firstSeenAt=now,unread=live,imported=!live};
                bool missing=prior==null||InstagramSummary(item)>0||item.preview!=preview;
                item.igId=id;item.igBody=e.text;item.preview=preview;item.igSummaryCount=0;
                item.nativeAt=item.sourceAt=e.at;item.dayOnly=item.estimated=item.observed=item.listOnly=false;
                item.resolution=0;
                if(item.avatar==null&&r.Avatar!=null&&!instagram.IsLogo(InstagramPhotos.Sample(r.Avatar))){
                    item.avatar=r.Avatar;item.avatarKind=PhotoKind("instagram",r);
                }
                NotificationRules.Classify(item,history);
                if(prior==null){
                    rows.Add(item);run.Add(item);
                    if(live){
                        igAdded++;history.Received("instagram",e.at);
                        history.ApplyChoice(item,page.ViewerKey);
                        if(!d.muted&&!item.muted&&item.ignored==null){
                            arrivals.Add(item.key);
                            if(arrivalKey==null||e.at>=arrivalAt){arrivalKey=item.key;arrivalAt=e.at;pop=true;}
                        }
                    }
                }
                if(missing&&!live)igBackfilled++;
                if(prior!=null)igMatched++;
                if(head)covered.Add(r);
                dirty=true;
            }
            dirty|=SentFromInstagram(d,thread,page.ViewerKey,now);
        }
        return dirty;
    }
}
