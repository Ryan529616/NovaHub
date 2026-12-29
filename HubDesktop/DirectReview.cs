using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// Locally confirmed actions and user-imported chat rows. No URLs or platform
// identifiers in the owner document, and no automatic retries after a crash.
sealed class HistoryLine {
    public string id,text,quote,delivery,replyTo;
    public string image {get;set;}
    public bool mine;
    public long at;
    internal static bool Valid(List<HistoryLine> lines){
        if(lines==null)return true;
        return lines.Count<=512&&lines.All(m=>m!=null&&m.at>0&&m.at<=253402300799999L&&
            !String.IsNullOrEmpty(m.id)&&m.id.Length<=256&&m.text!=null&&SocialNotifications.ValidReply(m.text)&&
            (m.quote??"").Length<=260&&(m.replyTo??"").Length<=256&&m.replyTo!=m.id&&(String.IsNullOrEmpty(m.image)||m.image.Length<=90000&&
              Regex.IsMatch(m.image,@"\Adata:image/jpeg;base64,[A-Za-z0-9+/]+={0,2}\z"))&&
            new[]{null,"","unknown","submitted","accepted","delivered","read","checked","manual","unsent"}.Contains(m.delivery));
    }
}

sealed class DirectReview {
    internal string title,owner;
    internal bool blocked;
    internal int added,updated,unchanged,full;
    internal Func<string,List<HistoryLine>,bool> apply;
    // A send in this chat still has no confirmed result.
    internal Func<bool> unsettled=()=>false;
    // The saved draft was used up, so its place in the inbox changed.
    internal Action settled=()=>{};
    internal sealed class Check {
        public bool ok {get;set;}
        public int examined {get;set;}
        public string viewer {get;set;}
        public string tail {get;set;}
        public string delivery {get;set;}
        public string receiptId {get;set;}
        public List<HistoryLine> history {get;set;}
    }
    internal static string Script(){
        using(var s=typeof(DirectReview).Assembly.GetManifestResourceStream("hub-visible.js"))
        using(var reader=new StreamReader(s))return reader.ReadToEnd();
    }
}

sealed partial class SocialNotifications {
    readonly Dictionary<string,string> verifiedFacebook=new Dictionary<string,string>();
    string fbViewer;
    bool ObserveFacebook(InboxPage page){
        var next=new Dictionary<string,string>();
        string owner=page.state=="ready"&&page.rows!=null?page.ViewerKey:null;
        if(owner!=null){
            foreach(var group in page.rows.Where(r=>MessengerPath(r.id)).GroupBy(r=>r.id)){
                var r=group.First();
                if(group.Count()!=1||r.group||r.business||r.IsGroup||String.IsNullOrWhiteSpace(r.title)||r.title.Length>80||
                   PlatformLabel("messenger",r.title)||NotificationRules.Reason(r.title,r.preview,false,false)!=null)continue;
                next[NotificationHistory.Key(r)]=r.title;
            }
        }
        bool changed=owner!=fbViewer||next.Count!=verifiedFacebook.Count||next.Any(k=>!verifiedFacebook.ContainsKey(k.Key)||verifiedFacebook[k.Key]!=k.Value);
        verifiedFacebook.Clear();
        foreach(var pair in next)verifiedFacebook[pair.Key]=pair.Value;
        fbViewer=owner;
        return changed;
    }
    bool BindFacebook(){
        bool changed=false;
        foreach(var i in rows.Where(i=>i.source=="messenger"&&i.threadKey!=null&&i.fbOwner==null)){
            string title;
            if(verifiedFacebook.TryGetValue(i.threadKey,out title)&&i.title==title&&i.ignored==null&&!i.group&&!i.business){
                i.fbOwner=fbViewer;changed=true;
            }
        }
        return changed;
    }
    bool CurrentFacebook(SocialItem item){
        string title;
        return item.source=="messenger"&&item.direct&&item.fbOwner!=null&&item.fbOwner==fbViewer&&
            item.threadKey!=null&&verifiedFacebook.TryGetValue(item.threadKey,out title)&&title==item.title&&
            !history.Error&&item.ignored==null&&SocialLinks.Known(item.source,item.threadKey);
    }
    string FacebookDestination(SocialItem i,long now){
        long at;
        if(!CurrentFacebook(i)||!successes.TryGetValue("messenger",out at)||now<at||now-at>=45000||
           rows.Any(r=>r.source==i.source&&r.threadKey==i.threadKey&&(r.group||r.business||r.fbOwner!=null&&r.fbOwner!=i.fbOwner)))return null;
        var url=SocialLinks.Address(i.source,i.threadKey);
        return SocialSignIn.ExactMessenger(url)?url:null;
    }
    static bool HoldState(HistoryLine m){return m.delivery=="unknown"||m.delivery=="submitted";}
    static bool Held(SocialItem i){return i.trail!=null&&i.trail.Any(HoldState);}
    IEnumerable<SocialItem> Peers(SocialItem i){
        return rows.Where(x=>x.source==i.source&&i.threadKey!=null&&x.threadKey==i.threadKey);
    }
    // A late receipt may belong to a different notification for the same
    // chat. Persist the entire source in one replacement, or restore every row.
    bool StoreBatch(Dictionary<SocialItem,List<HistoryLine>> updates,SocialItem consume,bool durable=false){
        if(history.Error||updates.Count==0||updates.Keys.Select(i=>i.source).Distinct().Count()!=1||
           updates.Any(p=>!rows.Contains(p.Key)||!HistoryLine.Valid(p.Value))||
           consume!=null&&!updates.ContainsKey(consume))return false;
        var old=updates.Keys.ToDictionary(i=>i,i=>i.trail);
        string draft=consume==null?null:consume.reply;
        foreach(var p in updates)p.Key.trail=p.Value;
        if(consume!=null)consume.reply=null;
        history.Save(updates.Keys.First().source,rows,seen,durable);
        if(history.Error){
            foreach(var p in old)p.Key.trail=p.Value;
            if(consume!=null)consume.reply=draft;
            return false;
        }
        if(consume!=null){consume.replySlot=null;consume.replyVersion++;}
        return true;
    }
    bool StoreLines(SocialItem i,List<HistoryLine> next,bool consume,bool durable=false){
        return StoreBatch(new Dictionary<SocialItem,List<HistoryLine>>{{i,next}},consume?i:null,durable);
    }
    bool CheckHold(SocialItem i,string decision){
        if(!Held(i)||Peers(i).Count(Held)!=1||i.trail.Count(HoldState)!=1)return false;
        var m=i.trail.Single(HoldState);
        bool sent=decision=="sent:"+m.id;
        if(!sent&&decision!="unsent:"+m.id)return false;
        var next=i.trail.ToList();
        next[next.IndexOf(m)]=new HistoryLine{id=m.id,mine=true,text=m.text,at=m.at,quote=m.quote,
            image=m.image,delivery=sent?"manual":"unsent"};
        return StoreLines(i,next,sent&&i.reply==m.text);
    }
    static int Evidence(string state){
        return state=="read"?3:state=="delivered"?2:state=="accepted"?1:0;
    }
    bool ImportHistory(SocialItem item,string owner,List<HistoryLine> lines,DirectReview report){
        report.added=report.updated=report.unchanged=report.full=0;
        var saved=rows.Where(i=>i.source==item.source&&i.trail!=null).SelectMany(i=>i.trail).ToList();
        int remaining=480-saved.Count,images=1500000-saved.Sum(m=>(m.image??"").Length);
        if(lines==null||lines.Count==0||lines.Count>24||!HistoryLine.Valid(lines))return false;
        var peers=Peers(item).Where(i=>i.ignored==null&&(i.source=="instagram"?i.igRecipient:i.fbOwner)==owner).ToList();
        var updates=new Dictionary<SocialItem,List<HistoryLine>>();
        var ids=new HashSet<string>();
        SocialItem consume=null;
        foreach(var m in lines){
            if(m.at>Millis()+5000||String.IsNullOrWhiteSpace(m.id)||!ids.Add(m.id)||
               !String.IsNullOrEmpty(m.delivery)&&(!m.mine||Evidence(m.delivery)==0))return false;
            string id=NotificationHistory.InstagramMessage(owner,item.threadKey,m.id);
            var matches=peers.Where(x=>x.trail!=null&&x.trail.Any(l=>l.id==id)).ToList();
            if(matches.Count>1)return false;
            if(matches.Count==0&&peers.Any(x=>x.igId==id)){report.unchanged++;continue;}
            var target=matches.FirstOrDefault()??item;
            List<HistoryLine> next;
            if(!updates.TryGetValue(target,out next))next=(target.trail??new List<HistoryLine>()).ToList();
            var line=new HistoryLine{id=id,mine=m.mine,text=m.text,at=m.at,quote=m.quote,image=m.image,delivery=m.delivery};
            if(!String.IsNullOrWhiteSpace(m.replyTo))
                line.replyTo=NotificationHistory.InstagramMessage(owner,item.threadKey,m.replyTo);
            int index=next.FindIndex(l=>l.id==id);
            if(index>=0){
                var old=next[index];
                if(old.mine!=m.mine||old.text!=m.text||old.delivery=="unknown")return false;
                line.at=old.at;
                if(old.replyTo!=null&&line.replyTo!=null&&old.replyTo!=line.replyTo)return false;
                line.replyTo=line.replyTo??old.replyTo;
                if(!String.IsNullOrEmpty(old.image)||(line.image??"").Length>images)line.image=old.image;
                else images-=(line.image??"").Length;
                if(!String.IsNullOrEmpty(old.quote))line.quote=old.quote;
                if(Evidence(old.delivery)>=Evidence(line.delivery))line.delivery=old.delivery;
                if(old.delivery=="submitted"&&Evidence(line.delivery)>0&&target.reply==old.text)consume=target;
                if(line.delivery==old.delivery&&line.replyTo==old.replyTo&&(line.quote??"")==(old.quote??"")&&(line.image??"")==(old.image??"")){
                    report.unchanged++;continue;
                }
                next[index]=line;
                report.updated++;
            }else{
                if(remaining<=0||(line.image??"").Length>images){report.full++;continue;}
                remaining--;images-=(line.image??"").Length;
                next.Add(line);
                report.added++;
            }
            updates[target]=next;
        }
        if(updates.Count==0||!StoreBatch(updates,consume))return false;
        if(consume!=null)report.settled();
        return true;
    }
    DirectReview Session(SocialItem item){
        string slot=item.replySlot,thread=item.threadKey,draft=item.reply,run=null;
        int version=item.replyVersion;
        string owner=item.source=="instagram"?item.igRecipient:item.fbOwner;
        var session=new DirectReview{owner=owner,blocked=Peers(item).Any(Held),unsettled=()=>Peers(item).Any(Held),
            title=item.source=="instagram"?history.InstagramDisplayName(thread)??item.title:item.title};
        session.apply=(action,lines)=>{
            if(!rows.Contains(item)||!ReplyAllowed(item)||item.replySlot!=slot||item.threadKey!=thread||
               (item.source=="instagram"?item.igRecipient:item.fbOwner)!=owner||owner==null)return false;
            if(action=="history")return ImportHistory(item,owner,lines,session);
            var next=(item.trail??new List<HistoryLine>()).ToList();
            if(action=="begin"){
                if(session.blocked||run!=null||item.replyVersion!=version||item.reply!=draft||String.IsNullOrWhiteSpace(draft)||
                   draft.Trim()!=draft||Peers(item).Any(Held)||next.Count>=512||history.Error)return false;
                long now=Millis();
                if(Peers(item).Where(i=>i.trail!=null).SelectMany(i=>i.trail)
                   .Any(m=>m.mine&&m.text==draft&&m.at>now-300000&&m.delivery!="checked"&&m.delivery!="unsent"))return false;
                run=Guid.NewGuid().ToString("N");
                next.Add(new HistoryLine{id=run,mine=true,text=draft,at=now,delivery="unknown"});
                // Send is pressed right after this. After a power cut only this record prevents a second one.
                return StoreLines(item,next,false,true);
            }
            if(run==null)return false;
            int at=next.FindIndex(m=>m.id==run&&HoldState(m));
            if(at<0)return false;
            var old=next[at];
            if(action=="validate")return old.delivery=="unknown"&&item.reply==draft&&item.replyVersion==version&&!history.Error;
            if(action=="submitted"){
                if(old.delivery!="unknown")return false;
                next[at]=new HistoryLine{id=run,mine=true,text=draft,at=old.at,delivery=action};
                return StoreLines(item,next,false);
            }
            if(old.delivery!="submitted"||action!="observed"&&Evidence(action)==0||lines==null||lines.Count!=1||
               lines[0]==null||String.IsNullOrWhiteSpace(lines[0].id)||lines[0].id.Length>256)return false;
            // A fresh run has a GUID. Bind it once to a scoped platform id.
            // A visible echo without a delivery marker does not clear a hold.
            string id=NotificationHistory.InstagramMessage(owner,thread,lines[0].id);
            if(run.Length!=32&&run!=id||Peers(item).Any(i=>i.igId==id||i.trail!=null&&i.trail.Any(m=>m.id==id&&m!=old)))return false;
            bool observed=action=="observed",spent=!observed&&item.reply==draft&&item.replyVersion==version;
            if(observed&&run==id)return true;
            next[at]=new HistoryLine{id=id,mine=true,text=draft,at=old.at,delivery=observed?"submitted":action};
            if(!StoreLines(item,next,spent))return false;
            run=id;
            if(spent)session.settled();
            return true;
        };
        return session;
    }
}

sealed partial class SocialSignIn {
    DirectReview reviewSession;
    string reviewBody,reviewTail,liveViewer;
    long checkedAt;
    int navigation;
    bool readyForReview,busyReview,used;
    Button submit,import;
    CheckBox approve;
    Label reviewNote;
    static long Now(){return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}
    void SetupReview(DirectReview session,string body){
        reviewSession=session;
        reviewBody=body;
        if(session.blocked)copyDraft.Visible=false;
        MinimumSize=new System.Drawing.Size(720,520);
        var strip=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(8,4,8,4)};
        approve=new CheckBox{AutoSize=true,Text="已核對登入帳號、對象和草稿",Visible=body.Length>0&&!session.blocked,Enabled=false,Margin=new Padding(5,9,8,0)};
        submit=new Button{AutoSize=true,Text="確認並送出這一則",Visible=body.Length>0&&!session.blocked,Enabled=false};
        import=new Button{AutoSize=true,Text="保存本頁可辨識的訊息和圖片",Enabled=false};
        reviewNote=new Label{AutoSize=true,Text=session.blocked?"上次傳送待核對。可保存本頁回條，或回 Hub 手動確認。":"僅限目前官方對話",Margin=new Padding(8,9,8,4)};
        strip.Controls.AddRange(new Control[]{approve,submit,import,reviewNote});
        Controls.Add(strip);
        Controls.SetChildIndex(strip,1);
        approve.CheckedChanged+=async delegate{
            submit.Enabled=false;
            reviewTail=liveViewer=null;
            if(!approve.Checked||!OnChat()||busyReview||used)return;
            busyReview=true;
            int epoch=navigation;
            try{
                var sample=await Inspect("probe",epoch);
                if(sample==null||String.IsNullOrEmpty(sample.tail)||sample.tail.Length>24000||!approve.Checked||!OnChat()){
                    approve.Checked=false;reviewNote.Text="未核對到唯一對話或輸入框已有內容。請手動處理。";return;
                }
                reviewTail=sample.tail;liveViewer=sample.viewer;checkedAt=Now();
                reviewNote.Text="已核對「"+reviewSession.title+"」。90 秒內可送出一次。";
                submit.Enabled=true;
            }catch(Exception){if(!IsDisposed){approve.Checked=false;reviewNote.Text="目前無法核對，請手動處理。";}}
            finally{busyReview=false;}
        };
        import.Click+=async delegate{
            if(busyReview||!OnChat())return;
            if(MessageBox.Show(this,"僅保存此頁能核對方向、識別碼和時間的近期訊息、引用與可讀縮圖。會加密存在本機，最多一次 24 則。","保存到 Hub",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            if(!OnChat())return;
            busyReview=true;approve.Checked=false;approve.Enabled=import.Enabled=false;
            try{
                var sample=await Inspect("history",navigation);
                bool ok=sample!=null&&OnChat()&&reviewSession.apply("history",sample.history);
                if(!IsDisposed){
                    if(sample==null||sample.history==null)reviewNote.Text="無法核對此頁，未保存。";
                    else if(ok||reviewSession.unchanged+reviewSession.full==sample.history.Count)
                        reviewNote.Text=String.Format("最近 {0} 則：新增 {1}、更新 {2}、已存 {3}、無法核對 {4}、容量不足 {5}。",
                            sample.examined,reviewSession.added,reviewSession.updated,reviewSession.unchanged,
                            Math.Max(0,sample.examined-sample.history.Count),reviewSession.full);
                    else reviewNote.Text="未保存。請檢查訊息識別、容量或本機儲存狀態。";
                }
            }catch(Exception){if(!IsDisposed)reviewNote.Text="無法保存，請在官方頁面查看。";}
            finally{busyReview=false;if(!IsDisposed){import.Enabled=readyForReview;approve.Enabled=readyForReview&&!used;}}
        };
        submit.Click+=async delegate{
            if(reviewSession.blocked||busyReview||used||!approve.Checked||!OnChat()||liveViewer==null||reviewTail==null)return;
            if(Now()<checkedAt||Now()-checkedAt>=90000){approve.Checked=false;reviewNote.Text="確認已過期，請重新核對。";return;}
            used=busyReview=true;
            int epoch=navigation;
            submit.Enabled=approve.Enabled=import.Enabled=copyDraft.Enabled=false;
            reviewNote.Text="核對中，請勿切換或重送。";
            bool held=false;
            try{
                var probe=await Inspect("probe",epoch);
                if(probe==null||probe.tail!=reviewTail||!OnChat()||epoch!=navigation||!approve.Checked||Now()-checkedAt>=90000||
                   !(held=reviewSession.apply("begin",null)))return;
                var fill=await Inspect("fill",epoch);
                if(fill==null)return;
                await Task.Delay(350);
                if(!OnChat()||epoch!=navigation||!approve.Checked||Now()<checkedAt||Now()-checkedAt>=90000||
                   !reviewSession.apply("validate",null))return;
                var result=await Inspect("commit",epoch);
                if(result==null)return;
                if(!reviewSession.apply("submitted",null))return;
                reviewNote.Text="已按送出，正在等候平台狀態。請勿重送。";
                for(int n=0;n<8;n++){
                    await Task.Delay(650);
                    if(!OnChat()||epoch!=navigation)return;
                    var receipt=await Inspect("track",epoch);
                    if(receipt==null)continue;
                    string state=String.IsNullOrEmpty(receipt.delivery)?"observed":receipt.delivery;
                    if(!reviewSession.apply(state,new List<HistoryLine>{new HistoryLine{id=receipt.receiptId}}))return;
                    if(state=="observed")continue;
                    held=false;
                    reviewNote.Text=receipt.delivery=="read"?"平台顯示已讀。":receipt.delivery=="delivered"?"平台顯示已送達。":"平台顯示已傳送，尚未確認送達。";
                    return;
                }
            }catch(Exception){ /* Keep the encrypted hold across ambiguous browser failures. */ }
            finally{
                busyReview=false;
                if(!IsDisposed){
                    import.Enabled=readyForReview;
                    if(held)reviewNote.Text="結果待核對。請先檢查官方訊息與輸入框，Hub 不會重送。";
                    else if(reviewNote.Text.StartsWith("核對中"))reviewNote.Text="對話已變更或可能重複，已停止。請重新檢查。";
                }
            }
        };
    }
    void SetReviewReady(bool ready){
        if(reviewSession==null)return;
        if(!ready){navigation++;approve.Checked=false;submit.Enabled=false;}
        readyForReview=ready;
        approve.Enabled=ready&&!used&&!busyReview;
        import.Enabled=ready&&!busyReview;
    }
    bool OnChat(){
        var host=dockOwner??this;
        return !IsDisposed&&Visible&&!folded&&host.Visible&&Form.ActiveForm==host&&host.WindowState!=FormWindowState.Minimized&&
            readyForReview&&controller!=null&&SameChat(reviewUrl,controller.CoreWebView2.Source);
    }
    // null when the page gives no usable answer. It may be hidden, so none of the checks for an action apply.
    async Task<bool?> Unsent(){
        var json=new JavaScriptSerializer();
        var query=controller.CoreWebView2.ExecuteScriptAsync(DirectReview.Script()+"("+json.Serialize(new{op="idle",url=reviewUrl})+")");
        if(await Task.WhenAny(query,Task.Delay(5000))!=query)return null;
        var result=json.Deserialize<DirectReview.Check>(await query);
        return result==null?(bool?)null:!result.ok;
    }
    async Task<DirectReview.Check> Inspect(string op,int epoch){
        if(!OnChat()||epoch!=navigation)return null;
        var view=controller.CoreWebView2;
        var json=new JavaScriptSerializer{MaxJsonLength=900000};
        var input=new {op,url=reviewUrl,name=reviewSession.title,viewer=liveViewer,tail=reviewTail,
            text=op=="fill"||op=="commit"||op=="track"?reviewBody:null};
        var raw=await view.ExecuteScriptAsync(DirectReview.Script()+"("+json.Serialize(input)+")");
        if(!OnChat()||epoch!=navigation||raw==null||raw.Length>900000)return null;
        var result=json.Deserialize<DirectReview.Check>(raw);
        return result!=null&&result.ok&&NotificationHistory.Viewer(source,result.viewer)==reviewSession.owner?result:null;
    }
}
