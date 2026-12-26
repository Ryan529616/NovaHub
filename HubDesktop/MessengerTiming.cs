using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// Estimates from the visible inbox only. An age is a bucket, never a
// native timestamp. Keep the last observation of the younger bucket and
// the FIRST sighting of the next one, after confirming both twice.
sealed class MessengerTiming {
    // Stored inside the notification's existing per-user encrypted envelope.
    // No extra copy of a title, message, conversation identifier or URL.
    internal sealed class Window {
        public long low,high,origin,sampled;
        public int age,step,changes;
        public bool conflict,wasObserved;
    }
    sealed class Sample {
        public int age,step,count;
        public bool unread,stable;
        public long first,last,priorLast;
    }
    Dictionary<SocialItem,Sample> samples=new Dictionary<SocialItem,Sample>();
    int confirmed,transitions,refined;
    internal void Clear(){samples.Clear();confirmed=0;}
    internal static string Boundary(IEnumerable<SocialItem> items){
        var pair=LineTiming.Ranked(items).Skip(4).Take(2).ToArray();
        if(pair.Length!=2||!pair.Any(x=>x.source=="messenger"))return "not-applicable";
        long[] low=new long[2],high=new long[2];
        for(int i=0;i<2;i++){
            var x=pair[i];
            if(x.nativeAt>0){
                low[i]=x.nativeAt;high[i]=x.nativeAt+(x.resolution==60?59999:0);
            }else if(x.ageWindow!=null&&!x.ageWindow.conflict){
                low[i]=x.ageWindow.low;high[i]=x.ageWindow.high;
            }else return "insufficient";
        }
        if(low[0]>high[1])return "fifth-later";
        if(low[1]>high[0])return "sixth-later";
        return "overlap";
    }
    internal object Diagnostics(IEnumerable<SocialItem> items){
        var all=items.Where(x=>x.source=="messenger"&&x.ignored==null&&x.ageWindow!=null).ToList();
        return new{confirmed,transitions,refined,estimatedBoundary=Boundary(items),tracked=all.Count(x=>!x.ageWindow.conflict),
            narrowed=all.Count(x=>!x.ageWindow.conflict&&x.ageWindow.changes>0),
            conflicts=all.Count(x=>x.ageWindow.conflict)};
    }
    static bool Unit(int seconds,int step){
        return seconds>=0&&((step==60&&seconds<3600)||(step==3600&&seconds>=3600&&seconds<86400)||
            (step==86400&&seconds>=86400&&seconds<604800)||
            (step==604800&&seconds>=604800&&seconds<=52*604800))&&seconds%step==0;
    }
    // Allow time for a delayed label update. The elapsed-unit model is
    // heuristic. Never export these limits as a guarantee from Messenger.
    static long Slack(int unit){return unit==60?15000L:unit==3600?90000L:unit==86400?300000L:900000L;}
    static bool Eligible(SocialItem x){
        return x.source=="messenger"&&x.threadKey!=null&&x.ignored==null&&x.nativeAt==0&&x.windowsAt==0&&
            !x.group&&!x.business&&x.estimated&&!x.dayOnly&&x.sourceAt>0&&x.at>0;
    }
    static bool Compatible(SocialItem x,InboxRow r){
        return Eligible(x)&&r.title==x.title&&SocialNotifications.Plain(r.preview,150)==x.preview&&
            !String.IsNullOrWhiteSpace(x.preview)&&x.preview.Length<150&&!x.preview.EndsWith("…")&&!x.preview.EndsWith("...")&&
            (!r.unread||r.count==x.nativeCount)&&NotificationRules.Reason(r.title,r.preview,false,false)==null;
    }
    internal static Window Restored(SocialItem x,Window w){
        if(w==null||!Eligible(x)||!Unit(w.age,w.step)||w.origin<=0||w.origin>x.at||w.low<=0||
           w.high<w.low||w.high>x.at||w.sampled<=0||w.changes<0)return null;
        return w;
    }
    bool Update(SocialItem x,Sample s){
        var old=x.ageWindow;
        if(old!=null&&(old.conflict||s.first<old.sampled||s.age==old.age&&s.step==old.step))return false;
        long slack=Slack(s.step);
        long lo=s.first-(s.age+s.step)*1000L-slack;
        long hi=Math.Min(x.firstSeenAt>0?Math.Min(x.at,x.firstSeenAt):x.at,s.first-s.age*1000L+slack);
        if(old==null){
            // A legacy estimate may have been computed hours after import.
            // Never reverse-engineer its original label or combine it with
            // a same-text message whose label no longer fits.
            if(lo<=0||hi<lo||x.sourceAt<lo||x.sourceAt>hi+slack)return false;
            x.ageWindow=new Window{origin=x.sourceAt,low=lo,high=hi,age=s.age,step=s.step,sampled=s.first,wasObserved=x.observed};
            return true;
        }
        lo=Math.Max(lo,old.low);hi=Math.Min(hi,old.high);
        // Only use the close bracket if the OLD sample was continuously
        // observed and the next age is the immediately adjacent bucket.
        if(s.priorLast>=old.sampled&&s.first-s.priorLast<=15000&&s.age==old.age+old.step)
            lo=Math.Max(lo,s.priorLast-s.age*1000L-Slack(old.step));
        if(s.age<=old.age||s.step<old.step||hi<lo){
            // An inconsistent clock or identical new text must not cause
            // a false correction. Fall back to the original list estimate.
            old.conflict=true;x.sourceAt=old.origin;x.observed=old.wasObserved;
            return true;
        }
        transitions++;
        bool narrower=hi-lo<old.high-old.low;
        if(narrower&&hi-lo<old.step*1000L&&(!x.observed||hi<x.sourceAt)){
            // Leave a live first sighting alone if it fits the window. A
            // narrower estimate still isn't an authoritative native time.
            long mid=lo+(hi-lo)/2;
            if(mid!=x.sourceAt){x.sourceAt=mid;x.observed=false;refined++;}
        }
        old.low=lo;old.high=hi;old.sampled=s.first;old.age=s.age;old.step=s.step;
        if(narrower)old.changes++;
        return true;
    }
    internal bool Observe(List<InboxRow> page,List<SocialItem> items,long now){
        var next=new Dictionary<SocialItem,Sample>();
        bool dirty=false;
        confirmed=0;
        var archive=items.Where(x=>x.source=="messenger"&&x.threadKey!=null).ToLookup(x=>x.threadKey);
        foreach(var group in page.Where(x=>!String.IsNullOrEmpty(x.id)).GroupBy(NotificationHistory.Key)){
            if(group.Count()!=1)continue;
            var r=group.First();
            int age;
            if(!r.incoming||r.IsGroup||r.group||r.business||String.IsNullOrEmpty(r.timestamp)||
               !r.timestamp.StartsWith("ago:",StringComparison.Ordinal)||
               !Int32.TryParse(r.timestamp.Substring(4),NumberStyles.None,CultureInfo.InvariantCulture,out age)||!Unit(age,r.resolution))continue;
            var thread=archive[group.Key];
            var item=thread.OrderByDescending(x=>x.at).FirstOrDefault();
            if(item==null||!Compatible(item,r)||thread.Any(x=>x.group||x.business||x!=item&&x.preview==item.preview))continue;
            Sample prior;
            bool continuous=samples.TryGetValue(item,out prior)&&now>=prior.last&&now-prior.last<=15000&&
                prior.count==r.count&&prior.unread==r.unread;
            if(!continuous||prior.age!=age||prior.step!=r.resolution){
                next[item]=new Sample{age=age,step=r.resolution,first=now,last=now,count=r.count,unread=r.unread,
                    priorLast=continuous&&prior.stable&&item.ageWindow!=null&&prior.age==item.ageWindow.age&&
                        prior.step==item.ageWindow.step?prior.last:0};
                continue;
            }
            prior.last=now;prior.stable=true;next[item]=prior;
            confirmed++;
            dirty|=Update(item,prior);
        }
        samples=next;
        return dirty;
    }
}
