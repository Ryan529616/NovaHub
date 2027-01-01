using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Consume existing list snapshots only. A new snapshot is required between
// resolving a name, fetching one page, and committing a single timestamp.
sealed class LineTiming {
    internal sealed class Query {
        internal string key,thread,title,preview,marker;
        internal long low,high,captured;
        internal int version;
        internal int batch;
        internal bool both;
        // Look for the owner's side of a chat instead of a received batch.
        internal bool own;
        // Received messages already confirmed in that chat.
        internal HashSet<string> known;
        internal int Pages {get{return 1+(Math.Max(1,Math.Min(batch,300))-1)/50;}}
        internal bool Same(Query other){
            return other!=null&&key==other.key&&thread==other.thread&&title==other.title&&preview==other.preview&&
                marker==other.marker&&low==other.low&&high==other.high&&version==other.version;
        }
    }
    internal sealed class Result {
        internal string state,reference;
        internal long at;
        internal RelayTime.Message[] incoming,sent;
        internal bool partial;
        internal Result(string status){state=status;}
    }
    internal delegate Task<Result> Fetch(Query q,string reference);
    internal Fetch fetch=(q,reference)=>Task.Run(()=>RelayTime.Lookup(q,reference));
    Task<Result> pending;
    Query active;
    string state="waiting";
    int lookups,reads,corrected;
    long lastStart,backoff;
    internal object Diagnostics(){return new{state,lookups,reads,corrected};}
    internal void Reset(){active=null;state="waiting";}
    static long Clock(SocialItem x){return x.sourceAt>0||x.imported?x.sourceAt:x.at;}
    static long Day(long ms){
        if(ms<=0)return 0;
        return new DateTimeOffset(DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.Date).ToUnixTimeMilliseconds();
    }
    // Keep the same per-conversation ordering as socialTimeline/recentSenders.
    // A date-only row can outrank any timed row on that date, but it cannot
    // outrank five different people with later confirmed dates.
    internal static List<SocialItem> Ranked(IEnumerable<SocialItem> rows){
        return rows.Where(x=>x.direct&&x.ignored==null&&x.threadKey!=null)
            .OrderByDescending(x=>Day(Clock(x))).ThenByDescending(x=>x.dayOnly?0:Clock(x))
            .ThenByDescending(x=>x.lineOrder).ThenByDescending(x=>x.at).ThenBy(x=>x.key,StringComparer.Ordinal)
            .GroupBy(x=>new{x.source,x.threadKey}).Select(g=>g.First()).ToList();
    }
    static Query Candidate(SocialItem item,InboxPage page,long now,int version){
        if(item.group||item.business||item.igGroup||item.avatarKind=="lineGroup"||
           String.IsNullOrWhiteSpace(item.title)||item.title.Length>80||item.title.IndexOfAny(new[]{'*','?'})>=0||
           String.IsNullOrWhiteSpace(item.preview)||item.preview.EndsWith("…")||item.preview.EndsWith("...")||
           item.title.EndsWith("…")||item.preview.Length>=150||item.at<=0||
           NotificationRules.Reason(item.title,item.preview,false,false)!=null)return null;
        var live=page.rows.Where(r=>SocialNotifications.Plain(r.title,80)==item.title).Take(2).ToArray();
        if(live.Length!=1)return null;
        var r0=live[0];
        if(r0.IsGroup||r0.group||r0.business||r0.title!=item.title||String.IsNullOrEmpty(r0.LineToken)||
           NotificationHistory.Key(r0)!=item.threadKey||NotificationRules.Reason(r0.title,r0.preview,false,r0.business)!=null)return null;
        long t=Clock(item);
        if(t<=0||t>now)return null;
        long lo,hi;
        if(item.dayOnly){
            lo=Day(t);
            hi=new DateTimeOffset(DateTimeOffset.FromUnixTimeMilliseconds(t).LocalDateTime.Date.AddDays(1)).ToUnixTimeMilliseconds()-1;
        }else if(item.nativeAt>0){
            if(item.resolution!=60)return null; // already exact
            lo=item.nativeAt;hi=lo+59999;
        }else if(item.windowsAt>0||item.observed||!item.imported){
            lo=t-90000;hi=t+10000;
        }else return null;
        hi=Math.Min(hi,Math.Min(item.at+10000,now+10000));
        if(hi<lo)return null;
        // The top preview in LINE can now be the owner's reply. Never use
        // its timestamp for the older incoming notice. Require stable identity
        // and an independent unique match to that notice in the returned page.
        string marker=NotificationHistory.Key(new InboxRow{id=r0.LineToken+"\n"+r0.unread+"\n"+r0.count+"\n"+r0.preview});
        return new Query{key=item.key,thread=item.threadKey,title=item.title,preview=item.preview,
            low=lo,high=hi,marker=marker,version=version};
    }
    internal static Query Pick(InboxPage page,List<SocialItem> rows,long now,int version,string requested){
        if(page==null||page.state!="ready"||page.rows==null)return null;
        var ranked=Ranked(rows);
        long cutoff=ranked.Count<5?0:Clock(ranked[4]);
        for(int i=0;i<ranked.Count;i++){
            var x=ranked[i];
            if(x.source!="line"||requested!=null&&requested!=x.key)continue;
            if(x.lineSync!=null)continue;
            if(x.nativeAt>0&&x.resolution!=60)continue;
            if(i>=5&&Day(Clock(x))<Day(cutoff))continue;
            if(requested==null&&(!Rested(now,x.clockCheckAt,6*3600000L)||
                rows.Any(y=>y.source=="line"&&x.threadKey==y.threadKey&&!Rested(now,y.clockCheckAt,600000))))continue;
            if(rows.Any(y=>y.source=="line"&&y!=x&&(y.title==x.title&&y.threadKey!=x.threadKey||
                y.threadKey==x.threadKey&&y.preview==x.preview&&Day(Clock(y))==Day(Clock(x)))))continue;
            var q=Candidate(x,page,now,version);
            if(q!=null&&(i<5||q.high>=cutoff))return q;
        }
        return null;
    }
    static bool Rested(long now,long last,long wait){return InboxRecovery.Reached(now,last+wait,wait);}
    bool Finish(string reason){state=reason;active=null;return true;}
    internal bool Step(InboxPage page,List<SocialItem> rows,long now,int version,Func<bool> save){
        try{
            if(pending!=null){
                if(!pending.IsCompleted){
                    if(active!=null&&!active.Same(Pick(page,rows,now,version,active.key)))return Finish("changed");
                    return false;
                }
                var task=pending;pending=null;
                var result=task.GetAwaiter().GetResult();
                if(active==null||!active.Same(Pick(page,rows,now,version,active.key)))return Finish("changed");
                if(result.state=="resolved"){
                    reads++;state="reading";pending=fetch(active,result.reference);return true;
                }
                if(result.state!="matched"){
                    if(result.state=="unavailable"||result.state=="login")backoff=now+1800000;
                    return Finish(result.state);
                }
                if(result.at<active.low||result.at>active.high||result.at>now)return Finish("outside");
                var x=rows.Single(item=>item.key==active.key);
                // Preserve receipt, notification identity, native count and both read states.
                long native=x.nativeAt,source=x.sourceAt;
                int resolution=x.resolution;
                bool screen=x.screenClock,day=x.dayOnly,estimated=x.estimated,observed=x.observed;
                x.nativeAt=x.sourceAt=result.at;x.resolution=1;
                x.screenClock=x.dayOnly=x.observed=x.estimated=false;
                if(!save()){
                    x.nativeAt=native;x.sourceAt=source;x.resolution=resolution;
                    x.screenClock=screen;x.dayOnly=day;x.estimated=estimated;x.observed=observed;
                    return Finish("save-failed");
                }
                corrected++;
                return Finish("corrected");
            }
            if(!InboxRecovery.Reached(now,backoff,1800000)||!Rested(now,lastStart,90000)||
               rows.Any(x=>x.source=="line"&&!Rested(now,x.clockCheckAt,90000)))return false;
            var next=Pick(page,rows,now,version,null);
            if(next==null){active=null;return false;}
            if(!next.Same(active)){active=next;return false;}
            var target=rows.Single(x=>x.key==next.key);
            lastStart=target.clockCheckAt=now;
            // Persist the reservation before any external call. Restarts must
            // not repeatedly fetch an unavailable or ambiguous page.
            if(!save())return Finish("save-failed");
            lookups++;state="finding";pending=fetch(active,null);return true;
        }catch(Exception){backoff=now+1800000;return Finish("unavailable");}
    }
}

// Only the reviewed build has permission to run automatically. A changed
// helper requires rechecking read-receipt behavior before enabling it again.
static class RelayTime {
    const string Build="9694B72A8D576BCA999C941E77078568A576861C27E619ACB6EE1BF68FA84565";
    internal sealed class Contact { public string name{get;set;} public string match{get;set;} public string @ref{get;set;} }
    internal sealed class DirectoryReply { public string status{get;set;} public Contact[] candidates{get;set;} }
    internal sealed class Message {
        public string Who{get;set;} public string Text{get;set;} public long At{get;set;}
        internal int order;
        internal string identity;
    }
    internal sealed class Reply {
        public string Status{get;set;} public string Name{get;set;} public string Ref{get;set;}
        public Message[] Rows{get;set;} public bool Interrupted{get;set;} public bool VerifiedAlias{get;set;}
        public int Examined{get;set;} public int Unreadable{get;set;} public int NonText{get;set;}
    }
    static LineTiming.Result Error(string reason){
        switch(reason){
            case "LOGIN_REQUIRED":case "SESSION_LOGGED_OUT":case "REPAIR_LOGIN":case "PROFILE_MISMATCH":
                return new LineTiming.Result("login");
            default:return new LineTiming.Result("unavailable");
        }
    }
    static FileStream Reader(){return File.Open(AppHome.LineReader,FileMode.Open,FileAccess.Read,FileShare.Read);}
    static bool Matches(FileStream file){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==Build;
    }
    internal static bool Trusted(){using(var file=Reader())return Matches(file);}
    static bool Valid(string id){return Regex.IsMatch(id??"",@"\A[0-9a-f]{20}\z");}
    internal static string LiveToken(LineTiming.Query q,InboxPage page){
        if(page==null||page.state!="ready"||page.rows==null||q==null)return null;
        var found=page.rows.Where(r=>SocialNotifications.Plain(r.title,80)==q.title).Take(2).ToArray();
        if(found.Length!=1)return null;
        var r0=found[0];
        if(r0.IsGroup||r0.group||r0.business||r0.title!=q.title||NotificationHistory.Key(r0)!=q.thread||
           String.IsNullOrEmpty(r0.LineToken)||NotificationRules.Reason(r0.title,r0.preview,false,false)!=null)return null;
        return r0.LineToken;
    }
    internal static LineTiming.Result ReadOnRequest(LineTiming.Query q,Func<bool> cancelled){
        try{
            string token=LiveToken(q,LineInbox.Read());
            if(token==null||cancelled())return new LineTiming.Result("identity");
            var target=Lookup(q,null);
            if(target.state!="resolved")return target;
            if(cancelled()||token!=LiveToken(q,LineInbox.Read())||cancelled())return new LineTiming.Result("changed");
            var result=Lookup(q,target.reference,true);
            if(cancelled()||token!=LiveToken(q,LineInbox.Read()))return new LineTiming.Result("changed");
            return result;
        }catch(Exception){return new LineTiming.Result("unavailable");}
    }
    internal static LineTiming.Result Parse(LineTiming.Query q,string reference,string json,bool recent=false){
        var serializer=new JavaScriptSerializer{MaxJsonLength=3000000,RecursionLimit=12};
        if(reference==null){
            var dir=serializer.Deserialize<DirectoryReply>(json);
            if(dir.status!="OK")return Error(dir.status);
            if(dir.candidates==null||dir.candidates.Length>5)return new LineTiming.Result("identity");
            var found=dir.candidates.Where(c=>c.name==q.title).ToArray();
            if(found.Length!=1||found[0].match!="exact"||!Valid(found[0].@ref))return new LineTiming.Result("identity");
            return new LineTiming.Result("resolved"){reference=found[0].@ref};
        }
        var p=serializer.Deserialize<Reply>(json);
        if(p.Status!="OK")return Error(p.Status);
        if(!Valid(reference)||p.Ref!=reference||p.Name!=q.title||p.VerifiedAlias||p.Interrupted||
           p.Rows==null||p.Rows.Length>50*q.Pages||p.Examined>50*q.Pages||p.Rows.Length>p.Examined||
           p.Rows.Any(x=>x==null||x.At<=0||x.Who!="other"&&x.Who!="me"))return new LineTiming.Result("identity");
        if(recent||q.batch>0||q.own){
            if(p.Unreadable<0||p.NonText<0||p.Examined<0||p.Rows.Any(x=>String.IsNullOrWhiteSpace(x.Text)||
                    x.At>DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeMilliseconds()))return new LineTiming.Result("identity");
            if(q.own)return LineSync.Confirm(q,p.Rows);
            if(q.batch>0)return LineSync.Select(q,p.Rows);
            // A shared display name alone cannot establish that the linked account
            // and this desktop notification belong to the same conversation.
            if(!p.Rows.Any(x=>x.Who=="other"&&x.At>=q.low&&x.At<=q.high&&SocialNotifications.Plain(x.Text,150)==q.preview))
                return new LineTiming.Result("no-match");
            // Only a separate foreground action may reveal both sides of the page.
            // A background time lookup and the ordinary peek remain incoming only.
            return new LineTiming.Result("ok"){
                incoming=(q.both?p.Rows.OrderBy(x=>x.At).Take(50):p.Rows.Reverse().Where(x=>x.Who=="other").OrderByDescending(x=>x.At).Take(5))
                    .Select(x=>new Message{Who=x.Who,At=x.At,Text=x.Text.Length>4096?SocialNotifications.Plain(x.Text,4096):x.Text}).ToArray(),
                partial=p.Unreadable>0||p.NonText>0||p.Examined!=p.Rows.Length
            };
        }
        var hits=p.Rows.Where(x=>x.At>=q.low&&x.At<=q.high&&x.Who=="other"&&
            SocialNotifications.Plain(x.Text,150)==q.preview).ToArray();
        if(hits.Length!=1||p.Unreadable!=0)return new LineTiming.Result(hits.Length==0?"no-match":"ambiguous");
        return new LineTiming.Result("matched"){at=hits[0].At};
    }
    internal static LineTiming.Result Lookup(LineTiming.Query q,string reference,bool recent=false){
        try{
            if(reference!=null&&!Valid(reference))return new LineTiming.Result("identity");
            if(!AppHome.SignedIn("line"))return new LineTiming.Result("login");
            var opt=AppHome.LineCommand(reference==null?"find":"read");
            object body=reference==null?(object)new{Contact=q.title}:new{Contact=q.title,Ref=reference,Pages=q.Pages};
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(body));
            using(var file=Reader()){
                if(!Matches(file))return new LineTiming.Result("helper-changed");
                using(var p=Process.Start(opt)){
                    var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
                    p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.Close();
                    if(!p.WaitForExit(60000)){
                        if(!p.HasExited)p.Kill();
                        return new LineTiming.Result("unavailable");
                    }
                    if(p.ExitCode!=0||err.Result.Length!=0)return new LineTiming.Result("unavailable");
                    return Parse(q,reference,output.Result,recent);
                }
            }
        }catch(Exception){return new LineTiming.Result("unavailable");}
    }
}
