using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// One outstanding LINE reader operation. All mutable inbox state stays on the desktop
// thread. A fresh, unique LINE list row must still identify the same person at
// directory lookup, page request and commit.
sealed class LineSync {
    internal LineTiming.Fetch fetch=(q,id)=>Task.Run(()=>RelayTime.Lookup(q,id));
    internal Task<LineTiming.Result> pending;
    internal LineTiming.Query active;
    internal int reads,batches,added;
    internal long cooldown;
    internal string state="waiting";
    internal void Reset(){active=null;state="waiting";}

    // The LINE reader presents messages in chronological order, including equal times.
    // Use the occurrence within a millisecond so two identical replies survive.
    internal static LineTiming.Result Select(LineTiming.Query q,RelayTime.Message[] page){
        var candidates=new List<RelayTime.Message>();
        long last=0;
        RelayTime.Message latest=null;
        var repeats=new Dictionary<string,int>();
        foreach(var m in page){
            if(m.At<last)return new LineTiming.Result("identity");
            if(m.At!=last){repeats.Clear();last=m.At;}
            if(m.At<q.low||m.At>q.high)continue;
            if(m.At<=q.captured)latest=m;
            if(m.Who!="other")continue;
            int same;
            repeats.TryGetValue(m.Text,out same);
            repeats[m.Text]=same+1;
            m.order=candidates.Count+1;
            m.identity=NotificationHistory.Key(new InboxRow{id=q.thread+"\n"+m.At+"\n"+same+"\n"+m.Text});
            candidates.Add(m);
        }
        // Do not walk back to an older copy of the same sentence if the
        // latest known message at capture was a different one or our own.
        int end=latest!=null&&latest.Who=="other"&&SocialNotifications.Plain(latest.Text,150)==q.preview?
            candidates.IndexOf(latest):candidates.FindIndex(m=>m.At>q.captured&&SocialNotifications.Plain(m.Text,150)==q.preview);
        if(end<0)return new LineTiming.Result("no-match");
        int count=Math.Min(end+1,Math.Min(q.batch,300));
        return new LineTiming.Result("ok"){incoming=candidates.GetRange(end+1-count,count).ToArray(),partial=count<q.batch,sent=Own(q,page)};
    }
    // The same chat holds a received message Hub already confirmed, or the newest one the list shows.
    // The list alone is not enough. A sticker, photo or call at the end has no text on the page.
    internal static LineTiming.Result Confirm(LineTiming.Query q,RelayTime.Message[] page){
        for(int i=1;i<page.Length;i++)if(page[i].At<page[i-1].At)return new LineTiming.Result("identity");
        bool same=page.Any(m=>m.At>=q.low&&m.At<=q.high&&SocialNotifications.Plain(m.Text,150)==q.preview)||
            q.known!=null&&page.Where(m=>m.Who=="other").GroupBy(m=>new{m.At,m.Text}).Any(g=>
                q.known.Contains(NotificationHistory.Key(new InboxRow{id=q.thread+"\n"+g.Key.At+"\n0\n"+g.Key.Text})));
        return same?new LineTiming.Result("ok"){sent=Own(q,page)}:new LineTiming.Result("no-match");
    }
    static RelayTime.Message[] Own(LineTiming.Query q,RelayTime.Message[] page){
        var own=page.Where(m=>m.Who=="me").ToArray();
        foreach(var g in own.GroupBy(m=>new{m.At,m.Text})){
            int same=0;
            foreach(var m in g)m.identity=NotificationHistory.Key(new InboxRow{id=q.thread+"\nme\n"+m.At+"\n"+same+++"\n"+m.Text});
        }
        return own;
    }
}

sealed partial class SocialNotifications {
    internal readonly LineSync lineSync=new LineSync();
    bool AutoLine {get{return Enabled("line")&&!history.LinePaused;}}
    object SyncStatus(){
        return new {enabled=AutoLine,state=!AutoLine?"off":history.Error?"storage":lineSync.state,
            pending=rows.Count(x=>x.lineSync=="pending"),lineSync.reads,lineSync.batches,lineSync.added,
            synced=rows.Count(x=>x.lineId!=null),partial=rows.Count(x=>x.lineSync=="partial"),
            previews=rows.Count(x=>x.lineSync=="preview")};
    }
    void QueueLine(SocialItem item,InboxRow r,NotificationHistory.Mark prior,InboxPage page){
        if(!AutoLine||history.Error||item.listOnly||item.group||item.business||r.count<=0||
           item.avatarKind=="lineGroup"||String.IsNullOrEmpty(r.LineToken)||r.title!=item.title||
           item.title.IndexOfAny(new[]{'*','?'})>=0||item.title.EndsWith("…")||PlatformLabel("line",item.title)||
           history.Choice("line",item.threadKey)=="ignore"||NotificationRules.Reason(item.title,item.preview,false,false)!=null||
           page.rows.Count(x=>Plain(x.title,80)==item.title)!=1)return;
        // The first existing unread list is a baseline. On restart a known
        // badge can safely contribute only its increase since the last save.
        if(r.Initial&&(prior==null||prior.at<history.LineSince||prior.count>=r.count))return;
        // A lower badge started over: every message it counts came after the saved ones were read.
        item.lineBatch=Math.Max(1,r.count-(prior==null||prior.count>r.count?0:prior.count));
        long previous=Math.Max(r.PreviousStableAt,prior==null?0:prior.at);
        item.lineAfter=Math.Max(history.LineSince,Math.Max(previous-5000,item.at-86400000L));
        item.lineSync="pending";
    }
    bool SaveLineSync(){
        history.Save("line",rows,seen);
        if(history.Error)lineSync.state="storage";
        return true;
    }
    bool RetryLine(SocialItem item,string state,long now){
        lineSync.active=null;
        lineSync.state=state;
        if(item.lineAttempts>=4||state=="identity"||state=="helper-changed"){
            item.lineSync="preview";
        }else item.lineRetry=now+(item.lineAttempts<=1?6000:item.lineAttempts==2?30000:120000);
        if(state=="login"||state=="unavailable"||state=="helper-changed")lineSync.cooldown=now+60000;
        return SaveLineSync();
    }
    internal bool SyncLine(InboxPage page,long now){
        var s=lineSync;
        if(s.pending!=null&&!s.pending.IsCompleted)return false;
        var task=s.pending;s.pending=null;
        var q=s.active;
        if(!AutoLine||history.Error){s.Reset();return false;}
        PrepareConversations();
        if(task!=null){
            s.active=null;
            if(q==null)return false;
            if(q.own)return FinishSent(q,task,page,now);
            var item=rows.Find(x=>x.key==q.key&&x.lineSync=="pending");
            if(item==null)return false;
            if(item.ignored!=null||!item.direct)return RetryLine(item,"identity",now);
            if(q.version!=generation||RelayTime.LiveToken(q,page)!=q.marker||LineThread(q.key,true)==null)
                return RetryLine(item,"changed",now);
            LineTiming.Result result;
            try{result=task.GetAwaiter().GetResult();}
            catch(Exception){return RetryLine(item,"unavailable",now);}
            if(result.state=="resolved"){
                s.active=q;s.state="reading";s.reads++;
                s.pending=s.fetch(q,result.reference);
                return true;
            }
            if(result.state!="ok"||result.incoming==null||result.incoming.Length==0)
                return RetryLine(item,result.state,now);
            MergeLine(item,result);
            SentFromLine(item.threadKey,result.sent);
            return SaveLineSync();
        }
        if(page==null||page.state!="ready"||page.rows==null||!InboxRecovery.Reached(now,s.cooldown,60000))return false;
        foreach(var item in rows.Where(x=>x.lineSync=="pending"&&InboxRecovery.Reached(now,x.lineRetry,120000)).OrderBy(x=>x.at)){
            if(item.ignored!=null||!item.direct||item.lineAttempts>=4||now-item.at>86400000L)
                return RetryLine(item,"identity",now);
            q=LineThread(item.key,true);
            if(q==null)return RetryLine(item,"identity",now);
            q.marker=RelayTime.LiveToken(q,page);
            if(q.marker==null)continue;
            if(item.lineToken!=null&&item.lineToken!=q.marker)return RetryLine(item,"identity",now);
            q.low=item.lineAfter;
            q.captured=Math.Max(item.firstSeenAt,item.at-4000);
            q.high=Math.Min(now,q.captured+1500);
            q.batch=item.lineBatch;
            if(q.batch<1||q.low<=0||q.low>q.high)return RetryLine(item,"identity",now);
            item.lineAttempts++;
            SaveLineSync();
            if(history.Error)return true;
            s.active=q;s.state="finding";s.pending=s.fetch(q,null);
            return true;
        }
        return LookForSent(page,now);
    }
    void MergeLine(SocialItem anchor,LineTiming.Result result){
        var known=new HashSet<string>(rows.Where(x=>x.lineId!=null).Select(x=>x.lineId));
        int inserted=0;
        bool partial=result.partial;
        // Work backwards to match the most recent Windows notification first.
        // Enrich the original row in place so read actions, links and the
        // single alert already delivered for this batch remain valid.
        foreach(var m in result.incoming.Reverse()){
            bool last=m==result.incoming.Last();
            if(!known.Add(m.identity)){
                if(last){anchor.lineSync="preview";lineSync.state="overlap";return;}
                partial=true;continue;
            }
            string preview=Plain(m.Text,150);
            if(NotificationRules.Reason(anchor.title,preview,false,false)!=null){partial=true;continue;}
            SocialItem x=anchor;
            if(!last){
                x=rows.Where(i=>i.source=="line"&&!i.paired&&i.threadKey==null&&i.title==anchor.title&&
                        i.preview==preview&&Math.Abs(i.at-m.At)<=90000&&i.at>=anchor.lineAfter&&i.ignored==null)
                    .OrderBy(i=>Math.Abs(i.at-m.At)).FirstOrDefault();
                if(x==null){
                    x=new SocialItem{key="inbox-"+Guid.NewGuid().ToString("N"),source="line",title=anchor.title,
                        preview=preview,at=anchor.at,unread=anchor.unread,imported=anchor.imported};
                    rows.Add(x);inserted++;
                }else{x.paired=true;x.windowsKey=x.key;}
                x.threadKey=anchor.threadKey;x.lineToken=anchor.lineToken;
                x.firstSeenAt=anchor.firstSeenAt;
                if(x.avatar==null){x.avatar=anchor.avatar;x.avatarKind=anchor.avatarKind;}
                NotificationRules.Classify(x,history);
            }
            x.lineId=m.identity;x.lineOrder=m.order;x.lineSync="synced";
            if(m.Text!=preview)x.lineBody=m.Text.Length<=4096?m.Text:Plain(m.Text,4096)+"…";
            x.nativeAt=x.sourceAt=m.At;x.resolution=1;
            x.observed=x.estimated=x.screenClock=x.dayOnly=false;
        }
        if(partial)anchor.lineSync="partial";
        lineSync.batches++;lineSync.added+=inserted;lineSync.state=anchor.lineSync;
        Trim();
        if(!history.Error)lineArchive.Sync(rows);
    }
}
