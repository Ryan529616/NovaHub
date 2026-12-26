using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

sealed partial class SocialNotifications {
    bool watchingMessenger;
    long lastMessengerSequence;
    int messengerCollected,messengerDiscarded,messengerRepaired;
    object MessengerStatus(){
        return new {watching=Enabled("messenger")&&watchingMessenger,
            collected=messengerCollected,discarded=messengerDiscarded,repaired=messengerRepaired,
            retained=rows.Count(x=>x.source=="messenger"&&x.messengerOrder>0)};
    }
    static bool MessengerPath(string id){
        return Regex.IsMatch(id??"",@"\A/messages/(?:e2ee/)?t/[0-9]{1,40}\z");
    }
    // A stable read-only inbox sample can restore the emoji stripped from
    // a retained preview. Never replay it as an arrival or copy it to other
    // occurrences of the same words. Match the newest row and its clock.
    bool RepairMessengerPreview(InboxRow r,SocialItem stamp,SocialItem previous,List<SocialItem> thread,long now){
        if(previous==null||previous.source!="messenger"||previous.listOnly||!MessengerPath(r.id)||!r.incoming||r.unread||
           r.group||r.business||String.IsNullOrEmpty(r.withoutEmoji)||r.withoutEmoji.Length>=150||
           previous.preview!=Plain(r.withoutEmoji,150)||previous.title!=r.title||previous.ignored!=null||
           previous.group||previous.business||previous.messengerOrder>0||previous.messengerBody!=null||
           previous.sourceAt<now-86400000||previous.sourceAt>now||stamp.sourceAt<=0||
           previous.preview==stamp.preview||stamp.preview.Length<=previous.preview.Length)return false;
        int slack=stamp.estimated?(stamp.resolution<=60?15000:90000):15000;
        long lo=stamp.sourceAt-slack-(stamp.estimated?1000L*stamp.resolution:0),hi=stamp.sourceAt+slack;
        if(previous.sourceAt<lo||previous.sourceAt>hi||
           thread.Count(i=>i.sourceAt>=lo&&i.sourceAt<=hi&&i.preview==previous.preview)!=1)return false;
        previous.preview=stamp.preview;
        if(previous.preview!=r.preview)previous.messengerBody=Plain(r.preview,512);
        messengerRepaired++;
        return true;
    }
    // Each WebView read drains at most 128 transitions. Authenticate every row
    // against the current inbox, never against a display name alone. The
    // normal two-sample poll remains available if the document was replaced.
    bool CollectMessenger(InboxPage page,List<InboxRow> updates,InboxChanges changes,long now){
        bool changed=watchingMessenger!=page.messengerWatching;
        watchingMessenger=page.messengerWatching;
        if(!watchingMessenger)return changed;
        if(page.messengerDropped>0){
            messengerDiscarded+=Math.Min(10000,page.messengerDropped);changed=true;
        }
        var events=page.messengerEvents;
        if(events==null||events.Count==0)return changed;
        if(events.Count>128){messengerDiscarded+=events.Count;return true;}
        var accepted=new List<InboxRow>();
        foreach(var e in events){
            if(e==null||e.sequence<=lastMessengerSequence||e.sequence>9007199254740991L||e.eventAt<now-90000||e.eventAt>now+1000||
               !e.unread||!e.incoming||e.group||e.business||!MessengerPath(e.id)||e.count<0||e.count>999999||
               String.IsNullOrWhiteSpace(e.title)||e.title.Length>80||String.IsNullOrWhiteSpace(e.preview)||e.preview.Length>1024||
               PlatformLabel("messenger",e.title)||NotificationRules.Reason(e.title,e.preview,false,false)!=null){
                messengerDiscarded++;continue;
            }
            lastMessengerSequence=e.sequence;
            var live=page.rows.Where(r=>r.id==e.id).Take(2).ToArray();
            if(live.Length!=1||live[0].title!=e.title||live[0].group||live[0].business||
               NotificationRules.Reason(live[0].title,live[0].preview,false,false)!=null){
                messengerDiscarded++;continue;
            }
            string key=NotificationHistory.Key(e);
            if(history.Choice("messenger",key)=="ignore"||rows.Any(x=>x.source=="messenger"&&x.threadKey==key&&
               (x.group||x.business||x.ignored=="manual"||x.title!=e.title)))continue;
            e.receivedAt=e.FirstSeenAt=Math.Min(now,e.eventAt);
            e.observedRead=e.Initial=!live[0].unread;
            e.LiveChange=true;e.Avatar=live[0].Avatar;
            // An intermediate preview has no individual platform timestamp.
            // Keep receipt order and avoid assigning it the final row's age.
            if(e.preview!=live[0].preview||e.timestamp!=live[0].timestamp||
               (e.timestamp??"").StartsWith("ago:")){e.timestamp="ago:0";e.resolution=60;}
            accepted.Add(e);
        }
        foreach(var group in accepted.GroupBy(e=>e.id)){
            var end=group.Last();
            var live=page.rows.Single(r=>r.id==end.id);
            if(live.preview==end.preview&&live.unread){
                updates.RemoveAll(r=>r.id==end.id);
                end.count=live.count;
                changes.ConfirmMessenger(live,now);
            }
        }
        updates.InsertRange(0,accepted);
        return true;
    }
}
