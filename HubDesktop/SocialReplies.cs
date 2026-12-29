using System;
using System.Linq;
using System.Text.RegularExpressions;

// Drafts belong to a receipt, never a display name, a live list position, or
// the current chat. Only the owner's visible review can submit a draft.
sealed partial class SocialNotifications {
    const int MaxReply=2000, MaxDraftsPerSource=64;
    internal static bool ValidReply(string text){
        if(text==null)return true;
        if(text.Length>MaxReply)return false;
        for(int i=0;i<text.Length;i++){
            char c=text[i];
            if(Char.IsControl(c)&&c!='\t'&&c!='\n'&&c!='\r')return false;
            if(!Char.IsSurrogate(c))continue;
            if(!Char.IsSurrogatePair(text,i))return false;
            i++;
        }
        return true;
    }
    bool ReplyAllowed(SocialItem item){
        if(item==null||!Enabled(item.source)||item.ignored!=null)return false;
        if(item.source=="messenger")return !AccountMismatch("messenger");
        if(item.source!="instagram")return true;
        if(InstagramUnverified||AccountMismatch("instagram"))return false;
        return item.threadKey==null||!DifferentRecipients(rows.Where(i=>i.source=="instagram"&&i.threadKey==item.threadKey));
    }
    void PrepareReplies(bool agreed){
        var conflicts=rows.Where(i=>i.source=="instagram"&&i.threadKey!=null)
            .GroupBy(i=>i.threadKey).Where(g=>DifferentRecipients(g)).Select(g=>g.Key);
        var blocked=new System.Collections.Generic.HashSet<string>(conflicts);
        var held=new System.Collections.Generic.HashSet<string>(rows.Where(Held).Select(i=>i.source+"/"+i.threadKey));
        foreach(var item in rows){
            bool allow=agreed&&item.ignored==null&&Enabled(item.source)&&!AccountMismatch(item.source)&&
                (item.source!="instagram"||!InstagramUnverified&&!AccountMismatch("instagram")&&!blocked.Contains(item.threadKey));
            if(!allow)item.replySlot=null;
            else if(item.replySlot==null)item.replySlot=Guid.NewGuid().ToString("N");
            item.hasReply=allow&&item.reply!=null;
            item.fbConfirmed=allow&&CurrentFacebook(item);
            item.sendHeld=allow&&item.threadKey!=null&&held.Contains(item.source+"/"+item.threadKey);
        }
    }

    // This result object's public fields form the entire WebView response.
    // A destination and the local copy stay in the native process.
    internal sealed class ReplyResult {
        public string type="hub-reply-v1",request,slot,result="changed",text;
        public int version;
        internal string address,copy,source;
        internal DirectReview session;
        internal bool refresh;
    }
    static readonly Regex Token=new Regex(@"\A[0-9a-f]{32}\z",RegexOptions.CultureInvariant);
    internal string InstagramDestination(SocialItem item,long now){
        long at;
        string state;
        if(!ReplyAllowed(item)||item.source!="instagram"||!item.igConfirmed||!item.direct||
           !rows.Any(i=>i.source=="instagram"&&i.igRoute&&i.threadKey==item.threadKey&&i.igRecipient==item.igRecipient)||
           item.threadKey==null||item.igRecipient==null||history.Error||history.InstagramPaused||
           history.InstagramGroup(item.threadKey)||igAccount!="matched"||!confirmedInstagram.Contains(item.threadKey)||
           item.igRecipient!=PreviewPhotos.InstagramOwner(rows)||!states.TryGetValue("instagram",out state)||state!="ready"||
           !successes.TryGetValue("instagram",out at)||now<at||now-at>=45000||
           !SocialLinks.Known("instagram",item.threadKey))return null;
        var address=SocialLinks.Address("instagram",item.threadKey);
        return SocialSignIn.ExactInstagram(address)?address:null;
    }
    // Format: hub-reply:operation:nonce:slot:version:body. The final field is
    // opaque text, including colons and newlines. It is never parsed as a command.
    internal ReplyResult Reply(string command,bool interactive){
        if(command==null||command.Length>MaxReply+110)return null;
        var fields=command.Split(new[]{':'},6);
        int version;
        if(fields.Length!=6||fields[0]!="hub-reply"||!Token.IsMatch(fields[2])||!Token.IsMatch(fields[3])||
           !Int32.TryParse(fields[4],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out version))return null;
        var action=fields[1];
        var result=new ReplyResult{request=fields[2],slot=fields[3]};
        var item=rows.Find(i=>i.replySlot==result.slot);
        if(!ReplyAllowed(item))return result;
        result.version=item.replyVersion;
        if(action=="load"&&fields[5]==""&&interactive){
            result.result="ok";result.text=item.reply??"";
        }else if(action=="save"){
            string next=String.IsNullOrEmpty(fields[5])?null:fields[5];
            if(!ValidReply(next)){result.result="invalid";return result;}
            if(next!=item.reply){
                if(version!=item.replyVersion)return result;
                if(item.reply==null&&rows.Count(i=>i.source==item.source&&i.reply!=null)>=MaxDraftsPerSource){
                    result.result="limit";return result;
                }
                bool changed=item.reply==null||next==null;
                if(!history.WriteReply(item,next,rows,seen)){result.result="storage";return result;}
                result.version=++item.replyVersion;
                result.refresh=changed;
            }
            result.result="ok";
        }else if(action=="resolve"&&interactive&&version==item.replyVersion&&CheckHold(item,fields[5])){
            result.refresh=true;
            result.result="ok";
        }else if(action=="review"&&interactive&&version==item.replyVersion&&fields[5]==(item.reply??"")){
            result.address=item.source=="messenger"?FacebookDestination(item,Millis()):InstagramDestination(item,Millis());
            if(result.address!=null){
                result.source=item.source;
                result.session=Session(item);
                result.copy=item.reply??"";
                result.result="review";
            }
        }
        return result;
    }
}
