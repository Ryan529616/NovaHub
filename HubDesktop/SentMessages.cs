using System;
using System.Collections.Generic;
using System.Linq;

// What the owner wrote in an original app. Shown between the saved messages of the same chat.
// Never unread, an alert, a receipt or a draft target, so it stays apart from SocialItem rows.
// Replies sent from Hub keep their own HistoryLine with a delivery state.
sealed class SentLine {
    public string id,text;
    public long at;
    // How many seconds the clock can be off. 0 is an individual message with its platform time,
    // 1 a platform time without a message ID, more a label such as "2 hours ago".
    public int slack;
    internal static bool Valid(SentLine m){
        return m!=null&&!String.IsNullOrEmpty(m.id)&&m.id.Length<=256&&!String.IsNullOrWhiteSpace(m.text)&&m.text.Length<=4200&&
            m.at>0&&m.at<=253402300799999L&&m.slack>=0&&m.slack<=31536000;
    }
    // The same message seen twice. Two individual messages can hold the same words, so only their IDs count.
    internal bool Is(SentLine other){
        if(id==other.id)return true;
        int widest=Math.Max(slack,other.slack);
        return widest>0&&Math.Abs(at-other.at)<=(widest==1?2000:90000+1000L*widest)&&
            SocialNotifications.Plain(text,150)==SocialNotifications.Plain(other.text,150);
    }
    internal static SentLine Closest(IEnumerable<SentLine> lines,SentLine to){
        return lines.Where(x=>x.Is(to)).OrderBy(x=>x.id==to.id?0:1).ThenBy(x=>Math.Abs(x.at-to.at)).FirstOrDefault();
    }
}

sealed partial class NotificationHistory {
    internal const int SentPerChat=200,SentPerSource=2000,SentText=1000000;
    internal List<SentLine> Sent(string source,string thread){
        List<SentLine> lines;
        return thread!=null&&data[source].sent.TryGetValue(thread,out lines)?lines:new List<SentLine>();
    }
    internal int SentCount(string source){return data.ContainsKey(source)?data[source].sent.Values.Sum(x=>x.Count):0;}
    internal bool KeepSent(string source,string thread,SentLine line){
        if(!SentLine.Valid(line))return false;
        List<SentLine> lines;
        if(!data[source].sent.TryGetValue(thread,out lines))data[source].sent[thread]=lines=new List<SentLine>();
        var old=SentLine.Closest(lines,line);
        if(old!=null){
            // An edit keeps its ID. Otherwise only a better clock replaces what is already shown.
            if(old.id==line.id?old.text==line.text&&old.at==line.at:line.slack>=old.slack)return false;
            lines.Remove(old);
        }
        lines.Add(line);
        return true;
    }
    static Dictionary<string,List<SentLine>> Checked(Dictionary<string,List<SentLine>> sent){
        // A damaged line must not cost the owner the received messages in the same file.
        var result=new Dictionary<string,List<SentLine>>();
        if(sent!=null)foreach(var p in sent)
            if(p.Value!=null)result[p.Key]=p.Value.Where(SentLine.Valid).GroupBy(x=>x.id).Select(g=>g.First()).ToList();
        return result;
    }
    // Own lines only accompany saved messages. They leave with the chat, and reach back
    // one day before its oldest message, so the question before an answer is still there.
    static Dictionary<string,List<SentLine>> Accompanying(Dictionary<string,List<SentLine>> sent,IEnumerable<SocialItem> rows){
        var result=new Dictionary<string,List<SentLine>>();
        if(sent.Count==0)return result;
        var first=rows.Where(x=>x.threadKey!=null).GroupBy(x=>x.threadKey).ToDictionary(g=>g.Key,
            g=>g.Select(SocialNotifications.MessageTime).Where(t=>t>0).DefaultIfEmpty(0).Min()-86400000L);
        int count=0;long text=0;
        foreach(var x in sent.Where(p=>first.ContainsKey(p.Key)).SelectMany(p=>p.Value.Where(m=>m.at>=first[p.Key])
                .OrderByDescending(m=>m.at).Take(SentPerChat).Select(m=>new{thread=p.Key,line=m})).OrderByDescending(x=>x.line.at)){
            text+=x.line.text.Length;
            if(++count>SentPerSource||text>SentText)break;
            if(!result.ContainsKey(x.thread))result[x.thread]=new List<SentLine>();
            result[x.thread].Add(x.line);
        }
        return result;
    }
}

sealed partial class SocialNotifications {
    int sentReads;
    long sentNext;
    sealed class Look {internal string caption;internal int tries;}
    readonly Dictionary<string,Look> looks=new Dictionary<string,Look>();
    bool KeepSent(string source,string thread,IEnumerable<SentLine> lines){
        if(lines==null||thread==null||history.Error||!rows.Any(x=>x.source==source&&x.threadKey==thread&&x.ignored==null)||
           history.Choice(source,thread)=="ignore")return false;
        bool changed=false;
        foreach(var line in lines)changed|=history.KeepSent(source,thread,line);
        return changed;
    }
    // A list names the writer of its last message only for the owner ("You: ..."). Accept it after
    // two matching looks. Anything written and followed by another message in between is not seen.
    bool SentFromList(string source,InboxPage page,string viewer,long now){
        if(source=="line"||source=="instagram"&&viewer==null)return false;
        bool changed=false;
        foreach(var g in page.rows.Where(r=>!String.IsNullOrEmpty(r.id)).GroupBy(r=>r.id)){
            var r=g.First();
            if(g.Count()!=1||String.IsNullOrWhiteSpace(r.sent)||r.sent.Length>1100||r.unread||!r.stableListPreview)continue;
            var clock=new SocialItem{at=now,imported=true};
            if(!InboxTime.Stamp(source,r,clock,now))continue;
            InboxTime.ObserveArrival(r,clock);
            changed|=KeepSent(source,NotificationHistory.Key(r),new[]{new SentLine{id=Guid.NewGuid().ToString("N"),text=r.sent.Trim(),
                at=clock.sourceAt,slack=clock.nativeAt>0?1:Math.Max(60,clock.resolution)}});
        }
        return changed;
    }
    bool SentFromInstagram(InstagramDelivery d,string thread,string viewer,long now){
        if(d.sent==null)return false;
        return KeepSent("instagram",thread,d.sent.Where(e=>e!=null&&e.uid!=null&&EdgeId.IsMatch(e.uid)&&e.at<=d.at&&
                e.at>=now-86400000L&&e.at>=history.InstagramSince&&!String.IsNullOrWhiteSpace(e.text)&&e.text.Length<=4096)
            .Select(e=>new SentLine{id=NotificationHistory.InstagramMessage(viewer,thread,e.uid),text=e.text,at=e.at}).ToList());
    }
    bool SentFromLine(string thread,RelayTime.Message[] own){
        return own!=null&&KeepSent("line",thread,own.Select(m=>new SentLine{id=m.identity,at=m.At,
            text=m.Text.Length<=4096?m.Text:Plain(m.Text,4096)}).ToList());
    }
    // The LINE list does not say who wrote its last message. Once the chat itself did, the list can too.
    bool OwnCaption(string thread,LineCaption c){
        return history.Sent("line",thread).Any(m=>Plain(m.text,150)==c.text&&
            (c.dayOnly?LocalDay(m.at)==LocalDay(c.at):m.at>=c.at-c.at%60000&&m.at<c.at-c.at%60000+60000));
    }
    // An incoming batch brings the owner's side of its page along. After a reply nothing comes in,
    // so read one page when the list shows a last message Hub does not know. One chat at a time,
    // rarely, and at most twice for the same message. The reader never sends a read receipt.
    bool LookForSent(InboxPage page,long now){
        if(!InboxRecovery.Reached(now,sentNext,90000))return false;
        foreach(var item in rows.Where(x=>x.source=="line"&&x.ignored==null&&x.direct&&x.lineCaption!=null&&!x.lineCaption.mine&&
                now-x.lineCaption.at<=7*86400000L).OrderByDescending(x=>x.lineCaption.at)){
            var c=item.lineCaption;
            string caption=LocalDay(c.at).Ticks+"\n"+c.text;
            Look look;
            if(!looks.TryGetValue(item.threadKey,out look)||look.caption!=caption)looks[item.threadKey]=look=new Look{caption=caption};
            if(look.tries>=2)continue;
            var q=LineThread(item.key,true);
            if(q==null)continue;
            q.marker=RelayTime.LiveToken(q,page);
            if(q.marker==null)continue;
            var day=LocalDay(c.at);
            q.own=true;q.preview=c.text;
            q.known=new HashSet<string>(rows.Where(x=>x.source=="line"&&x.threadKey==item.threadKey&&x.lineId!=null).Select(x=>x.lineId));
            q.low=c.dayOnly?new DateTimeOffset(day).ToUnixTimeMilliseconds():c.at-c.at%60000;
            q.high=c.dayOnly?new DateTimeOffset(day.AddDays(1)).ToUnixTimeMilliseconds()-1:q.low+59999;
            look.tries++;sentNext=now+90000;
            lineSync.active=q;lineSync.pending=lineSync.fetch(q,null);
            return false;
        }
        return false;
    }
    bool FinishSent(LineTiming.Query q,System.Threading.Tasks.Task<LineTiming.Result> task,InboxPage page,long now){
        if(q.version!=generation||RelayTime.LiveToken(q,page)!=q.marker||LineThread(q.key,true)==null)return false;
        LineTiming.Result result;
        try{result=task.GetAwaiter().GetResult();}
        catch(Exception){result=new LineTiming.Result("unavailable");}
        if(result.state=="resolved"){
            lineSync.active=q;sentReads++;
            lineSync.pending=lineSync.fetch(q,result.reference);
            return false;
        }
        if(result.state=="login"||result.state=="unavailable"||result.state=="helper-changed"){
            lineSync.state=result.state;lineSync.cooldown=now+60000;
            return true;
        }
        if(result.state!="ok")return false;
        looks[q.thread].tries=2;
        if(!SentFromLine(q.thread,result.sent))return false;
        foreach(var item in rows.Where(x=>x.source=="line"&&x.threadKey==q.thread&&x.lineCaption!=null))
            item.lineCaption.mine=OwnCaption(q.thread,item.lineCaption);
        return SaveLineSync();
    }
    // Put the lines on one visible row of their chat. A reply sent from Hub, or saved
    // from the official window, is already there with its own state.
    void PrepareSent(){
        foreach(var item in rows)item.sent=null;
        foreach(var g in rows.Where(x=>x.threadKey!=null&&x.ignored==null&&x.conversation!=null).GroupBy(x=>new{x.source,x.threadKey})){
            var lines=new List<SentLine>(history.Sent(g.Key.source,g.Key.threadKey));
            if(lines.Count==0)continue;
            foreach(var m in g.Where(x=>x.exchanges!=null).SelectMany(x=>x.exchanges).Where(m=>m.mine&&m.delivery!="unsent")){
                var same=SentLine.Closest(lines,new SentLine{id=m.id,text=m.text,at=m.at,slack=60});
                if(same!=null)lines.Remove(same);
            }
            if(lines.Count>0)g.OrderByDescending(MessageTime).ThenByDescending(x=>x.at).First().sent=lines;
        }
    }
}
