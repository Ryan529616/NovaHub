// Offline fixtures only. Never access the signed-in user's notification store.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Web.Script.Serialization;

using System.Windows.Forms;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
// Runs only from the -Test assembly with a disposable profile and local HTML.
sealed partial class SocialSignIn {
    sealed class DockTest: Form{
    protected override bool ShowWithoutActivation{get{return true;}}
    }
    static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);}
    internal static int TestOfflinePanel(){
        var parent=new DockTest{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-12000,-12000),ClientSize=new Size(2400,960)};
        int result=1;
        parent.Shown+=async delegate{
            try{
                Assert(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("AGENT_HUB_HOME")),"require isolated test home");
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Environment.GetEnvironmentVariable("AGENT_HUB_HOME"),"offline"));
                foreach(var source in new[]{"instagram","messenger"}){
                    var session=new DirectReview{title="Fictional Sam",owner="fake"};
                    string url=source=="instagram"?"https://www.instagram.com/direct/t/11111/":"https://www.facebook.com/messages/t/11111/";
                    using(var panel=new SocialSignIn(source,source,SystemIcons.Application,url,"Fixture draft",session)){
                        // Prevent Shown or BeginInvoke from opening the platform.
                        panel.opening=true;
                        Rectangle area=Rectangle.Empty;
                        Action arrange=()=>area=panel.ArrangeReview(true);
                        panel.DockReview(parent,arrange);
                        await Task.Delay(80);
                        Assert(panel.Visible&&panel.Parent==parent&&!panel.TopLevel&&panel.Docked,"embedded");
                        Assert(area.Width>0&&panel.Left==area.Right&&panel.Right==parent.ClientSize.Width,"side bounds");
                        var page=panel.page;
                        var ctrl=await env.CreateCoreWebView2ControllerAsync(page.Handle);
                        panel.controller=ctrl;
                        ctrl.Bounds=page.ClientRectangle;
                        var web=ctrl.CoreWebView2;
                        web.Settings.AreHostObjectsAllowed=false;web.Settings.IsWebMessageEnabled=false;
                        int external=0;
                        web.NavigationStarting+=(o,e)=>{if(e.Uri.StartsWith("http",StringComparison.OrdinalIgnoreCase)){e.Cancel=true;external++;}};
                        var nav=new TaskCompletionSource<bool>();
                        web.NavigationCompleted+=(o,e)=>nav.TrySetResult(e.IsSuccess);
                        web.NavigateToString("<html><title>Fictional only</title><body><textarea>keep me</textarea></body></html>");
                        await Task.WhenAny(nav.Task,Task.Delay(7000));
                        Assert(nav.Task.IsCompleted&&nav.Task.Result&&page.Height>200,"offline controller");
                        var buttons=panel.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).ToList();
                        var send=buttons.Single(b=>b.Text.Contains("確認並送出"));
                        var box=panel.approve;
                        Assert(!send.Enabled&&!box.Enabled,"approval starts off");
                        buttons.Single(b=>b.Text=="展開").PerformClick();
                        Assert(area.Width==0&&panel.Width==2400,"expand");
                        buttons.Single(b=>b.Text=="並排").PerformClick();
                        int epoch=panel.navigation;
                        buttons.Single(b=>b.Text=="收合").PerformClick();
                        Assert(!panel.Visible&&!ctrl.IsVisible&&area.Top>0&&area.Width==2400,"fold");
                        Assert(panel.navigation>epoch,"stale approval invalidated");
                        var back=panel.resume;
                        back.PerformClick();
                        Assert(panel.Visible&&ctrl.IsVisible&&area.Width>0,"resume");
                        parent.ClientSize=new Size(720,640);arrange();
                        Assert(area.Width==0&&panel.Width==720&&page.Height>=160,"narrow");
                        panel.ArrangeReview(false);Assert(!ctrl.IsVisible,"tray");
                        parent.ClientSize=new Size(2400,960);arrange();
                        Assert(await web.ExecuteScriptAsync("document.querySelector('textarea').value")=="\"keep me\""&&external==0,"draft retained, no external navigation");
                        bool? paused=null;
                        panel.PauseChanged=on=>paused=on;panel.awayLimit=0;
                        panel.ArrangeReview(false);panel.LetGo();
                        for(int n=0;n<80&&paused==null;n++)await Task.Delay(100);
                        Assert(paused==true&&panel.Paused&&!panel.IsDisposed,"a hidden chat with text in it stays, and says so");
                        arrange();Assert(paused==false&&!panel.Paused,"coming back ends the pause");
                        bool closed=false;panel.FormClosed+=(o,e)=>closed=true;
                        buttons.Single(b=>b.Text=="關閉對話").PerformClick();
                        Assert(closed&&back.IsDisposed&&panel.controller==null,"close and release");
                        Console.WriteLine("PASS "+source+" real embedded WinForms/WebView2 with offline HTML, side, expand, fold, resume, tray, narrow, draft, disposal");
                    }
                }
                result=0;
            }catch(Exception e){Console.WriteLine(e.ToString());}
            finally{parent.Close();}
        };
        Application.Run(parent);
        return result;
    }
    // No browser and nothing on screen: only the rules for a chat that was left folded or in the tray.
    internal static void CheckLetGo(){
        Exception error=null;
        // Forms install their own synchronization context, so they get their own thread.
        var thread=new System.Threading.Thread(()=>{
            try{
                using(var parent=new Form{ShowInTaskbar=false,ClientSize=new Size(1600,900)}){
                    var handle=parent.Handle;
                    foreach(bool held in new[]{false,true}){
                        bool hold=held;
                        var session=new DirectReview{title="Fictional Sam",owner="fake",unsettled=()=>hold};
                        var panel=new SocialSignIn("messenger","Messenger",SystemIcons.Application,"https://www.facebook.com/messages/t/11111/","",session);
                        panel.opening=true;
                        handle=panel.Handle;
                        var pauses=new List<bool>();
                        panel.PauseChanged=on=>pauses.Add(on);
                        bool closed=false;panel.FormClosed+=(o,e)=>closed=true;
                        panel.DockReview(parent,()=>panel.ArrangeReview(true));
                        panel.awayLimit=0;
                        panel.LetGo();Assert(!closed&&pauses.Count==0,"a chat in view is left alone");
                        panel.awayLimit=600000;panel.ArrangeReview(false);
                        panel.LetGo();Assert(!closed&&pauses.Count==0,"ten minutes first");
                        panel.awayLimit=0;panel.LetGo();
                        Assert(closed!=held&&panel.Paused==held&&pauses.Count==(held?1:0),"closes when nothing is unsent, else pauses");
                        if(!held)continue;
                        panel.LetGo();Assert(pauses.Count==1,"says it once");
                        panel.ArrangeReview(true);Assert(!panel.Paused&&!pauses.Last(),"coming back ends the pause");
                        hold=false;panel.ArrangeReview(false);panel.LetGo();
                        Assert(closed,"closes after the send is settled");
                    }
                }
            }catch(Exception e){error=e;}
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);thread.Start();thread.Join();
        if(error!=null)throw error;
    }
}

static class SocialNotificationsTest {
    static void Check(bool pass,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){
        if(!pass){Console.Error.WriteLine("Failure at line "+line);throw new Exception("Social notification regression at "+line);}
    }
    static SocialItem[] Notices(SocialNotifications f){
        var j=new JavaScriptSerializer();
        var packet=j.Deserialize<System.Collections.Generic.Dictionary<string,object>>(j.Serialize(f.Packet(false)));
        return j.ConvertToType<SocialItem[]>(packet["items"]);
    }
    static string DraftCommand(string action,SocialItem item,int version=0,string text=""){
        return "hub-reply:"+action+":"+Guid.NewGuid().ToString("N")+":"+item.replySlot+":"+version+":"+text;
    }
    static void CheckDirectReview(string folder){
        foreach(int dpi in new[]{96,120,144,192}){
            var size=new Size(1200*dpi/96,720*dpi/96);
            var side=SocialSignIn.OwnerArea(size,dpi,false,false);
            Check(side.Width>=440*dpi/96&&side.Width<=580*dpi/96&&side.Height==size.Height);
            Check(SocialSignIn.OwnerArea(size,dpi,false,true).Width==0);
            Check(SocialSignIn.OwnerArea(new Size(740,560),dpi,false,false).Width==0);
            var back=SocialSignIn.OwnerArea(size,dpi,true,false);
            Check(back.Top>0&&back.Bottom==size.Height&&back.Width==size.Width);
        }
        Console.WriteLine("PASS docked, full-width and collapsed review panels at four DPI scales");
        var f=new SocialNotifications(folder);
        var batch=new SocialNotifications.Snapshot();
        var now=DateTimeOffset.UtcNow;
        string id="/messages/e2ee/t/123456789";
        var r=new InboxRow{id=id,title="Sam",preview="fixture"};
        var x=SocialNotifications.Item("messenger",124,now,new[]{"Sam","fixture"});
        x.threadKey=NotificationHistory.Key(r);batch.items.Add(x);
        f.Apply(batch);
        var changes=new InboxChanges();
        string account=NotificationHistory.Viewer("messenger","12345678");
        Action<string,bool> observe=(viewer,twice)=>{
            var p=new InboxPage{state="ready",ViewerKey=viewer,rows=new List<InboxRow>{r}};
            if(twice)p.rows.Add(r);
            f.Accept("messenger",p,changes,b=>{});
        };
        observe(account,true);Check(!Notices(f).Single().fbConfirmed);
        observe(account,false);
        var first=Notices(f).Single();
        Check(first.fbConfirmed&&f.Reply(DraftCommand("save",first,0,"draft"),true).result=="ok");
        var call=DraftCommand("review",first,1,"draft");
        var result=f.Reply(call,true);
        Check(result.session!=null&&result.address=="https://www.facebook.com"+id+"/"&&result.session.owner==account);
        Check(!new JavaScriptSerializer().Serialize(result).Contains("draft"));
        Check(!SocialSignIn.SameChat(result.address,result.address+"?extra=1"));
        Check(result.session.apply("history",new List<HistoryLine>{new HistoryLine{id="raw-visible-id",text="history",mine=true,at=now.ToUnixTimeMilliseconds()}}));
        Check(!result.session.apply("history",new List<HistoryLine>{new HistoryLine{id="raw-visible-id",text="history",mine=true,at=now.ToUnixTimeMilliseconds()}}));
        Check(!new JavaScriptSerializer().Serialize(f.Packet(false)).Contains("raw-visible-id"));
        long when=now.ToUnixTimeMilliseconds();
        Func<string,List<HistoryLine>> proof=raw=>new List<HistoryLine>{new HistoryLine{id=raw}};
        Func<string,string,List<HistoryLine>> echo=(raw,state)=>new List<HistoryLine>{
            new HistoryLine{id=raw,mine=true,text="draft",at=when,delivery=state}};
        Func<List<HistoryLine>> saved=()=>{
            var j=new JavaScriptSerializer();
            var packet=j.Deserialize<Dictionary<string,object>>(j.Serialize(f.Packet(false)));
            var row=j.ConvertToType<Dictionary<string,object>[]>(packet["items"]).Single();
            return j.ConvertToType<List<HistoryLine>>(row["exchanges"]);
        };
        for(int page=0;page<3;page++){
            var window=Enumerable.Range(page*20,24).Select(n=>new HistoryLine{id="fixture-"+n,text="page "+n,replyTo=n==1?"fixture-0":null,at=when}).ToList();
            Check(result.session.apply("history",window)&&result.session.added==(page==0?24:20));
            Check(!result.session.apply("history",window)&&result.session.unchanged==24);
        }
        Check(saved().Count==65);
        Check(saved().Single(m=>m.text=="page 1").replyTo==saved().Single(m=>m.text=="page 0").id);
        Check(!new JavaScriptSerializer().Serialize(f.Packet(false)).Contains("fixture-0"));
        f.ResetSource("messenger");
        f.Accept("messenger",InboxPage.Failed("review"),changes,b=>{});
        Check(!Notices(f).Single().fbConfirmed);
        Check(result.session.apply("begin",null)&&!result.session.apply("begin",null));
        Check(result.session.apply("validate",null)&&!result.session.apply("read",proof("too-early")));
        Check(result.session.apply("submitted",null)&&Notices(f).Single().sendHeld);
        f=new SocialNotifications(folder);
        observe(account,false);
        var resumed=Notices(f).Single();
        Check(resumed.sendHeld&&resumed.hasReply);
        var review=f.Reply(DraftCommand("review",resumed,0,"draft"),true);
        Check(!review.session.apply("begin",null));
        Check(review.session.blocked);
        var pending=saved().Single(m=>m.delivery=="submitted");
        Check(f.Reply(DraftCommand("resolve",resumed),true).result=="changed");
        Check(f.Reply(DraftCommand("resolve",resumed,0,"sent:wrong"),true).result=="changed");
        var release=DraftCommand("resolve",resumed,0,"unsent:"+pending.id);
        Check(f.Reply(release,false).result=="changed"&&f.Reply(release,true).result=="ok");
        Check(!review.session.apply("begin",null)&&saved().Any(m=>m.delivery=="unsent"));
        review=f.Reply(DraftCommand("review",resumed,0,"draft"),true);
        Check(review.session.apply("begin",null)&&review.session.apply("submitted",null));
        Check(!review.session.apply("submitted",null)&&!review.session.apply("delivered",null));
        Check(!review.session.apply("read",proof("raw-visible-id"))&&f.Reply(release,true).result=="changed");
        Check(review.session.apply("observed",proof("late-id"))&&!review.session.apply("read",proof("wrong-id")));
        Check(!new JavaScriptSerializer().Serialize(f.Packet(false)).Contains("late-id"));
        f=new SocialNotifications(folder);
        observe(account,false);
        resumed=Notices(f).Single();
        review=f.Reply(DraftCommand("review",resumed,0,"draft"),true);
        Check(resumed.sendHeld&&review.session.apply("history",echo("other-id","delivered")));
        Check(Notices(f).Single().sendHeld&&Notices(f).Single().hasReply);
        var temp=new NotificationHistory(folder).FileFor("messenger")+".new";
        Directory.CreateDirectory(temp);
        try{
            Check(!review.session.apply("history",echo("late-id","accepted")));
            Check(Notices(f).Single().sendHeld&&Notices(f).Single().hasReply);
        }finally{Directory.Delete(temp);}
        f=new SocialNotifications(folder);
        observe(account,false);
        resumed=Notices(f).Single();
        review=f.Reply(DraftCommand("review",resumed,0,"draft"),true);
        Check(review.session.apply("history",echo("late-id","accepted"))&&review.session.updated==1);
        var updated=f.Reply(DraftCommand("review",Notices(f).Single(),1),true).session;
        Check(updated!=null);
        for(int page=0;page<18;page++){
            var window=Enumerable.Range(page*24,24).Select(n=>new HistoryLine{id="cap-"+n,text="capacity "+n,at=when}).ToList();
            Check(updated.apply("history",window));
        }
        Check(saved().Count==480&&updated.full>0);
        Check(updated.apply("history",echo("late-id","delivered").Concat(echo("extra","accepted")).ToList())&&updated.full==1);
        Check(updated.apply("history",echo("late-id","read")));
        Check(!updated.apply("history",echo("late-id","accepted"))&&saved().Count(m=>m.delivery=="read")==1);
        Check(!updated.apply("history",echo("late-id","read").Concat(echo("late-id","read")).ToList()));
        Console.WriteLine("PASS overlapping history pages, exact manual release, disk rollback, delayed receipt after restart and no downgrade");
        var done=Notices(f).Single();
        Check(!done.sendHeld&&!done.hasReply);
        Check(f.Reply(DraftCommand("save",done,1,"draft"),true).result=="ok");
        Check(!f.Reply(DraftCommand("review",done,2,"draft"),true).session.apply("begin",null));
        Check(f.Reply(DraftCommand("save",done,2,"manual check"),true).result=="ok");
        var manual=f.Reply(DraftCommand("review",done,3,"manual check"),true).session;
        Check(manual.apply("begin",null));
        string manualId=saved().Single(m=>m.delivery=="unknown").id;
        Check(f.Reply(DraftCommand("save",done,3,"next draft"),true).result=="ok");
        Check(!manual.apply("validate",null));
        Check(f.Reply(DraftCommand("resolve",done,4,"sent:"+manualId),true).result=="ok");
        Check(f.Reply(DraftCommand("load",done),true).text=="next draft"&&saved().Any(m=>m.delivery=="manual"));
        observe(NotificationHistory.Viewer("messenger","99999999"),false);
        Check(f.AccountMismatch("messenger")&&Notices(f).Single().replySlot==null&&f.Command("recheck-messenger"));
        Check(!Notices(f).Single().fbConfirmed&&f.Reply(DraftCommand("review",done,2,"draft"),true).address==null);
        observe(account,false);
        f.Accept("messenger",InboxPage.Failed("offline"),changes,b=>{});
        Check(!Notices(f).Single().fbConfirmed);
        Check(!DirectReview.Script().Contains("fetch("));
        Check(f.Command("toggle:messenger"));
        Console.WriteLine("PASS Messenger exact personal route, viewer mismatch, dedup, encrypted crash hold, one-use approval and confirmed status");
    }
    static void CheckSnapshotLock(string folder){
        string file=Path.Combine(folder,"fake-snapshot"),temp=file+".new";
        File.WriteAllText(file,"old");File.WriteAllText(temp,"new");
        bool failed=false;
        using(var held=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
            try{NotificationHistory.CommitSnapshot(temp,file);}
            catch(IOException){failed=true;}
        }
        Check(failed&&File.ReadAllText(file)=="old"&&File.ReadAllText(temp)=="new");
        using(var held=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
            var release=new System.Threading.Thread(()=>{System.Threading.Thread.Sleep(20);held.Dispose();});
            release.Start();
            try{NotificationHistory.CommitSnapshot(temp,file);}finally{release.Join();}
        }
        Check(!File.Exists(temp)&&File.ReadAllText(file)=="new");
        File.Delete(file);
        Console.WriteLine("PASS snapshot replacement after a short sharing conflict, long conflict preserves the old file");
    }
    static void CheckReplies(string folder){
        var feed=new SocialNotifications(folder);
        var clock=DateTimeOffset.UtcNow.AddMinutes(1);
        var batch=new SocialNotifications.Snapshot();
        int n=0;
        foreach(var source in SocialNotifications.Sources){
            foreach(var id in new[]{"first","second"}){
                var x=SocialNotifications.Item(source,(uint)++n,clock.AddSeconds(n),new[]{"Sam","preview "+n});
                x.threadKey=NotificationHistory.Key(new InboxRow{id=id});
                batch.items.Add(x);
            }
        }
        feed.Apply(batch);
        var shown=Notices(feed);
        Check(shown.Length==8&&shown.All(i=>!i.hasReply)&&shown.Select(i=>i.replySlot).Distinct().Count()==8);
        const string body="local only:1\nsocial:open:untrusted\n週末見 ☕";
        string old=DraftCommand("save",shown[0],0,"changed");
        foreach(var i in shown){
            var save=feed.Reply(DraftCommand("save",i,0,body+i.key),true);
            Check(save.result=="ok"&&save.version==1&&save.text==null);
            Check(feed.Reply(DraftCommand("load",i),true).text==body+i.key);
            Check(feed.Reply(DraftCommand("load",i),false).text==null);
            Check(feed.Reply(DraftCommand("review",i,1,body+i.key),true).address==null);
        }
        Check(feed.Reply(old,true).result=="changed");
        Check(feed.Reply("hub-reply:save:bad",true)==null);
        Check(feed.Reply(DraftCommand("save",shown[0],1,new String('a',2001)),true).result=="invalid");
        Check(feed.Reply(DraftCommand("save",shown[0],1,"a\0b"),true).result=="invalid");
        Check(!SocialNotifications.ValidReply("a\ud800"));
        var serializer=new JavaScriptSerializer();
        Check(!serializer.Serialize(feed.Packet(false)).Contains("local only")&&feed.Unread==8);
        Check(!serializer.Serialize(feed.StorageUsage()).Contains("local only"));
        foreach(var s in SocialNotifications.Sources)
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(new NotificationHistory(folder).FileFor(s))).Contains("local only"));
        feed=new SocialNotifications(folder);
        Check(feed.Reply(old,true).result=="changed");
        foreach(var i in Notices(feed))Check(i.hasReply&&feed.Reply(DraftCommand("load",i),true).text==body+i.key);
        var one=Notices(feed).First(i=>i.source=="line");
        Check(feed.Command("read")&&feed.Unread==0);
        Check(feed.Reply(DraftCommand("save",one,0,""),false).result=="ok");
        var packet=serializer.Deserialize<Dictionary<string,object>>(serializer.Serialize(feed.Packet(false)));
        Check(feed.Clean("read","line",(int)packet["revision"])=="ok");
        var left=Notices(new SocialNotifications(folder));
        Check(left.Length==7&&left.All(i=>i.hasReply)&&!left.Any(i=>i.key==one.key));
        var last=Notices(feed).Single(i=>i.source=="line");
        var tmp=new NotificationHistory(folder).FileFor("line")+".new";
        Directory.CreateDirectory(tmp);
        Check(feed.Reply(DraftCommand("save",last,0,"write failure"),true).result=="storage");
        Check(feed.Reply(DraftCommand("load",last),true).text==body+last.key);
        Directory.Delete(tmp);
        Check(feed.Reply(DraftCommand("save",last,0,"retry"),true).version==1);
        Check(feed.Command("rule:ignore:"+last.key));
        Check(feed.Reply(DraftCommand("load",last),true).text==null);
        Check(feed.Command("toggle:line")&&!Notices(new SocialNotifications(folder)).Any(i=>i.source=="line"));
        feed.Apply(new SocialNotifications.Snapshot{state="denied"});
        Check(feed.Count==6);
        var replay=new SocialNotifications.Snapshot();
        foreach(var i in batch.items.Where(i=>i.source!="line"))replay.items.Add(i);
        feed.Apply(replay);
        Check(feed.Count==6&&Notices(feed).All(i=>i.hasReply));
        Check(feed.Reply(DraftCommand("save",last,1,"stale"),true).result=="changed");
        foreach(var s in SocialNotifications.Sources)new NotificationHistory(folder).Clear(s);
        File.Delete(Path.Combine(folder,"social-disabled.txt"));Directory.Delete(folder);
        Console.WriteLine("PASS encrypted receipt drafts on 4 sources, stale write, denied load, cleanup, write rollback, no auto-open or read");
    }
    static void CheckInboxChoices(string folder){
        var feed=new SocialNotifications(folder);
        var clock=DateTimeOffset.UtcNow.AddMinutes(1);
        long when=clock.AddMinutes(45).ToUnixTimeMilliseconds();
        var id=NotificationHistory.Key(new InboxRow{id="/messages/t/777"});
        Func<string,int,SocialItem> make=(source,n)=>{
            var entry=SocialNotifications.Item(source,(uint)n,clock.AddSeconds(n),new[]{"Same title","fixture "+n});
            entry.threadKey=id;
            return entry;
        };
        Func<SocialItem,bool> live=item=>{
            var batch=new SocialNotifications.Snapshot();
            batch.items.Add(item);return feed.Apply(batch);
        };
        var m=make("messenger",1);
        Check(live(m)&&feed.Command("pin:"+m.key)&&feed.Command("mute:"+m.key));
        Check(feed.Command("remind:"+m.key+":"+when));
        foreach(var bad in new[]{"mute:missing","pin:"+m.key+":1","remind:"+m.key,
            "remind:"+m.key+":-1","remind:"+m.key+":253402300800000","remind:"+m.key+":1:2",
            "remind:"+m.key+": 1","remind:"+m.key+":1\0","remind:"+m.key+":x"})Check(!feed.Command(bad));
        var second=make("messenger",2);second.key="inbox-"+Guid.NewGuid().ToString("N");
        Check(!live(second)&&feed.Unread==2&&feed.UnreadFor("messenger")==2);
        Check(feed.NewAlerts("messenger").Length==0&&feed.Note(second.key)==null);
        var socialJson=new JavaScriptSerializer().Serialize(feed.Packet(true,true));
        Check(socialJson.Contains("\"arrival\":null")&&socialJson.Contains("\"pop\":false")&&!socialJson.Contains(id));
        Check(live(make("threads",3))&&!Notices(feed).Single(x=>x.source=="threads").muted);
        var other=make("messenger",4);other.threadKey=NotificationHistory.Key(new InboxRow{id="different"});
        other.key="inbox-"+Guid.NewGuid().ToString("N");
        var later=make("messenger",5);later.key="inbox-"+Guid.NewGuid().ToString("N");
        var mixed=new SocialNotifications.Snapshot();mixed.items.Add(later);mixed.items.Add(other);
        Check(feed.Apply(mixed)&&feed.NewAlerts("messenger").SequenceEqual(new[]{other.key})&&feed.Unread==5&&feed.Note(other.key).text=="fixture 4");
        Check(new JavaScriptSerializer().Serialize(feed.Packet(true,true)).Contains("\"arrival\":\""+other.key+"\""));
        feed=new SocialNotifications(folder);
        Check(Notices(feed).Count(x=>x.pinned&&x.muted&&x.remindAt==when)==3&&feed.Unread==5);
        Check(feed.Command("read:"+m.key)&&feed.Command("remind:"+later.key+":1"));
        Check(Notices(new SocialNotifications(folder)).Count(x=>x.remindAt==1)==3);
        Check(feed.Command("remind:"+m.key+":0")&&feed.Command("pin:"+second.key)&&feed.Command("mute:"+later.key));
        Check(Notices(new SocialNotifications(folder)).All(x=>!x.pinned&&!x.muted&&x.remindAt==0));
        var one=make("line",1);one.threadKey=null;
        var two=make("line",2);two.threadKey=null;
        Check(live(one)&&feed.Command("mute:"+one.key)&&live(two));
        Check(Notices(new SocialNotifications(folder)).Single(x=>x.muted).key==one.key);
        var loose=make("instagram",5);loose.threadKey=null;
        Check(live(loose)&&feed.Command("mute:"+loose.key));
        var identified=make("instagram",5);
        identified.igRoute=true;identified.igRecipient=NotificationHistory.InstagramAccount("1234567");
        Check(!live(identified));
        var peer=make("instagram",6);peer.igRoute=true;peer.igRecipient=identified.igRecipient;
        Check(!live(peer)&&Notices(new SocialNotifications(folder)).Count(x=>x.source=="instagram"&&x.muted)==2);
        var a=make("instagram",7);a.igRoute=true;a.igRecipient=NotificationHistory.InstagramAccount("1234567");
        var b=make("instagram",8);b.igRoute=true;b.igRecipient=NotificationHistory.InstagramAccount("2345678");
        Check(!live(a)&&feed.Command("pin:"+a.key)&&live(b));
        var saved=Notices(new SocialNotifications(folder));
        Check(saved.Count(x=>x.pinned)==3&&!saved.Single(x=>x.key==b.key).muted&&!saved.Single(x=>x.key==b.key).pinned);
        Check(!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains(a.igRecipient));
        var history=new NotificationHistory(folder);
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(history.FileFor("instagram"))).Contains("pinned"));
        Check(feed.Command("toggle:instagram")&&!File.Exists(history.FileFor("instagram"))&&!feed.Command("pin:"+a.key));
        Check(feed.Command("toggle:instagram")&&live(make("instagram",9)));
        Check(!Notices(new SocialNotifications(folder)).Any(x=>x.pinned));
        foreach(var source in SocialNotifications.Sources)history.Clear(source);
        File.Delete(Path.Combine(folder,"social-disabled.txt"));Directory.Delete(folder);
        Console.WriteLine("PASS inbox choices encrypted per origin, recipient, thread or receipt; mute keeps unread and isolates a mixed arrival; due reminders survive restart and source cleanup");
    }
    static void CheckOwnerChoice(string folder){
        // A new copy reads nothing until the owner switches a source on, and keeps that choice.
        Directory.CreateDirectory(folder);
        var feed=new SocialNotifications(folder,true);
        Check(SocialNotifications.Sources.All(x=>!feed.Enabled(x)));
        Check(feed.Command("toggle:line")&&feed.Enabled("line")&&!feed.Enabled("instagram"));
        var again=new SocialNotifications(folder,true);
        Check(again.Enabled("line")&&!again.Enabled("messenger"));
        var packet=new JavaScriptSerializer().Serialize(again.Packet(false,false,false,"line"));
        Check(packet.Contains("\"agreed\":false")&&packet.Contains("\"signing\":\"line\""));
        // The sign-in window stays on the platform's own addresses.
        foreach(var source in new[]{"instagram","messenger","threads"})Check(SocialSignIn.Allowed(source,SocialSignIn.Home(source)));
        Check(SocialSignIn.Allowed("instagram","https://www.facebook.com/login/"));
        foreach(var bad in new[]{"http://www.instagram.com/","https://www.instagram.com.evil.test/","https://user@www.instagram.com/",
            "https://www.instagram.com:8443/","https://example.com/","javascript:alert(1)",""})Check(!SocialSignIn.Allowed("instagram",bad));
        Check(!SocialSignIn.Allowed("messenger","https://www.instagram.com/")&&!SocialSignIn.Allowed("instagram","https://www.threads.com/"));
        using(var icon=(Icon)SystemIcons.Application.Clone())using(var window=new LinePairing(icon)){
            Func<string,string,object,System.Collections.Generic.Dictionary<string,object>> say=(status,key,value)=>{
                var m=new System.Collections.Generic.Dictionary<string,object>{{"status",status}};if(key!=null)m[key]=value;return m;};
            string pixel;
            using(var b=new Bitmap(8,8))using(var m=new MemoryStream()){b.Save(m,ImageFormat.Png);pixel=Convert.ToBase64String(m.ToArray());}
            window.Stage(say("QR","image",pixel));Check(window.Showing=="QR");
            window.Stage(say("PIN","code","1234"));Check(window.Showing=="1234");
            window.Stage(say("SCAN_EXPIRED",null,null));Check(window.Showing==""&&!window.Paired);
            window.Stage(say("PAIRED",null,null));Check(window.Paired);
        }
        foreach(var source in SocialNotifications.Sources)new NotificationHistory(folder).Clear(source);
        File.Delete(Path.Combine(folder,"social-disabled.txt"));
        Directory.Delete(folder,true);
    }
    static void CheckProfiles(string folder){
        Check(SocialBadges.Styles(folder)=="");
        var badges=Directory.CreateDirectory(Path.Combine(folder,"badges")).FullName;
        using(var square=new Bitmap(32,32))square.Save(Path.Combine(badges,"line.png"),ImageFormat.Png);
        using(var wide=new Bitmap(32,16))wide.Save(Path.Combine(badges,"threads.png"),ImageFormat.Png);
        File.WriteAllText(Path.Combine(badges,"messenger.png"),"bad image");
        string style=SocialBadges.Styles(folder);
        Check(style.Contains(".sender.line>i::after")&&style.Contains("data:image/png;base64,")&&
              !style.Contains("messenger")&&!style.Contains("threads")&&!style.Contains("instagram")&&!style.Contains(folder));
        Console.WriteLine("PASS local badge PNG, absent and invalid artwork fallback, no image path in CSS");
        var local=Directory.CreateDirectory(Path.Combine(folder,"own")).FullName;
        var relay=Path.Combine(folder,"relay");
        var profiles=new SocialProfiles(local,relay);
        foreach(var name in new[]{"Messenger","Threads","Instagram"}){
            string source=name.ToLowerInvariant(),own=Path.Combine(local,name);
            string other=Path.Combine(source=="messenger"?relay:Path.Combine(relay,"Meta"),name,"WebView");
            Directory.CreateDirectory(Path.Combine(other,"EBWebView","Default"));
            string sentinel=Path.Combine(other,"keep");
            File.WriteAllText(sentinel,"fixture");
            Check(!profiles.Shared(source)&&profiles.Folder(source)==own);
            File.WriteAllText(Path.Combine(local,name+".use-relay"),"");
            Check(profiles.Shared(source)&&profiles.Folder(source)==other);
            profiles.Forget(source);
            Check(File.Exists(sentinel)&&!profiles.Shared(source)&&profiles.Folder(source)==own);
            Directory.CreateDirectory(own);
            profiles.Forget(source);
            Check(!Directory.Exists(own)&&File.Exists(sentinel));
        }
        Directory.Delete(folder,true);
        Console.WriteLine("PASS independent profiles, explicit Relay opt-in and disconnect without deleting Relay");
    }
    static void CheckInboxPhotos(string folder,string first,string fresh){
        foreach(string source in new[]{"threads","messenger"}){
            var dir=Path.Combine(folder,source);
            var feed=new SocialNotifications(dir);
            var changes=new InboxChanges();
            var row=new InboxRow{id="/messages/t/123",title="Sam",preview="example",incoming=true,timestamp="ago:7200"};
            var page=new InboxPage{state="ready",rows=new List<InboxRow>{row}};
            Action poll=()=>feed.Accept(source,page,changes,p=>Check(!p));
            poll();poll();
            var item=Notices(feed).Single();
            Check(item.avatar==null&&item.listOnly);
            var wrong=new InboxRow{id="/messages/t/124",title=row.title,preview="other",Avatar=fresh};
            page.rows.Add(wrong);poll();Check(Notices(feed).Single().avatar==null);
            wrong.id=row.id;poll();Check(Notices(feed).Single().avatar==null);
            page.rows.Remove(wrong);
            row.Avatar=first;poll();
            var file=Path.Combine(dir,source+"-preview-photos.bin");
            Check(Notices(feed).Single().avatar==first&&File.Exists(file));
            var encrypted=File.ReadAllBytes(file);
            Check(!Encoding.UTF8.GetString(encrypted).Contains("data:image"));
            var mismatch=new SocialItem{key=item.key,source=source,threadKey=NotificationHistory.Key(new InboxRow{id="other"})};
            new PreviewPhotos(dir,source).Restore(new[]{mismatch});
            Check(mismatch.avatar==null);
            feed=new SocialNotifications(dir);changes=new InboxChanges();
            Check(Notices(feed).Single().avatar==first&&feed.Unread==0);
            poll();Check(encrypted.SequenceEqual(File.ReadAllBytes(file)));
            row.Avatar=null;row.preview="later";row.timestamp="ago:60";poll();poll();
            Check(feed.Count==2&&Notices(new SocialNotifications(dir)).Single(i=>i.preview=="later").avatar==first);
            row.unread=true;row.count=1;changes=new InboxChanges();poll();poll();
            Check(feed.Count==2&&!Notices(feed).Single(i=>i.preview=="later").listOnly&&Notices(new SocialNotifications(dir)).All(i=>i.avatar==first));
            row.Avatar=fresh;poll();
            Check(Notices(new SocialNotifications(dir)).Count(i=>i.avatar==fresh)==2&&feed.Unread==0);
            Check(feed.Command("toggle:"+source)&&!File.Exists(file));
            Check(feed.Command("toggle:"+source)&&Notices(new SocialNotifications(dir)).Length==0);
        }
        Directory.Delete(folder,true);
        Console.WriteLine("PASS Threads and Messenger late photos, duplicate IDs, exact encrypted restore, change and revocation");
    }
    static void CheckInstagramPhotos(string folder,string first,string fresh){
        var owner=NotificationHistory.InstagramAccount("123456");
        var other=NotificationHistory.InstagramAccount("234567");
        var r=new InboxRow{id="/direct/t/68342",title="Sam",preview="hello",incoming=true,timestamp="ago:7200"};
        var page=new InboxPage{state="ready",ViewerKey=owner,rows=new List<InboxRow>{r}};
        var changes=new InboxChanges();
        var feed=new SocialNotifications(folder);
        var anchor=SocialNotifications.Item("instagram",51,DateTimeOffset.UtcNow.AddDays(-2),new[]{"Instagram","receipt"});
        anchor.igRoute=true;anchor.igRecipient=owner;
        anchor.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/99999"});
        var batch=new SocialNotifications.Snapshot();batch.items.Add(anchor);
        Check(!feed.Apply(batch));
        Action tick=()=>feed.Accept("instagram",page,changes,p=>Check(!p));
        Func<SocialNotifications,SocialItem> row=f=>Notices(f).Where(i=>i.title=="Sam").OrderByDescending(i=>i.sourceAt).First();
        tick();tick();
        string file=Path.Combine(folder,"instagram-preview-photos.bin");
        Check(!File.Exists(file)&&row(feed).avatar==null);
        page.SiteIcon=InstagramPhotos.Sample(first);r.Avatar=first;tick();
        Check(!File.Exists(file)&&row(feed).avatar==null);
        page.SiteIcon=null;r.Avatar=first;
        page.identities=new List<InboxRow>{new InboxRow{id=r.id,title="ambiguous"}};
        tick();Check(!File.Exists(file));
        page.identities=null;r.Avatar=first;page.ViewerKey=null;tick();
        Check(!File.Exists(file)&&row(feed).avatar==null);
        page.ViewerKey=owner;tick();
        var original=row(feed);
        Check(File.Exists(file)&&original.avatar==first&&original.avatarKind=="instagramInbox");
        byte[] disk=File.ReadAllBytes(file);
        Check(!Encoding.UTF8.GetString(disk).Contains("base64")&&!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains(owner));
        feed=new SocialNotifications(folder);changes=new InboxChanges();
        Check(row(feed).avatar==first&&row(feed).key==original.key&&feed.Unread==0);
        tick();Check(disk.SequenceEqual(File.ReadAllBytes(file)));
        r.Avatar=null;r.preview="updated";r.timestamp="ago:120";tick();tick();
        Check(Notices(feed).Count(i=>i.title=="Sam")==2&&row(feed).preview=="updated"&&row(new SocialNotifications(folder)).avatar==first);
        r.Avatar=fresh;tick();
        Check(row(new SocialNotifications(folder)).avatar==fresh);
        var wrong=new SocialItem{source="instagram",key=original.key,threadKey=NotificationHistory.Key(r),
            igRoute=true,igRecipient=other};
        var archive=new PreviewPhotos(folder,"instagram");
        archive.Restore(new[]{wrong});Check(wrong.avatar==null);
        archive.Restore(new[]{wrong,anchor});Check(wrong.avatar==null);
        page.ViewerKey=other;tick();
        Check(feed.InstagramUnverified&&row(feed).avatar==null&&!File.Exists(file));
        page.ViewerKey=owner;tick();Check(File.Exists(file));
        feed.Accept("instagram",InboxPage.Failed("login"),changes,p=>Check(!p));
        Check(!File.Exists(file)&&row(feed).avatar==null);
        tick();Check(File.Exists(file));
        var collision=SocialNotifications.Item("instagram",52,DateTimeOffset.UtcNow.AddSeconds(2),new[]{"Instagram","other account"});
        collision.igRoute=true;collision.igRecipient=other;collision.threadKey=anchor.threadKey;
        var conflict=new SocialNotifications.Snapshot();conflict.items.Add(collision);
        feed.Apply(conflict);
        Check(!File.Exists(file)&&row(feed).avatar==null&&!feed.Command("read-thread:"+collision.key));
        Check(Notices(feed).Where(i=>i.key==collision.key||i.key==anchor.key).All(i=>i.conversation==null&&!i.direct));
        Check(feed.Command("toggle:instagram")&&feed.Command("toggle:instagram"));
        feed.Apply(batch);changes=new InboxChanges();tick();tick();Check(File.Exists(file));
        File.WriteAllText(file,"not a protected cache");
        feed=new SocialNotifications(folder);
        Check(row(feed).avatar==null&&feed.Count==2&&new PreviewPhotos(folder,"instagram").Error);
        Check(feed.Command("toggle:instagram")&&!File.Exists(file));
        Check(feed.Command("toggle:instagram")&&new SocialNotifications(folder).Count==0);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS IG before connection, late image and refresh, ambiguous IDs, account change, logo, corruption and logout");
    }
    static void CheckLinks(string folder){
        // Made-up ids. A click may only ever lead to a fixed host plus digits.
        Directory.CreateDirectory(folder);
        foreach(var s in SocialNotifications.Sources)SocialLinks.Forget(s);
        var feed=new SocialNotifications(folder);
        Action<string,InboxRow> send=(source,row)=>{
            row.preview="hello";row.unread=true;
            var old=new InboxRow{id=row.id+"0",alt=row.alt==null?null:row.alt+"0",title="old",preview="old"};
            var changes=new InboxChanges();
            feed.Accept(source,new InboxPage{state="ready",rows=new List<InboxRow>{old}},changes,p=>{});
            for(int i=0;i<3;i++)feed.Accept(source,new InboxPage{state="ready",rows=new List<InboxRow>{row,old}},changes,p=>{});
        };
        send("messenger",new InboxRow{id="/messages/e2ee/t/123",title="A"});
        send("threads",new InboxRow{id="/messages/t/456",title="B"});
        send("instagram",new InboxRow{id="/direct/t/789",alt="/direct/t/7890001",title="C"});
        send("line",new InboxRow{id="D",title="D"});
        Func<string,SocialItem> at=source=>Notices(feed).First(i=>i.source==source&&i.unread);
        var fb=feed.Destination(at("messenger").key);
        Check(fb.exact&&fb.address=="https://www.facebook.com/messages/e2ee/t/123/");
        Check(feed.Destination(at("threads").key).address=="https://www.threads.com/messages/t/456/");
        Check(feed.Destination(at("instagram").key).address=="https://www.instagram.com/direct/t/7890001/");
        var line=feed.Destination(at("line").key);
        Check(line.address==null&&line.thread==NotificationHistory.Key(new InboxRow{id="D"}));
        Check(feed.Destination("inbox-"+new string('0',32))==null&&feed.Note(fb.key)!=null);
        // Neither the page packet nor the diagnostics may carry an id or an address.
        var j=new JavaScriptSerializer();
        string sent=j.Serialize(feed.Packet(false))+j.Serialize(feed.Diagnostics());
        Check(!sent.Contains("7890001")&&!sent.Contains("/t/")&&!sent.Contains("facebook.com"));
        feed.Opened(fb,"failed");Check(feed.UnreadFor("messenger")==1);
        feed.Opened(fb,"opened");Check(feed.UnreadFor("messenger")==0&&feed.Note(fb.key)==null);
        foreach(string bad in new[]{"/messages/t/1/../../x","//evil.invalid/1","/messages/t/1?u=2","/messages/t/1\n","javascript:1","/direct/t/5"})
            SocialLinks.Remember("messenger","bad",bad);
        Check(!SocialLinks.Known("messenger","bad")&&SocialLinks.Address("messenger","bad")=="https://www.facebook.com/messages/");
        string key=at("threads").key;
        Check(feed.Command("rule:ignore:"+key)&&feed.Destination(key)==null);
        feed.ResetSource("threads");Check(SocialLinks.Count("threads")==0&&SocialLinks.Count("messenger")>0);
        // After a restart the row is restored but its address is not, until the list is read again.
        SocialLinks.Forget("messenger");
        var again=new SocialNotifications(folder);
        var restored=again.Destination(fb.key);
        Check(!restored.exact&&restored.address=="https://www.facebook.com/messages/");
        var labels=new List<string>{"王小明, 你好, 昨天","讀書會, 5人, 3, 早安, 今天","王小明, 5人, 早安, 今天","陳, 哈囉, 今天","陳, 在嗎, 昨天"};
        Check(LineWindow.Pick(labels,NotificationHistory.Key(new InboxRow{id="王小明"}))==0);
        Check(LineWindow.Pick(labels,NotificationHistory.Key(new InboxRow{id="王小明",IsGroup=true}))==2);
        Check(LineWindow.Pick(labels,NotificationHistory.Key(new InboxRow{id="陳"}))==-1);
        Check(LineWindow.Pick(labels,NotificationHistory.Key(new InboxRow{id="不存在"}))==-1);
        Console.WriteLine("PASS platform links: fixed hosts, no ids in the packet, read on open, ambiguous LINE names");
    }
    static void CheckAutomaticPictures(string folder,string oldPhoto,string nextPhoto){
        var plan=new LineRefreshPlan(folder);
        var time=DateTime.UtcNow;
        bool full=false;
        for(int i=0;i<20;i++)Check(!plan.Due("a",time.AddSeconds(3*i),out full));
        Check(plan.Due("a",time.AddSeconds(60),out full)&&full);
        Check(!plan.Due(null,time.AddSeconds(61),out full));
        Check(!plan.Due("b",time.AddSeconds(63),out full));
        Check(!plan.Due("b",time.AddSeconds(163),out full));
        plan.Start(true);
        plan.Finish(new LineAvatarSweep.Result{status="complete"},0,time);
        var restart=new LineRefreshPlan(folder);
        for(int i=0;i<20;i++)Check(!restart.Due("b",time.AddSeconds(3*i),out full));
        Check(restart.Due("b",time.AddSeconds(60),out full)&&!full);
        Check(!restart.Due("b",time.AddHours(7),out full)&&full);
        Check(LineAvatarSweep.Step(0,108,true)==0&&LineAvatarSweep.Step(6,108,false)==0);
        Check(LineAvatarSweep.Step(1000,108,false)==240);
        var feed=new SocialNotifications(folder);
        var tracker=new InboxChanges();
        var r=new InboxRow{id="new",title="new",preview="test",LineToken="instance/a",unread=true};
        var page=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{r}};
        feed.Accept("line",page,tracker,p=>Check(!p));
        feed.Accept("line",page,tracker,p=>Check(!p));
        Check(feed.LineTargets(page,false).SetEquals(new[]{r.LineToken}));
        r.Avatar=oldPhoto;
        Check(feed.UpdateLinePictures(page.rows)==1&&feed.LineTargets(page,false).Count==0);
        Check(feed.LineTargets(page,true).Count==1&&feed.UpdateLinePictures(page.rows)==0);
        r.Avatar=nextPhoto;
        r.LineToken="instance/b";
        Check(feed.UpdateLinePictures(page.rows)==0);
        r.LineToken="instance/a";
        Check(feed.UpdateLinePictures(page.rows)==1&&feed.Unread==1);
        Check(Notices(new SocialNotifications(folder)).Single().avatar==nextPhoto);
        string key=Notices(feed).Single().key;
        Check(feed.Command("rule:ignore:"+key)&&feed.LineTargets(page,true).Count==0&&feed.Unread==0);
        Check(!feed.LineAllowed()(r)&&feed.UpdateLinePictures(page.rows)==0);
        var again=new SocialNotifications(folder);
        Check(again.Unread==0&&again.Command("rule:keep:"+key)&&again.Unread==1);
        Check(again.Command("rule:auto:"+key)&&again.Unread==1);
        Check(again.Command("toggle:line")&&again.Command("toggle:line"));
        Console.WriteLine("PASS idle gate, clock gap, scan cadence, new contact, changed photo, binding and exclusion");
    }
    static void CheckRules(string folder){
        Check(NotificationRules.Reason("讀書群","官方優惠券，立即領取",true,true)==null);
        Check(NotificationRules.Reason("小安","你有這間店的優惠券嗎？",false,false)==null);
        Check(NotificationRules.Reason("同學","https://example.org",false,false)==null);
        Check(NotificationRules.Reason("品牌","Hi",false,true)=="official");
        Check(NotificationRules.Reason("品牌官方帳號","Hi",false,false)=="official");
        Check(NotificationRules.Reason("Instagram","【廣告】本週",false,false)=="promotion");
        Check(NotificationRules.Reason("Threads","會員獨享立即下單",false,false)=="promotion");
        foreach(string platform in SocialNotifications.Sources){
            var f=new SocialNotifications(folder);
            var b=new SocialNotifications.Snapshot();
            var now=DateTimeOffset.UtcNow.AddSeconds(5);
            b.items.Add(SocialNotifications.Item(platform,5,now,new[]{"測試購物中心","Hi"}));
            Check(!f.Apply(b)&&f.Unread==0);
            var id=Notices(f).Single().key;
            b.items.Add(SocialNotifications.Item(platform,6,now,new[]{"讀書會","明天見"}));
            Check(f.Apply(b)&&f.Unread==1);
            var json=new JavaScriptSerializer();
            string fresh=Notices(f).Single(x=>x.key!=id).key;
            var foreground=json.Serialize(f.Packet(true,true));
            var background=json.Serialize(f.Packet(false,true));
            Check(foreground.Contains("\"arrival\":\""+fresh+"\"")&&foreground.Contains("\"pop\":true"));
            Check(background.Contains("\"arrival\":\""+fresh+"\"")&&background.Contains("\"pop\":false"));
            Check(json.Serialize(f.Packet(false)).Contains("\"arrival\":null"));
            Check(!f.Apply(b)&&json.Serialize(f.Packet(false,true)).Contains("\"arrival\":null"));
            Check(f.Command("rule:keep:"+id)&&new SocialNotifications(folder).Unread==2);
            Check(f.Command("rule:auto:"+id)&&f.Unread==1);
            Check(!f.Command("rule:bogus:"+id));
            Check(f.Command("read")&&f.Command("rule:keep:"+id)&&f.Unread==1);
            Check(f.Command("toggle:"+platform)&&f.Command("toggle:"+platform));
        }
        Console.WriteLine("PASS filtering all platforms, group and personal exceptions, silent suppression, restore and per-item scope");
    }
    static void CheckSocialDisplay(string folder){
        string name="𝑇𝑒𝑠𝑡ִ 👩🏽‍💻",msg="❤️ 測試 👨‍👩‍👧‍👦";
        foreach(var cluster in new[]{"👨‍👩‍👧‍👦","👩🏽‍💻","❤️","🇹🇼","𝑡ִ","1️⃣"}){
            for(int n=1;n<cluster.Length;n++)
                Check(SocialNotifications.Plain("x"+cluster+"y",n+1)=="x…");
            Check(SocialNotifications.Plain("x"+cluster+"y",cluster.Length+1)=="x"+cluster+"…");
        }
        var data=LineInbox.Parse(name+", 2, "+msg+", 2025年1月8日");
        Check(data.title==name&&data.preview==msg&&data.timestamp=="2025年1月8日");
        string date=data.timestamp;
        data.timestamp=null;
        var page=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{data}};
        var feed=new SocialNotifications(folder);
        var tracker=new InboxChanges();
        feed.Accept("line",page,tracker,p=>Check(!p));feed.Accept("line",page,tracker,p=>Check(!p));
        var imported=Notices(feed).Single();
        Check(imported.imported&&imported.sourceAt==0&&imported.title==name&&imported.preview==msg);
        Check(feed.Command("read:"+imported.key));
        feed=new SocialNotifications(folder);
        tracker=new InboxChanges();
        data.timestamp=date;
        data.preview="changed";
        feed.Accept("line",page,tracker,p=>Check(!p));
        Check(Notices(feed).Single().sourceAt==0);
        data.preview=msg;
        feed.Accept("line",page,tracker,p=>Check(!p));feed.Accept("line",page,tracker,p=>Check(!p));
        var after=Notices(new SocialNotifications(folder)).Single();
        Check(after.key==imported.key&&after.at==imported.at&&!after.unread&&after.title==name&&after.preview==msg);
        Check(after.dayOnly&&DateTimeOffset.FromUnixTimeMilliseconds(after.sourceAt).LocalDateTime==new DateTime(2025,1,8));
        var row=new InboxRow{timestamp="2024-08-31T09:10:00+08:00"};
        var item=new SocialItem{at=imported.at,imported=true};
        Check(InboxTime.Stamp("threads",row,item,item.at)&&!item.dayOnly&&DateTimeOffset.FromUnixTimeMilliseconds(item.sourceAt).UtcDateTime.Hour==1);
        row.timestamp="2999年2月1日";item.sourceAt=0;
        Check(!InboxTime.Stamp("line",row,item,item.at));
        row.timestamp="2025年2月31日";Check(!InboxTime.Stamp("line",row,item,item.at));
        Console.WriteLine("PASS styled Unicode, emoji boundary, verified source date, encrypted restart and unchanged read state");
        var r1=new InboxRow{id="synthetic-private-id-1",title="Friend",preview="one",unread=true};
        var r2=new InboxRow{id="synthetic-private-id-2",title="Friend",preview="two",unread=true};
        var inbox=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{r1,r2}};
        var changes=new InboxChanges();
        feed.Accept("messenger",inbox,changes,p=>{});feed.Accept("messenger",inbox,changes,p=>{});
        System.Threading.Thread.Sleep(5);
        r1.preview="three";feed.Accept("messenger",inbox,changes,p=>{});feed.Accept("messenger",inbox,changes,p=>{});
        var list=Notices(feed);
        var newest=list.Single(x=>x.preview=="three");
        Check(newest.direct&&newest.conversation!=null&&newest.conversation==list.Single(x=>x.preview=="one").conversation);
        Check(newest.conversation!=list.Single(x=>x.preview=="two").conversation);
        string json=new JavaScriptSerializer().Serialize(feed.Packet(false));
        Check(!json.Contains(r1.id)&&!json.Contains(NotificationHistory.Key(r1)));
        Check(!feed.Command("read-thread:bogus")&&feed.Command("read-thread:"+newest.key));
        var reload=Notices(new SocialNotifications(folder));
        Check(reload.Single(i=>i.unread).preview=="two"&&reload.Single(i=>i.key==newest.key).conversation==newest.conversation);
        var group=LineInbox.Parse("Friends, 7人, 2, Group notice, 2025年1月8日");
        page.rows.Add(group);
        page.rows.Add(new InboxRow{id="team",title="Team chat",preview="Web group",unread=true,group=true});
        page.rows.Add(new InboxRow{id="brand",title="Shop",preview="promo",unread=true,business=true});
        feed.Accept("line",page,tracker,p=>{});feed.Accept("line",page,tracker,p=>{});
        var restored=Notices(new SocialNotifications(folder));
        Check(restored.Single(x=>x.title==name).direct);
        Check(restored.Count(x=>!x.direct&&x.conversation!=null)==3);
        Check(restored.Single(x=>x.title=="Friends").ignored==null);
        Console.WriteLine("PASS direct sender flag survives restore, excluding LINE groups, web groups and businesses");
        Console.WriteLine("PASS verified conversation aliases, same-name isolation and scoped read after restart");
    }
    static void CheckAlreadyRead(string folder){
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        var r=new InboxRow{id="private-001",title="Sam",preview="already read",incoming=true,timestamp="ago:7200"};
        var page=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{r}};
        Action accept=()=>feed.Accept("messenger",page,changes,p=>Check(!p));
        accept();Check(feed.Count==0);accept();
        var item=Notices(feed).Single();
        Check(item.listOnly&&item.direct&&!item.unread&&item.estimated&&item.sourceAt==item.at-7200000&&feed.Unread==0);
        var file=Path.Combine(folder,"previews-messenger.bin");
        var disk=File.ReadAllBytes(file);
        Check(!System.Text.Encoding.UTF8.GetString(disk).Contains(r.preview));
        feed=new SocialNotifications(folder);changes=new InboxChanges();
        accept();accept();
        Check(Notices(feed).Single().sourceAt==item.sourceAt&&disk.SequenceEqual(File.ReadAllBytes(file)));
        r.incoming=false;r.preview="You: my reply";r.timestamp="ago:0";accept();accept();
        Check(Notices(feed).Single().preview==item.preview);
        r.incoming=true;r.preview="later";r.timestamp="ago:60";accept();
        Check(Notices(feed).Single().preview==item.preview);
        accept();
        var later=Notices(feed).OrderByDescending(x=>x.sourceAt).First();
        Check(later.preview=="later"&&later.key!=item.key&&Notices(feed).Length==2&&Notices(feed).Count(i=>i.preview=="already read")==1&&later.sourceAt>item.sourceAt&&feed.Unread==0);
        r.preview="stale";r.timestamp="ago:90000";accept();accept();
        Check(Notices(feed).OrderByDescending(x=>x.sourceAt).First().preview=="later");
        r.preview="group";r.group=true;r.timestamp="ago:0";accept();accept();
        r.group=false;r.business=true;r.preview="business";accept();accept();
        r.business=false;r.preview="unknown";r.timestamp="";accept();accept();
        Check(Notices(feed).OrderByDescending(x=>x.sourceAt).First().preview=="later");
        r.timestamp="ago:5";r.preview="clear";accept();
        page.rows.Add(r);accept();page.rows.RemoveAt(1);accept();
        Check(Notices(feed).OrderByDescending(x=>x.sourceAt).First().preview=="later");accept();
        Check(Notices(feed).OrderByDescending(x=>x.sourceAt).First().preview=="clear");
        Check(feed.Command("rule:ignore:"+item.key));
        r.preview="not retained";r.timestamp="ago:1";accept();accept();
        Check(Notices(feed).OrderByDescending(x=>x.sourceAt).First().preview=="clear"&&feed.Unread==0);
        Check(feed.Command("rule:keep:"+item.key));
        r.preview="clear";r.timestamp="ago:5";r.unread=true;r.count=1;
        feed=new SocialNotifications(folder);changes=new InboxChanges();accept();accept();
        Check(feed.Count==3&&feed.Unread==0&&!Notices(feed).Single(i=>i.preview=="clear").listOnly);
        r.unread=false;r.count=0;accept();accept();
        Check(feed.Count==3&&feed.Unread==0);
        var restored=Notices(new SocialNotifications(folder));
        Check(restored.Length==3&&restored.Select(x=>x.key).Distinct().Count()==3&&restored.Count(x=>x.listOnly)==2);
        Check(!restored.Any(x=>x.preview=="You: my reply"||x.preview=="unknown"));
        var first=LineInbox.Parse("Sam, 沒有方向, 2025年2月1日");
        var second=LineInbox.Parse("Sam, Sam傳送了一張照片。, 2025年2月1日");
        Check(!first.incoming&&second.incoming&&!LineInbox.Parse("Sam, 你：回傳, 2025年2月1日").incoming);
        var line=new InboxChanges();
        page.rows[0]=first;
        Action sync=()=>feed.Accept("line",page,line,p=>Check(!p));
        sync();sync();Check(feed.Count==3);
        page.rows[0]=second;sync();sync();Check(feed.Count==4&&feed.Unread==0);
        page.rows[0]=first;sync();sync();
        Check(Notices(new SocialNotifications(folder)).Single(x=>x.source=="line").preview==second.preview);
        Console.WriteLine("PASS silent read snapshots, confirmed direction, age, ordering, duplicate, retention, filters and restart");
    }
    static void CheckLineCaption(string folder){
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        var day=DateTime.Today.AddDays(-1);
        var stamp=day.ToString("yyyy年M月d日");
        var r=LineInbox.Parse("Sam, 1, confirmed, "+stamp);
        r.LineToken="qa-only";
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{r}};
        Action sync=()=>feed.Accept("line",page,changes,p=>Check(!p));
        sync();sync();
        var old=Notices(feed).Single();
        var unread=feed.Unread;
        r.unread=false;r.count=0;r.preview="latest";
        sync();Check(Notices(feed).Single().lineCaption==null);
        sync();var item=Notices(feed).Single();
        Check(item.lineCaption!=null&&item.lineCaption.text=="latest"&&item.lineCaption.dayOnly);
        Check(item.preview==old.preview&&item.key==old.key&&feed.Unread==unread);
        Check(Notices(new SocialNotifications(folder)).Single().lineCaption==null);
        page.rows.Add(r);sync();Check(Notices(feed).Single().lineCaption==null);
        page.rows.RemoveAt(1);r.timestamp=day.AddDays(-2).ToString("yyyy年M月d日");
        sync();sync();Check(Notices(feed).Single().lineCaption==null);
        r.timestamp=stamp;sync();sync();Check(Notices(feed).Single().lineCaption!=null);
        r.timestamp="今天";r.preview="new day";
        sync();Check(Notices(feed).Single().lineCaption==null);
        sync();Check(Notices(feed).Single().lineCaption.text=="new day"&&feed.Unread==unread);
        feed.Accept("line",InboxPage.Failed("closed"),changes,p=>Check(!p));
        Check(Notices(feed).Single().lineCaption==null);
        Console.WriteLine("PASS LINE same-day list caption is transient, silent and separate from incoming history");
    }
    static void CheckClocks(string folder){
        long observed=new DateTimeOffset(new DateTime(2026,1,2,17,45,0,DateTimeKind.Local)).ToUnixTimeMilliseconds();
        Func<string,SocialItem> parse=text=>{
            var result=new SocialItem{at=observed,imported=true};
            var row=LineInbox.Parse("Sam, preview, "+text);
            return row!=null&&InboxTime.Stamp("line",row,result,observed)?result:null;
        };
        Check(parse("下午 3:24").nativeAt==observed-141*60000);
        Check(parse("3:24 PM").resolution==60&&parse("3:24 PM").nativeAt==parse("15:24").nativeAt);
        Check(parse("18:45")==null&&parse("27:12")==null&&parse("01:74")==null);
        Check(parse("12/31").dayOnly&&DateTimeOffset.FromUnixTimeMilliseconds(parse("12/31").sourceAt).Year==2025);
        Check(parse("昨天").sourceAt==parse("星期四").sourceAt);
        Check(parse("週五")==null&&parse("2026年1月3日")==null);
        Console.WriteLine("PASS LINE local minute clock, midnight, weekday, year rollover and invalid dates");
        var first=new InboxChanges();
        var news=new InboxRow{id="row",title="Sam",preview="old",timestamp="ago:7200",incoming=true};
        var list=new List<InboxRow>{news};
        first.Observe(list,observed:observed-6000);first.Observe(list,observed:observed-3000);
        news.preview="new";news.timestamp="ago:0";
        first.Observe(list,observed:observed);
        first.Observe(list,observed:observed+3000);
        var live=new SocialItem{at=observed+3000,imported=true};
        Check(InboxTime.Stamp("messenger",news,live,live.at));InboxTime.ObserveArrival(news,live);
        Check(live.firstSeenAt==observed&&live.sourceAt==observed&&live.estimated&&live.observed);
        var toast=new SocialItem{windowsAt=observed-1000,firstSeenAt=observed+1000};
        Check(InboxTime.Merge(live,toast)&&live.sourceAt==toast.windowsAt&&!live.observed&&!live.estimated);
        var precise=new SocialItem{nativeAt=observed-2200,sourceAt=observed-2200};
        Check(InboxTime.Merge(live,precise)&&live.sourceAt==precise.nativeAt&&live.windowsAt==toast.windowsAt&&live.firstSeenAt==observed);
        Check(!InboxTime.Merge(live,new SocialItem{estimated=true,sourceAt=observed+2000}));
        news.preview="delayed";news.timestamp="ago:86400";
        first.Observe(list,observed:observed+3600000);first.Observe(list,observed:observed+3603000);
        Check(!news.LiveChange);
        var cold=new SocialItem{at=observed+3603000,imported=true};
        Check(InboxTime.Stamp("messenger",news,cold,cold.at));InboxTime.ObserveArrival(news,cold);
        Check(!cold.observed&&cold.sourceAt==cold.at-86400000);
        first.Clear();news.unread=true;news.preview="sticker";news.count=1;
        first.Observe(list,observed:observed);
        first.Observe(list,observed:observed+3000);
        news.count=2;
        first.Observe(list,observed:observed+6000);
        Check(first.Observe(list,observed:observed+9000).Single().FirstSeenAt==observed+6000);
        news.count=1;
        first.Observe(list,observed:observed+12000);
        Check(news.FirstSeenAt==observed+6000);
        Console.WriteLine("PASS first sighting survives confirmation, delayed polls, native then Windows priority and no downgrade");
        var feed=new SocialNotifications(folder);
        var track=new InboxChanges();
        var r=new InboxRow{id="/direct/t/70123",title="Name",preview="payload",incoming=true,timestamp="ago:86400"};
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{r}};
        var batch=new SocialNotifications.Snapshot();
        var origin=DateTimeOffset.UtcNow.AddHours(-4);
        var win=SocialNotifications.Item("instagram",155,origin,new[]{"Instagram","payload"});
        win.igRoute=true;win.threadKey=NotificationHistory.Key(r);
        batch.items.Add(win);
        Check(!feed.Apply(batch));
        r.timestamp=origin.AddMilliseconds(4833).ToString("o");
        Action apply=()=>feed.Accept("instagram",page,track,p=>Check(!p));
        apply();apply();
        feed=new SocialNotifications(folder);
        var rowAfter=Notices(feed).Single();
        Check(rowAfter.key==win.key&&rowAfter.nativeAt==win.at+4833&&rowAfter.windowsAt==win.at);
        Check(rowAfter.firstSeenAt==win.firstSeenAt&&rowAfter.sourceAt==win.at+4833&&!rowAfter.estimated);
        r.timestamp="ago:14400";track=new InboxChanges();apply();apply();
        Check(Notices(feed).Single().sourceAt==win.at+4833&&feed.Unread==0);
        var msg=new InboxRow{id="/messages/t/17000",title="test",preview="incoming",timestamp="ago:86400",resolution=86400,unread=true};
        page.rows[0]=msg;var tracker=new InboxChanges();
        Action check=()=>feed.Accept("messenger",page,tracker,p=>Check(!p));
        check();check();
        var old=Notices(feed).Single(x=>x.source=="messenger");
        Check(old.estimated&&old.resolution==86400&&old.unread);
        msg.timestamp=origin.AddHours(-21).ToString("o");check();
        Check(Notices(feed).Single(x=>x.source=="messenger").estimated);check();
        var refined=Notices(new SocialNotifications(folder)).Single(x=>x.source=="messenger");
        Check(!refined.estimated&&refined.key==old.key&&refined.unread&&refined.nativeAt==origin.AddHours(-21).ToUnixTimeMilliseconds());
        Check(refined.firstSeenAt==old.firstSeenAt&&refined.at==old.at);
        Console.WriteLine("PASS IG clock skew deduplication, restored time sources and silent Messenger precision upgrade");
    }
    static void CheckScreenTimes(string folder){
        var today=DateTime.Today;
        var label=today.ToString("yyyy年M月d日",System.Globalization.CultureInfo.InvariantCulture);
        var r=new InboxRow{LineToken="slot",id="unit",title="unit",preview="preview",timestamp=label,count=1,unread=true};
        Check(LineClockReader.Eligible(r,today)&&!LineClockReader.Eligible(r,today.AddDays(1)));
        r.unread=false;
        Check(!LineClockReader.Eligible(r,today));
        r.incoming=true;
        Check(LineClockReader.Eligible(r,today));
        r.LineToken=null;
        Check(!LineClockReader.Eligible(r,today));
        Check(LineClockReader.Agree(new[]{"下 午 ２：０７","下午2:07","下午 2:07","??"})=="下午2:07");
        Check(LineClockReader.Agree(new[]{"下午2:07","下午2:07","下午2:07","下午2:01"})==null);
        Check(LineClockReader.Agree(new[]{"下午2:07","下午2:07","上午","2:07"})==null);
        foreach(string invalid in new[]{"昨天","上午0:38","下午1:85","上午13:11","活動 下午2:21","9:00","下午11:5"})
            Check(LineClockReader.Agree(Enumerable.Repeat(invalid,5))==null);
        r.unread=true;r.incoming=false;r.LineToken="slot";
        var feed=new SocialNotifications(folder);var changes=new InboxChanges();
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{r}};
        Action tick=()=>feed.Accept("line",page,changes,pop=>Check(!pop));
        tick();tick();
        var old=Notices(feed).Single();
        Check(old.dayOnly&&old.unread&&feed.Command("read:"+old.key));
        r.timestamp="上午12:00";r.ScreenClock=true;
        tick();Check(Notices(feed).Single().dayOnly);
        tick();
        var saved=Notices(new SocialNotifications(folder)).Single();
        Check(saved.key==old.key&&!saved.unread&&saved.at==old.at&&!saved.dayOnly&&
              saved.nativeAt==new DateTimeOffset(today).ToUnixTimeMilliseconds()&&saved.resolution==60&&saved.screenClock);
        r.timestamp=label;r.ScreenClock=false;tick();tick();
        Check(Notices(feed).Single().nativeAt==saved.nativeAt);
        Check(!feed.Command("read:invalid"));
        Console.WriteLine("PASS LINE clock eligibility, OCR consensus, two matching observations, local read and restore");
    }
    static byte[] Varint(long value){
        var result=new List<byte>();
        while(value>=128){result.Add((byte)((value&127)|128));value>>=7;}
        result.Add((byte)value);return result.ToArray();
    }
    static byte[] Bytes(byte[] data){return Varint(data.Length).Concat(data).ToArray();}
    static byte[] Field(int n,byte[] data){return Varint(n*8+2).Concat(Bytes(data)).ToArray();}
    static void CheckInstagramSync(string folder){
        var feed=new SocialNotifications(folder);
        var clock=DateTimeOffset.UtcNow;
        long t=clock.ToUnixTimeMilliseconds();
        string viewer="1234567", account=NotificationHistory.InstagramAccount(viewer);
        const string path="/direct/t/998877",alternate="/direct/t/776655";
        var hash=NotificationHistory.Key(new InboxRow{id=path});
        var previous=SocialNotifications.Item("instagram",700,clock.AddMinutes(-10),new[]{"Instagram","previous"});
        previous.igRoute=true;previous.igRecipient=account;previous.threadKey=hash;
        var initial=new SocialNotifications.Snapshot();initial.items.Add(previous);feed.Apply(initial);
        var changes=new InboxChanges();
        var messages=new List<InstagramEdge>{
            new InstagramEdge{at=t-20000,uid="prior-2",text="first",latest=true},
            new InstagramEdge{at=t-600000,uid="prior-1",text="previous"},
            new InstagramEdge{at=t-86400001,uid="too-old",text="expired"}
        };
        Func<bool,InboxPage> sample=unread=>{
            var head=messages[0];
            var row=new InboxRow{title="Personal",id=alternate,alt=path,unread=unread,incoming=true,
                timestamp=DateTimeOffset.FromUnixTimeMilliseconds(head.at).ToString("o"),preview=head.text};
            return new InboxPage{ViewerKey=account,state="ready",rows=new List<InboxRow>{row}};
        };
        Func<bool,InboxPage> prepare=unread=>{
            var page=sample(unread);
            Check(feed.InstagramQuery(page,viewer,t)!=null);
            var data=new InstagramDelivery{key="998877",fbid="776655",at=messages[0].at,entries=messages};
            SocialNotifications.BindInstagram(page,new JavaScriptSerializer().Serialize(new[]{data}));
            Check(page.rows[0].IgDelivery!=null);
            return page;
        };
        int trips=0;
        Action<bool> receive=pop=>{if(pop)trips++;};
        for(int i=0;i<3;i++)feed.Accept("instagram",prepare(false),changes,receive);
        Check(feed.Count==2&&feed.Unread==0&&trips==0&&Notices(feed).All(x=>x.igBody==x.preview));
        Check(!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains("prior-2"));
        Check(Notices(feed).Any(i=>i.igConfirmed));
        Check(!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains(account));
        var draftItem=Notices(feed).First(i=>i.igConfirmed&&i.igBody=="first");
        const string draftText="draft never posted";
        Check(feed.Reply(DraftCommand("save",draftItem,0,draftText),true).result=="ok");
        var cmd=DraftCommand("review",draftItem,1,draftText);
        var review=feed.Reply(cmd,true);
        Check(review.address=="https://www.instagram.com"+path+"/"&&review.copy==draftText);
        Check(!new JavaScriptSerializer().Serialize(review).Contains(draftText));
        Check(feed.Reply(cmd,false).address==null&&feed.Reply(cmd+"?",true).address==null);
        Check(feed.Reply(DraftCommand("review",draftItem,0,draftText),true).address==null);
        Check(SocialSignIn.SameChat(review.address,review.address.TrimEnd('/')));
        foreach(var u in new[]{review.address+"?next=1",review.address+"#x","https://www.instagram.com/direct/t/123/",
             "http://www.instagram.com/direct/t/998877/","https://www.instagram.com.example.org/direct/t/998877/"})
            Check(!SocialSignIn.SameChat(review.address,u));
        Check(feed.InstagramDestination(previous,t+120000)==null);
        feed.ResetSource("instagram");feed.Accept("instagram",InboxPage.Failed("review"),changes,receive);
        Check(!Notices(feed).Any(i=>i.igConfirmed));
        Check(!review.session.apply("history",new List<HistoryLine>{new HistoryLine{id="prior-2",at=t-20000,text="first"}})&&review.session.unchanged==1);
        Check(review.session!=null&&review.session.owner==account&&review.session.apply("begin",null));
        Check(review.session.apply("submitted",null)&&review.session.apply("read",new List<HistoryLine>{new HistoryLine{id="ig-verified-1"}}));
        Check(!Notices(feed).Any(i=>i.sendHeld||i.hasReply));
        var reconnect=new SocialNotifications(folder);
        Check(Notices(reconnect).Count(x=>x.igBody!=null)==2&&reconnect.Unread==0);
        messages[0].latest=false;
        messages.Insert(0,new InstagramEdge{uid="live-1",at=t+900,text="OK"});
        messages.Insert(0,new InstagramEdge{uid="live-2",at=t+1100,text="OK",latest=true});
        for(int i=0;i<3;i++){
            var page=prepare(true);page.rows[0].preview="2則新訊息";
            feed.Accept("instagram",page,changes,receive);
            if(i==0)Check(feed.NewAlerts("instagram").Length==2);
        }
        Check(feed.Count==4&&feed.Unread==2&&trips==1);
        Check(Notices(feed).Count(x=>x.unread&&x.igBody=="OK")==2);
        var late=SocialNotifications.Item("instagram",701,clock.AddMilliseconds(1300),new[]{"Instagram","OK"});
        late.igRoute=true;late.igRecipient=account;late.threadKey=hash;
        var batch=new SocialNotifications.Snapshot();batch.items.Add(late);
        Check(!feed.Apply(batch)&&feed.Count==4&&feed.Unread==2);
        var at=Notices(feed).First(x=>x.igBody=="OK").key;
        Check(feed.Command("read:"+at));
        feed=new SocialNotifications(folder);
        feed.Accept("instagram",prepare(true),new InboxChanges(),receive);
        Check(feed.Count==4&&feed.Unread==1&&trips==1);
        var wrong=sample(true);wrong.ViewerKey=NotificationHistory.InstagramAccount("2222222");
        Check(feed.InstagramQuery(wrong,viewer,t)==null&&feed.InstagramQuery(sample(true),"2222222",t)==null);
        var group=sample(false);group.rows[0].group=true;
        Check(feed.InstagramQuery(group,viewer,t)==null);
        group.rows[0].group=false;group.rows[0].business=true;
        Check(feed.InstagramQuery(group,viewer,t)==null);
        var ambiguous=sample(false);ambiguous.rows.Add(sample(false).rows[0]);
        Check(feed.InstagramQuery(ambiguous,viewer,t)==null&&ambiguous.ConfirmedInstagram.Count==0);
        var anchor=Notices(feed).First(i=>i.igConfirmed);
        Check(feed.Reply(DraftCommand("save",anchor,0,draftText),true).result=="ok");
        var held=DraftCommand("review",anchor,1,draftText);
        Check(feed.Reply(held,true).address!=null);
        feed.Accept("instagram",wrong,changes,receive);
        Check(feed.Reply(held,true).address==null&&!Notices(feed).Any(i=>i.replySlot!=null));
        Check(!Notices(feed).Any(i=>i.igConfirmed));
        feed.Accept("instagram",prepare(true),changes,receive);
        Check(Notices(feed).Any(i=>i.igConfirmed));
        Check(feed.Reply(held,true).address==null);
        var current=Notices(feed).Single(i=>i.hasReply);
        Check(feed.Reply(DraftCommand("review",current,1,draftText),true).address!=null);
        feed.Accept("instagram",InboxPage.Failed("offline"),changes,receive);
        Check(feed.Reply(DraftCommand("review",current,1,draftText),true).address==null);
        Check(!Notices(feed).Any(i=>i.igConfirmed));
        Console.WriteLine("PASS IG official chat review requires a current exact account, route, foreground, saved revision and matching draft");
        Console.WriteLine("PASS Instagram read-only pilot, exact identity, no public account ID, ambiguous and offline revoked");
        Check(feed.Command("rule:ignore:"+previous.key)&&feed.InstagramQuery(sample(true),viewer,t)==null);
        Check(feed.Command("rule:auto:"+previous.key));
        Check(feed.Command("ig-sync-pause")&&feed.InstagramQuery(sample(true),viewer,t)==null);
        feed=new SocialNotifications(folder);
        Check(feed.InstagramQuery(sample(true),viewer,t)==null&&feed.Command("ig-sync-resume"));
        Check(feed.InstagramQuery(sample(true),viewer,t)!=null&&feed.Unread==1);
        Check(feed.Command("mute:"+previous.key));
        messages[0].latest=false;
        messages.Insert(0,new InstagramEdge{uid="quiet-3",at=t+2000,text="quiet",latest=true});
        feed.Accept("instagram",prepare(true),new InboxChanges(),receive);
        Check(trips==1&&feed.NewAlerts("instagram").Length==0&&feed.Unread==2&&Notices(feed).All(i=>i.muted));
        Console.WriteLine("PASS IG inbox-only 24h, silent restore, ID replay, two identical live texts, tray count, push pairing, owner/group/rules/pause");
    }
    static void CheckInstagramTargets(string folder){
        const string origin="https://www.instagram.com/",tag="p#"+origin+"#synthetic";
        string xml="<toast launch='0|0|Default|x|0|"+origin+"|"+tag+"'/>";
        Check(InstagramTargets.Token("Chrome","instagram",xml)==tag);
        Check(InstagramTargets.Token("MSEdge","instagram",xml)==null);
        Check(InstagramTargets.Token("Chrome","threads",xml)==null);
        Check(InstagramTargets.Token("Chrome","instagram",xml.Replace("Default","Other"))==null);
        var at=DateTimeOffset.UtcNow.AddMinutes(-2);
        var first=SocialNotifications.Item("instagram",1,at,new[]{"Instagram","test"});
        var next=SocialNotifications.Item("instagram",2,at.AddMinutes(1),new[]{"Instagram","test"});
        var legacy=new SocialNotifications.Snapshot();
        legacy.items.Add(first);legacy.items.Add(next);
        var feed=new SocialNotifications(folder);
        Check(!feed.Apply(legacy)&&feed.Count==2&&feed.Unread==0);
        Func<string,byte[]> record=url=>{
            var v8=new byte[17];v8[0]=v8[15]=255;v8[2]=254;
            var payload=v8.Concat(Encoding.ASCII.GetBytes("o\"\u0003uri\"")).Concat(Bytes(Encoding.UTF8.GetBytes(url)))
                .Concat(Encoding.ASCII.GetBytes("\"\u000ctargetUserId\"\u0006123456{\u0005"));
            return Field(2,Encoding.ASCII.GetBytes(origin)).Concat(Field(5,Encoding.UTF8.GetBytes(tag)))
                .Concat(Varint(72)).Concat(Varint(at.ToFileTime()/10)).Concat(Field(4,Field(8,payload.ToArray()))).ToArray();
        };
        string path="/direct/t/12345",hash=NotificationHistory.Key(new InboxRow{id=path});
        var good=record(origin+"direct/t/12345/?x=1");
        string owner;
        Check(InstagramTargets.ReadTarget(good,0,good.Length,tag,first.at,out owner)==hash);
        Check(owner==NotificationHistory.InstagramAccount("123456")&&owner!="123456");
        var unknown=(byte[])good.Clone();unknown[unknown.Length-1]=6;
        string absent;
        Check(InstagramTargets.ReadTarget(unknown,0,unknown.Length,tag,first.at,out absent)==hash&&absent==null);
        Check(InstagramTargets.ReadTarget(good,0,good.Length,tag+"1",first.at)==null);
        Check(InstagramTargets.ReadTarget(good,0,good.Length,tag,first.at+31000)==null);
        foreach(string url in new[]{origin+"likes",origin+"p/12345",origin+"direct/t/xyz","https://other.invalid"+path,origin+"other?uri="+origin+"direct/t/12345"}){
            var bad=record(url);
            Check(InstagramTargets.ReadTarget(bad,0,bad.Length,tag,first.at)==null);
        }
        // Synthetic Chrome log, including a malformed non-matching value. Only
        // the requested key may be decoded. Never use a real browser profile.
        Func<string,byte[],byte[]> put=(key,value)=>new byte[]{1}.Concat(Bytes(Encoding.UTF8.GetBytes(
            "DATA:https_www.instagram.com_0\0"+key))).Concat(Bytes(value)).ToArray();
        var batch=new byte[12];batch[8]=2;
        var log=batch.Concat(put(tag+"2",new byte[]{255})).Concat(put(tag,good)).ToArray();
        string file=Path.Combine(folder,"000001.log");
        var candidate=SocialNotifications.Item("instagram",1,at,new[]{"Instagram","test"});
        var wanted=new Dictionary<string,SocialItem>{{tag,candidate}};
        try{
            File.WriteAllBytes(file,new byte[4].Concat(BitConverter.GetBytes((ushort)log.Length)).Concat(new byte[]{1}).Concat(log).ToArray());
            InstagramTargets.Resolve(folder,wanted);
            Check(candidate.igRoute&&candidate.threadKey==hash);
        }finally{File.Delete(file);}
        var verified=new SocialNotifications.Snapshot();
        verified.items.Add(candidate);
        verified.items.Add(SocialNotifications.Item("instagram",2,at.AddMinutes(1),new[]{"Instagram","test"}));
        feed=new SocialNotifications(folder);
        Check(!feed.Apply(verified)&&verified.linked&&feed.Unread==0&&feed.Count==2);
        Check(!feed.Command("ig:1:"+next.key+":nobody"));
        Check(!feed.Command("ig:0:"+first.key+":"+new string('a',25)));
        var pending=Notices(feed).Single(i=>i.direct);
        Check(pending.igPending&&pending.igLabel.StartsWith("IG 私訊 ")&&pending.title=="Instagram");
        Check(feed.Command("ig:0:"+first.key+":小明:測試"));
        feed=new SocialNotifications(folder);
        var newer=SocialNotifications.Item("instagram",3,DateTimeOffset.UtcNow.AddSeconds(3),new[]{"Instagram","test"});
        newer.igRoute=true;newer.threadKey=hash;
        var another=SocialNotifications.Item("instagram",4,DateTimeOffset.UtcNow.AddSeconds(4),new[]{"Instagram","test"});
        another.igRoute=true;another.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/67890"});
        verified.items.Add(newer);verified.items.Add(another);
        Check(feed.Apply(verified)&&!feed.Apply(verified)&&feed.Count==4&&feed.Unread==2);
        var entries=Notices(feed);
        Check(entries.Count(i=>i.igLabel=="小明:測試"&&i.direct&&!i.igPending)==2);
        Check(entries.Where(i=>i.direct).Select(i=>i.conversation).Distinct().Count()==2);
        Check(!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains(hash));
        Check(feed.Command("ig:1:"+newer.key+":小明"));
        feed=new SocialNotifications(folder);
        entries=Notices(feed);
        Check(entries.Count(i=>i.igGroup&&!i.direct&&i.igName=="小明")==2&&entries.Single(i=>i.direct).igPending);
        Check(feed.Command("ig:0:"+first.key+":")&&feed.Unread==2);
        Check(Notices(new SocialNotifications(folder)).Count(i=>i.igPending&&i.direct)==3);
        var inbox=new InboxPage{state="ready",rows=new List<InboxRow>()};
        for(int j=0;j<16;j++)inbox.rows.Add(new InboxRow{id="/direct/t/"+(12332+j),title="名字"+j,preview="你：測試"});
        var changes=new InboxChanges();
        Action refresh=()=>feed.Accept("instagram",inbox,changes,pop=>Check(!pop));
        inbox.ViewerKey=NotificationHistory.InstagramAccount("456789");
        inbox.rows[13].unread=true;
        refresh();refresh();
        Check(feed.InstagramUnverified&&feed.Count==4&&feed.Unread==2&&Notices(feed).Count(i=>i.igPending)==3);
        Check(feed.Command("recheck-ig"));
        feed.ResetSource("instagram");
        inbox.ViewerKey=owner;
        inbox.rows[13].unread=false;
        inbox.rows[13].id="/direct/t/99991";inbox.rows[13].alt=path;
        refresh();
        Check(Notices(feed).Count(i=>i.igPending)==3);
        refresh();
        Check(!feed.InstagramUnverified&&!new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains(owner));
        Console.WriteLine("PASS IG wrong account quarantine, correct account reconnect, alternate ID and private recipient digest");
        Check(Notices(feed).Count(i=>i.igLabel=="名字13"&&!i.igPending&&i.title=="Instagram")==2);
        Check(feed.Count==4&&feed.Unread==2);
        Check(feed.Command("ig:0:"+first.key+":自訂"));
        inbox.rows[13].title="新名字";
        refresh();refresh();
        Check(Notices(feed).Count(i=>i.igLabel=="自訂")==2);
        Check(feed.Command("ig:0:"+first.key+":"));
        Check(Notices(new SocialNotifications(folder)).Count(i=>i.igLabel=="新名字")==2);
        inbox.rows.Add(new InboxRow{id=path,title="歧義",preview="test"});
        refresh();refresh();
        Check(Notices(feed).Count(i=>i.igLabel=="新名字")==2);
        inbox.rows.Add(new InboxRow{id="/direct/t/67890",title="群組名稱",preview="test",group=true});
        refresh();refresh();
        Check(Notices(feed).Count(i=>i.igLabel=="群組名稱"&&!i.direct)==1);
        Check(feed.Count==4&&feed.Unread==2);
        Console.WriteLine("PASS IG list title after fourth row, conflicting IDs, automatic updates, groups, local overrides, restore without extra alerts");
        Check(feed.Command("rule:ignore:"+first.key)&&Notices(feed).Count(i=>i.ignored=="manual")==2);
        var priorRow=new InboxRow{id="/direct/t/72111",title="聯絡人",preview="先看到列表",timestamp="ago:200",incoming=true};
        var firstList=new InboxPage{state="ready",ViewerKey=owner,rows=new List<InboxRow>{priorRow}};
        var tracker=new InboxChanges();
        Action inspect=()=>feed.Accept("instagram",firstList,tracker,pop=>Check(!pop));
        inspect();inspect();
        var before=Notices(feed).Single(i=>i.title=="聯絡人");
        Check(before.direct&&!before.unread&&feed.Count==5);
        feed=new SocialNotifications(folder);
        tracker=new InboxChanges();
        priorRow.alt="/direct/t/72112";
        inspect();inspect();
        var restored=Notices(feed).Single(i=>i.title=="聯絡人");
        Check(restored.key==before.key&&restored.sourceAt==before.sourceAt&&!restored.unread);
        var push=SocialNotifications.Item("instagram",44,DateTimeOffset.UtcNow.AddSeconds(10),new[]{"Instagram","接著收到通知"});
        push.igRecipient=owner;push.igRoute=true;
        push.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/72112"});
        verified.items.Add(push);
        Check(feed.Apply(verified));
        inspect();inspect();
        var after=Notices(new SocialNotifications(folder)).Where(x=>x.igLabel=="聯絡人").ToArray();
        Check(after.Length==2&&after.Count(x=>x.unread)==1&&after.Select(x=>x.conversation).Distinct().Count()==1);
        Console.WriteLine("PASS IG list and later push retain a single conversation across identifier upgrade and restart");
        Console.WriteLine("PASS verified IG targets, non-DMs, replay, migration, encrypted rename, group exclusion and restoration");
    }
    static void CheckTiming(string folder){
        var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var day=new DateTimeOffset(DateTime.Today.AddDays(-1)).ToUnixTimeMilliseconds();
        var t=day+15*3600000+567;
        const string reference="1234567890abcdef1234";
        var row=new InboxRow{id="Lee",title="Lee",preview="more recent outgoing",LineToken="current"};
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{row}};
        var candidate=new SocialItem{source="line",key="inbox-lee",title=row.title,preview="test text",direct=true,
            threadKey=NotificationHistory.Key(row),dayOnly=true,imported=true,sourceAt=day,at=now,firstSeenAt=now,unread=true};
        var list=new List<SocialItem>{candidate};
        for(int i=0;i<7;i++)list.Add(new SocialItem{source="instagram",key="k"+i,threadKey="t"+i,direct=true,
            sourceAt=day+(18-i)*3600000,at=now,unread=i%2==1});
        Check(LineTiming.Ranked(list).IndexOf(candidate)==7);
        var q=LineTiming.Pick(page,list,now,0,null);
        Check(q!=null&&q.key==candidate.key&&q.low==day&&q.high<now);
        candidate.sourceAt=day-86400000;
        Check(LineTiming.Pick(page,list,now,0,null)==null);
        candidate.sourceAt=day;candidate.ignored="manual";
        Check(LineTiming.Pick(page,list,now,0,null)==null);
        candidate.ignored=null;
        page.rows.Add(row);Check(LineTiming.Pick(page,list,now,0,null)==null);page.rows.RemoveAt(1);
        row.IsGroup=true;Check(LineTiming.Pick(page,list,now,0,null)==null);row.IsGroup=false;
        candidate.preview="truncated…";Check(LineTiming.Pick(page,list,now,0,null)==null);candidate.preview=q.preview;
        var serializer=new JavaScriptSerializer();
        var one=new{name=row.title,match="exact",@ref=reference};
        var dir=serializer.Serialize(new{status="OK",candidates=new[]{one}});
        Check(RelayTime.Parse(q,null,dir).reference==reference);
        Check(RelayTime.Parse(q,null,serializer.Serialize(new{status="OK",candidates=new[]{one,one}})).state=="identity");
        var incoming=new{Who="other",At=t,Text=candidate.preview};
        var outgoing=new{Who="me",At=t,Text=candidate.preview};
        Func<object[],string> response=messages=>serializer.Serialize(new{Status="OK",Name=row.title,Ref=reference,Examined=messages.Length,Rows=messages});
        Check(RelayTime.Parse(q,reference,response(new object[]{incoming,incoming})).state=="ambiguous");
        Check(RelayTime.Parse(q,reference,response(new object[]{outgoing})).state=="no-match");
        Check(RelayTime.Parse(q,reference,response(new object[]{new{Who="other",At=day-1,Text=candidate.preview}})).state=="no-match");
        Check(RelayTime.Parse(q,"abcdef1234567890abcd",response(new object[]{incoming})).state=="identity");
        var peek=RelayTime.Parse(q,reference,response(new object[]{incoming,outgoing,incoming}),true);
        Check(peek.state=="ok"&&peek.incoming.Length==2&&peek.incoming.All(m=>m.Who=="other"));
        q.both=true;
        var dialog=RelayTime.Parse(q,reference,response(new object[]{incoming,outgoing,incoming}),true);
        Check(dialog.incoming.Length==3&&dialog.incoming[1].Who=="me"&&dialog.incoming[0].Who=="other");
        Check(RelayTime.Parse(q,reference,response(new object[]{outgoing}),true).state=="no-match");
        q.both=false;
        Console.WriteLine("PASS LINE explicitly requested two-sided view, incoming proof and default incoming-only peek");
        Check(RelayTime.Parse(q,"abcdef1234567890abcd",response(new object[]{incoming}),true).incoming==null);
        Check(RelayTime.Parse(q,reference,response(new object[]{outgoing}),true).state=="no-match");
        Check(RelayTime.Parse(q,reference,response(new object[]{new{Who="other",At=t,Text="unrelated"}}),true).incoming==null);
        Check(RelayTime.Parse(q,reference,response(new object[]{new{Who="other",At=day-1,Text=candidate.preview}}),true).incoming==null);
        Check(RelayTime.LiveToken(q,page)==row.LineToken);
        page.rows.Add(row);Check(RelayTime.LiveToken(q,page)==null);page.rows.RemoveAt(1);
        row.IsGroup=true;Check(RelayTime.LiveToken(q,page)==null);row.IsGroup=false;
        Console.WriteLine("PASS user-requested inbound LINE view, duplicate messages, ambiguous list and thread boundaries");
        int find=0,read=0;
        var clock=new LineTiming();
        clock.fetch=(target,id)=>{
            if(id==null)find++;else read++;
            return System.Threading.Tasks.Task.FromResult(RelayTime.Parse(target,id,id==null?dir:response(new object[]{outgoing,incoming})));
        };
        var store=new NotificationHistory(folder);
        var keys=new HashSet<string>();
        store.Load("line",list,keys);
        Func<bool> save=delegate{store.Save("line",list,keys);return !store.Error;};
        Check(!clock.Step(page,list,now,1,save));
        Check(clock.Step(page,list,now,1,save)&&find==1&&read==0);
        var restart=new List<SocialItem>();new NotificationHistory(folder).Load("line",restart,keys);
        Check(restart.Single().clockCheckAt==now);
        restart[0].direct=true;
        Check(LineTiming.Pick(page,restart,now+600000,1,null)==null);
        row.LineToken="changed";
        Check(clock.Step(page,list,now+3000,1,save)&&read==0&&candidate.dayOnly);
        row.LineToken="current";candidate.clockCheckAt=0;
        clock.Step(page,list,now+100000,1,save);
        clock.Step(page,list,now+103000,1,save);
        Check(clock.Step(page,list,now+106000,1,save)&&read==1);
        Check(clock.Step(page,list,now+109000,2,save)&&candidate.nativeAt==0);
        candidate.clockCheckAt=0;
        for(int i=0;i<5;i++)clock.Step(page,list,now+210000+i*3000,2,save);
        Check(read==2&&find==3&&candidate.nativeAt==t&&candidate.sourceAt==t&&!candidate.dayOnly&&candidate.unread);
        Check(candidate.at==now&&candidate.firstSeenAt==now&&LineTiming.Ranked(list).IndexOf(candidate)==3);
        Check(LineTiming.Pick(page,list,now+86400000L,2,null)==null);
        restart.Clear();new NotificationHistory(folder).Load("line",restart,keys);
        Check(restart.Single().nativeAt==t&&restart[0].unread&&restart[0].preview==candidate.preview);
        candidate.nativeAt=candidate.sourceAt=t-567;candidate.resolution=60;candidate.screenClock=true;
        q=LineTiming.Pick(page,list,now+86400000L,2,null);Check(q!=null&&q.low==t-567&&q.high-q.low==59999);
        Console.WriteLine("PASS bounded LINE rank crossing, exact identity, time window, ambiguous and outgoing exclusions, stale replies, cooldown and encrypted reload");
    }
    static void CheckMessengerTiming(string folder){
        long hour=3600000,minute=60000,t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-4*86400000L;
        var r=new InboxRow{id="/messages/t/991",title="Test",preview="Inbox calibration test",incoming=true,
            timestamp="ago:3600",resolution=3600};
        var m=new SocialItem{source="messenger",key="inbox-calibration",title=r.title,preview=r.preview,
            threadKey=NotificationHistory.Key(r),estimated=true,sourceAt=t+20*minute,at=t+hour+20*minute,
            firstSeenAt=t+hour+20*minute,imported=true,unread=true,direct=true};
        var peer=new SocialItem{source="line",key="inbox-peer",threadKey="peer",nativeAt=t+10*minute,
            at=t+10*minute,sourceAt=t+10*minute,direct=true};
        var page=new List<InboxRow>{r};var messages=new List<SocialItem>{m,peer};
        var observer=new MessengerTiming();
        Func<long,bool> sample=when=>observer.Observe(page,messages,when);
        Check(!sample(m.at)&&sample(m.at+3000));
        Check(m.ageWindow.sampled==m.at&&m.ageWindow.changes==0&&m.ageWindow.low<t&&m.ageWindow.high>t);
        Check(LineTiming.Ranked(messages)[0]==m);
        var ranking=messages.Concat(Enumerable.Range(0,4).Select(i=>new SocialItem{source="instagram",direct=true,
            key="id"+i,threadKey="id"+i,sourceAt=t+hour+i,at=t+hour+i})).ToList();
        Check(MessengerTiming.Boundary(ranking)=="overlap");
        long boundary=t+2*hour;
        Check(!sample(boundary-6000)&&!sample(boundary-3000));
        r.timestamp="ago:7200";Check(!sample(boundary+1000)&&m.ageWindow.changes==0);
        Check(sample(boundary+4000)&&m.ageWindow.changes==1&&m.ageWindow.low<=t&&m.ageWindow.high>=t);
        Check(m.ageWindow.high-m.ageWindow.low==184000&&Math.Abs(m.sourceAt-t)<3000&&m.nativeAt==0&&m.estimated);
        Check(LineTiming.Ranked(messages)[0]==peer&&m.unread&&m.at==m.firstSeenAt);
        Check(MessengerTiming.Boundary(ranking)=="fifth-later");
        long corrected=m.sourceAt;
        Check(!sample(boundary+7000)&&m.sourceAt==corrected);
        var h=new NotificationHistory(folder);var keys=new HashSet<string>();
        h.Load("messenger",messages,keys);
        h.Save("messenger",messages,keys);
        Check(!h.Error&&!Encoding.UTF8.GetString(File.ReadAllBytes(h.FileFor("messenger"))).Contains(r.preview));
        var saved=new List<SocialItem>();new NotificationHistory(folder).Load("messenger",saved,keys);
        var copy=saved.Single();Check(copy.sourceAt==corrected&&copy.ageWindow.changes==1&&copy.unread);
        Check(copy.ageWindow.high==m.ageWindow.high&&copy.ageWindow.low==m.ageWindow.low);
        var resumed=new MessengerTiming();
        r.timestamp="ago:10800";
        Check(!resumed.Observe(page,saved,t+3*hour+3*minute));
        Check(resumed.Observe(page,saved,t+3*hour+3*minute+3000));
        Check(copy.ageWindow.high==m.ageWindow.high&&copy.ageWindow.low==m.ageWindow.low&&!copy.ageWindow.conflict);
        r.timestamp="ago:3600";Check(!sample(boundary+10000)&&sample(boundary+13000));
        Check(m.ageWindow.conflict&&m.sourceAt==t+20*minute&&m.estimated);
        Check(MessengerTiming.Boundary(ranking)=="insufficient");
        Check(InboxTime.Merge(m,new SocialItem{nativeAt=t+567,sourceAt=t+567})&&m.ageWindow==null);
        Check(!sample(boundary+16000)&&!sample(boundary+19000)&&m.nativeAt==t+567&&m.sourceAt==m.nativeAt);
        Console.WriteLine("PASS Messenger two-sample hour transition, rank crossing, rollback, encrypted reload, no drift and native priority");

        m.nativeAt=0;m.estimated=true;m.sourceAt=t+4000;m.at=m.firstSeenAt=t+59*minute+4000;
        r.resolution=60;r.timestamp="ago:3540";observer.Clear();
        Check(!sample(m.at)&&sample(m.at+3000));
        Check(!sample(t+hour-5000)&&!sample(t+hour-2000));
        r.resolution=3600;r.timestamp="ago:3600";Check(!sample(t+hour+1000)&&sample(t+hour+4000));
        Check(m.ageWindow.low==t-17000&&m.ageWindow.high==t+19000&&m.ageWindow.changes==1);
        m.ageWindow=null;m.sourceAt=t+minute;m.firstSeenAt=m.at=t+23*hour+minute;observer.Clear();
        r.timestamp="ago:82800";Check(!sample(m.at)&&sample(m.at+3000));
        Check(!sample(t+24*hour-6000)&&!sample(t+24*hour-3000));
        r.timestamp="ago:86400";r.resolution=86400;
        Check(!sample(t+24*hour+1000)&&sample(t+24*hour+4000));
        Check(m.ageWindow.low==t-93000&&m.ageWindow.high<=t+301000&&m.ageWindow.changes==1);
        long was=m.sourceAt;
        Check(!sample(t+35*hour)&&!sample(t+35*hour+3000)&&m.sourceAt==was);
        Check(!sample(t+48*hour-5000)&&!sample(t+48*hour-2000));
        r.timestamp="ago:172800";
        Check(!sample(t+48*hour+2000)&&sample(t+48*hour+5000));
        Check(m.ageWindow.low<=t&&m.ageWindow.high>=t&&m.estimated&&!m.ageWindow.conflict);
        r.timestamp="ago:604800";r.resolution=604800;
        Check(!sample(t+168*hour+2000)&&sample(t+168*hour+5000));
        Check(m.ageWindow.step==604800&&!m.ageWindow.conflict);
        Console.WriteLine("PASS Messenger 59m to 1h, 23h to 1d, 1d to 2d, repeated day label and offline gap");

        m.ageWindow=null;m.sourceAt=t+15*minute;m.firstSeenAt=m.at=t+hour+15*minute;
        r.timestamp="ago:3600";r.resolution=3600;observer.Clear();
        foreach(string bad in new[]{"self","group","business","unknown","repeat","ignored","duplicate","truncated","wrong","invalid"}){
            var blocked=new InboxRow{id=r.id,title=r.title,preview=r.preview,incoming=true,timestamp=r.timestamp,resolution=r.resolution};
            var set=new List<InboxRow>{blocked};
            switch(bad){
                case "self":blocked.incoming=false;break;
                case "group":blocked.group=true;break;
                case "business":blocked.business=true;break;
                case "unknown":blocked.resolution=0;break;
                case "ignored":m.ignored="manual";break;
                case "duplicate":set.Add(blocked);break;
                case "repeat":messages.Add(new SocialItem{source="messenger",threadKey=m.threadKey,preview=m.preview});break;
                case "truncated":blocked.preview=m.preview=r.preview+"…";break;
                case "wrong":blocked.id+="0";break;
                case "invalid":blocked.timestamp="ago:1234";break;
            }
            Check(!observer.Observe(set,messages,m.at)&&!observer.Observe(set,messages,m.at+3000)&&m.ageWindow==null);
            m.ignored=null;m.preview=r.preview;if(messages.Count>2)messages.RemoveAt(2);
        }
        Check(!sample(m.at)&&sample(m.at+3000));
        r.timestamp="ago:7200";
        Check(!sample(t+2*hour+10*minute)&&sample(t+2*hour+10*minute+3000));
        Check(m.ageWindow.high-m.ageWindow.low>45*minute&&!m.ageWindow.conflict);
        m.ageWindow=null;m.sourceAt=m.firstSeenAt=m.at=t+3000;m.observed=true;
        r.timestamp="ago:0";r.resolution=60;observer.Clear();
        Check(!sample(t+3000)&&sample(t+6000));
        Check(!sample(t+53000)&&!sample(t+56000));
        r.timestamp="ago:60";Check(!sample(t+61000)&&sample(t+64000));
        Check(m.observed&&m.sourceAt==m.firstSeenAt&&m.nativeAt==0);
        Console.WriteLine("PASS Messenger identity, direction, truncation, duplicates, group, ignore, live receipt and gap guards");
    }
    static void CheckLineSync(string root){
        var j=new JavaScriptSerializer();
        var feed=new SocialNotifications(root);
        var tracker=new InboxChanges();
        var page=new InboxPage{state="ready",rows=new List<InboxRow>()};
        int alerts=0,reads=0,finds=0;
        const string reference="12345678901234567890";
        var messages=new List<RelayTime.Message>();
        Action<string> sample=label=>{
            var r=LineInbox.Parse(label);r.LineToken="test-token";
            page.rows=new List<InboxRow>{r};
            for(int i=0;i<2;i++)feed.Accept("line",page,tracker,pop=>{if(pop)alerts++;});
        };
        LineTiming.Fetch fixture=(q,id)=>{
            string json;
            if(id==null){
                finds++;
                json=j.Serialize(new{status="OK",candidates=new[]{new{name="Alice",match="exact",@ref=reference}}});
            }else{
                reads++;
                json=j.Serialize(new{Status="OK",Name="Alice",Ref=id,Examined=messages.Count,Rows=messages});
            }
            return System.Threading.Tasks.Task.FromResult(RelayTime.Parse(q,id,json));
        };
        Action step=()=>{feed.lineSync.fetch=fixture;feed.SyncLine(page,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());};
        sample("Alice, 2, old, 今天");
        step();Check(alerts==0&&finds==0&&feed.Count==1);
        Check(feed.Command("read"));
        sample("Alice, old, 今天");
        long t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        messages.Add(new RelayTime.Message{At=t-100000,Who="other",Text="old"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="one\ntwo"});
        messages.Add(new RelayTime.Message{At=t,Who="me",Text="outbound"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="same"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="same"});
        sample("Alice, 3, same, 今天");
        Check(alerts==1&&feed.Unread==1&&Notices(feed).Count(x=>x.lineSync=="pending")==1);
        step();Check(finds==1&&reads==0);
        // A pending reservation survives the desktop exiting between lookup and read.
        feed=new SocialNotifications(root);tracker=new InboxChanges();
        sample("Alice, 3, same, 今天");
        step();step();step();
        var got=Notices(feed);
        Check(reads==1&&alerts==1&&got.Count(x=>x.lineSync=="synced")==3&&feed.Unread==3);
        Check(got.Count(x=>x.preview=="same")==2&&got[0].lineOrder==3&&got[1].lineOrder==2);
        Check(got[2].lineBody=="one\ntwo"&&got.All(x=>x.preview!="outbound")&&got.Take(3).All(x=>x.nativeAt==t));
        Check(got.Select(x=>x.conversation).Distinct().Count()==1&&page.rows[0].count==3&&page.rows[0].unread);
        Check(!j.Serialize(feed.Packet(false)).Contains(reference)&&!j.Serialize(feed.Diagnostics()).Contains("Alice"));
        var encrypted=File.ReadAllBytes(Path.Combine(root,"previews-line.bin"));
        Check(!Encoding.UTF8.GetString(encrypted).Contains("Alice")&&!Encoding.UTF8.GetString(encrypted).Contains("same"));
        feed=new SocialNotifications(root);tracker=new InboxChanges();sample("Alice, 3, same, 今天");step();
        Check(reads==1&&feed.Unread==3&&Notices(feed)[2].lineBody=="one\ntwo");
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="same"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="fourth"});
        sample("Alice, 5, fourth, 今天");
        step();step();
        var key=Notices(feed).Single(x=>x.lineSync=="pending").key;
        Check(feed.Command("read-thread:"+key));
        step();Check(feed.Unread==0&&Notices(feed).Count(x=>x.lineSync=="synced")==5&&reads==2&&alerts==2);
        Check(page.rows[0].unread&&page.rows[0].count==5);
        Console.WriteLine("PASS LINE automatic burst, equal timestamp and text, original direction, encrypted resume, delta, local read, one alert");
        var batch=new SocialNotifications.Snapshot();
        var toast=SocialNotifications.Item("line",11,DateTimeOffset.UtcNow,new[]{"Alice","six"});
        batch.items.Add(toast);
        feed.Apply(batch);
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="six"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="seven"});
        sample("Alice, 7, seven, 今天");step();step();step();
        Check(Notices(feed).Count(x=>x.preview=="six")==1&&Notices(feed).Count(x=>x.lineSync=="synced")==7);
        var late=new SocialNotifications.Snapshot();
        late.items.Add(SocialNotifications.Item("line",12,DateTimeOffset.UtcNow,new[]{"Alice","seven"}));
        Check(!feed.Apply(late)&&Notices(feed).Count(x=>x.preview=="seven")==1);
        sample("Alice, 8, missing, 今天");step();step();step();
        Check(Notices(feed).Single(x=>x.preview=="missing").lineSync=="pending");
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="missing"});
        feed.SyncLine(page,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+10000);step();step();
        Check(Notices(feed).Count(x=>x.lineSync=="synced")==8);
        int calls=finds;
        sample("Team, 8人, 3, group, 今天");step();
        sample("LINE 官方帳號, 3, official, 今天");step();
        Check(finds==calls);
        sample("Alice, 9, nine, 今天");step();int old=reads;
        page.rows[0].LineToken="different";step();
        Check(reads==old&&finds==calls+1);
        sample("Alice, 10, ten, 今天");step();step();
        Check(feed.Command("line-sync-pause"));step();
        Check(!Notices(feed).Any(x=>x.lineSync=="pending")&&Notices(feed).Count(x=>x.lineSync=="synced")==8);
        feed=new SocialNotifications(root);tracker=new InboxChanges();
        sample("Alice, 10, ten, 今天");sample("Alice, 12, paused, 今天");
        calls=finds;step();Check(finds==calls&&feed.Command("line-sync-resume"));
        sample("Alice, 13, ignored, 今天");
        var target=Notices(feed).Single(x=>x.preview=="ignored");
        Check(feed.Command("rule:ignore:"+target.key));step();Check(finds==calls);
        Check(feed.Command("toggle:line"));step();
        Check(feed.Count==0&&reads==old+1&&!File.Exists(Path.Combine(root,"previews-line.bin")));
        Console.WriteLine("PASS LINE toast pairing, unavailable retry, group/official exclusion, identity change, pause and ignore cancellation");
        var first=new RelayTime.Message{At=t,Who="other",Text="same"};
        var last=new RelayTime.Message{At=t+400,Who="other",Text="new"};
        var outgoing=new RelayTime.Message{At=t+650,Who="me",Text="same"};
        var match=new LineTiming.Query{low=t,high=t+1500,captured=t+1000,batch=2,preview="same",thread="fixture"};
        Check(LineSync.Select(match,new[]{first,last}).state=="no-match");
        Check(LineSync.Select(match,new[]{first,outgoing}).state=="no-match");
        match.preview="new";
        var verified=LineSync.Select(match,new[]{first,last});
        Check(verified.incoming[1].order>verified.incoming[0].order&&!verified.partial);
        match.batch=60;
        Check(match.Pages==2&&LineSync.Select(match,new[]{first,last}).partial);
        match.batch=501;
        Check(match.Pages==6&&LineSync.Select(match,new[]{last,first}).state=="identity");
        Console.WriteLine("PASS LINE rejects stale matching text and outgoing echoes, orders a timed burst, marks gaps and limits pages");
    }
    static void CheckMessengerStream(string folder){
        string id="/messages/e2ee/t/12345";
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        var page=new InboxPage{state="ready",messengerWatching=true,rows=new List<InboxRow>()};
        int pops=0;long at=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Func<string,long,InboxRow> ev=(preview,seq)=>new InboxRow{id=id,title="Peer",unread=true,incoming=true,
            preview=preview,timestamp="ago:0",resolution=60,sequence=seq,eventAt=at};
        Action sample=()=>feed.Accept("messenger",page,changes,pop=>{if(pop)pops++;});
        var first=ev("old",0);first.unread=false;first.incoming=false;
        page.rows.Add(first);sample();sample();
        page.rows[0]=ev("A",0);page.messengerEvents=new List<InboxRow>{ev("A",1),ev("B",2),ev("A",3)};
        sample();
        Check(feed.Unread==3&&feed.Count==3&&feed.NewAlerts("line").Length==0&&pops==1&&
            feed.NewAlerts("messenger").Select(k=>feed.Note(k).text).SequenceEqual(new[]{"A","B","A"}));
        var items=Notices(feed);
        Check(items.Select(x=>x.messengerOrder).SequenceEqual(new long[]{3,2,1})&&items.Count(x=>x.preview=="A")==2);
        sample();Check(feed.Unread==3&&pops==1);
        page.messengerEvents.Clear();sample();sample();
        feed=new SocialNotifications(folder);changes=new InboxChanges();sample();sample();
        Check(feed.Count==3&&feed.Unread==3&&pops==1&&feed.NewAlerts("messenger").Length==0);
        var toast=new SocialNotifications.Snapshot();
        toast.items.Add(SocialNotifications.Item("messenger",84,DateTimeOffset.UtcNow,new[]{"Peer","A"}));
        Check(!feed.Apply(toast)&&feed.Count==3);
        Check(feed.Command("read-source:messenger")&&feed.Unread==0&&page.rows[0].unread);
        page.rows[0]=ev("read elsewhere",0);page.rows[0].unread=false;
        page.messengerEvents=new List<InboxRow>{ev("read elsewhere",4)};sample();sample();
        Check(feed.Unread==0&&pops==1&&Notices(feed).Count(x=>x.preview=="read elsewhere")==1);
        var bad=ev("other",5);bad.id="/messages/t/111";
        var old=ev("old",6);old.eventAt-=100000;
        var room=ev("group",7);room.group=true;
        var official=ev("company",8);official.business=true;
        var outgoing=ev("own",9);outgoing.incoming=false;
        int count=feed.Count;
        page.messengerEvents=new List<InboxRow>{bad,old,room,official,outgoing};sample();
        Check(feed.Count==count&&pops==1);
        Check(feed.Command("mute:"+items[0].key));
        page.rows[0]=ev("quiet",0);
        page.messengerEvents=new List<InboxRow>{ev("quiet",10)};sample();
        Check(feed.Unread==1&&feed.NewAlerts("messenger").Length==0&&pops==1&&Notices(feed).All(x=>x.muted));
        Check(feed.Command("mute:"+items[0].key)&&feed.Command("read:"+Notices(feed).Single(n=>n.preview=="quiet").key));
        page.rows[0].unread=false;page.rows[0].incoming=false;
        Check(feed.Command("rule:ignore:"+Notices(feed)[0].key));
        page.messengerEvents=new List<InboxRow>{ev("ignored",11)};sample();
        Check(!Notices(feed).Any(x=>x.preview=="ignored")&&feed.NewAlerts("messenger").Length==0);
        Console.WriteLine("PASS Messenger rapid A/B/A, same-tick ordering, one tray signal, restart, cross-source pairing, silent reads and exclusions");
        var history=new NotificationHistory(folder);
        var previous=new SocialItem{key="inbox-"+Guid.NewGuid().ToString("N"),source="messenger",title="Peer",threadKey=NotificationHistory.Key(first),
          at=at-3700000,sourceAt=at-3700000,unread=true,preview="words"};
        history.Load("messenger",new List<SocialItem>(),new HashSet<string>());
        history.Choose("messenger",previous.threadKey,"auto");
        history.Save("messenger",new List<SocialItem>{previous},new HashSet<string>());
        feed=new SocialNotifications(folder);changes=new InboxChanges();
        page.messengerEvents.Clear();page.rows[0]=new InboxRow{id=id,title="Peer",incoming=true,preview="words🙂",withoutEmoji="words",timestamp="ago:3600",resolution=3600};
        sample();sample();sample();
        var enriched=Notices(new SocialNotifications(folder)).Single();
        Check(enriched.key==previous.key&&enriched.preview=="words🙂"&&enriched.unread&&enriched.at==previous.at&&pops==1);
        previous.at=previous.sourceAt=at-8*86400000L;previous.listOnly=previous.imported=previous.estimated=true;
        previous.unread=false;
        history.Save("messenger",new List<SocialItem>{previous},new HashSet<string>());
        feed=new SocialNotifications(folder);changes=new InboxChanges();
        page.rows[0].timestamp="ago:604800";page.rows[0].resolution=604800;
        sample();sample();sample();
        var older=Notices(new SocialNotifications(folder)).Single();
        Check(older.preview=="words"&&older.at==previous.at&&older.sourceAt==previous.sourceAt&&!older.unread);
        Console.WriteLine("PASS Messenger verified emoji repair in place, older snapshot unchanged, no duplicate, popup or unread change");
    }
    static void CheckPreviewRecovery(string root,string first,string second){
        var archive=new LinePreviewPhotos(root);
        var r=new InboxRow{id="Person",title="Person",preview="at present",LineToken="live"};
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{r}};
        var key=NotificationHistory.Key(r);
        long t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var anchor=new SocialItem{key="inbox-anchor",source="line",title=r.title,threadKey=key,preview="after",lineId="old",
            nativeCount=2,nativeAt=t,avatar=first,avatarKind="lineContact",unread=true};
        var extra=new SocialItem{key="inbox-extra",source="line",title=r.title,threadKey=key,preview="previous",
            lineId="verified",nativeAt=t-1000,imported=true,unread=false};
        var rows=new List<SocialItem>{anchor,extra};
        page.rows.Add(r);Check(archive.AttachVerified(rows,page)==0);page.rows.RemoveAt(1);
        r.IsGroup=true;Check(archive.AttachVerified(rows,page)==0);r.IsGroup=false;
        extra.ignored="manual";Check(archive.AttachVerified(rows,page)==0);extra.ignored=null;
        extra.lineId=null;Check(archive.AttachVerified(rows,page)==0);extra.lineId="verified";
        anchor.nativeAt=t-90000000L;Check(archive.AttachVerified(rows,page)==0);anchor.nativeAt=t;
        var other=new SocialItem{key="inbox-other",source="line",title=r.title,threadKey=key,preview="another",lineId="different",
            nativeCount=1,nativeAt=t-2000,avatar=second,avatarKind="lineContact",lineToken="not-this-element"};
        rows.Add(other);Check(archive.AttachVerified(rows,page)==0);
        anchor.lineToken="live";
        Check(archive.AttachVerified(rows,page)==1&&extra.avatar==first&&anchor.unread&&!extra.unread);
        Check(archive.AttachVerified(rows,page)==0&&other.avatar==second);
        archive.Sync(rows);extra.avatar=null;
        var reload=new LinePreviewPhotos(root);reload.Restore(rows);
        Check(extra.avatar==first&&reload.Restored==3);
        rows.Remove(other);extra.avatar=null;anchor.lineToken="new-process";
        Check(archive.AttachVerified(rows,page)==1&&extra.avatar==first&&extra.lineToken=="live");
        reload.Clear();Directory.Delete(root);
        Console.WriteLine("PASS LINE separate recovery keys, unique verified donor, ambiguous, stale, group, ignored and encrypted restart");
        var status=new SocialItem{key="inbox-count",threadKey="ig1",source="instagram",direct=true,at=t,preview="2則新訊息",unread=true};
        Check(SocialNotifications.InstagramSummary(status)==2&&status.preview=="2則新訊息"&&status.unread);
        status.windowsAt=t;Check(SocialNotifications.InstagramSummary(status)==0);
        status.windowsAt=0;status.key="instagram-push";Check(SocialNotifications.InstagramSummary(status)==0);
        status.key="inbox-count";status.preview="您有 14 則新訊息！";Check(SocialNotifications.InstagramSummary(status)==14);
        status.preview="2 new messages";Check(SocialNotifications.InstagramSummary(status)==2);
        status.preview="有 2 則新訊息嗎？";Check(SocialNotifications.InstagramSummary(status)==0);
        status.preview="2 則新訊息";status.source="line";Check(SocialNotifications.InstagramSummary(status)==0);
        Console.WriteLine("PASS Instagram count-only list states, independent push bodies and unchanged unread");
    }
    static void CheckUpdateFeed(){
        string version="0.10.0",filename="NovaHub-"+version+"-setup.exe";
        string root=HubRelease.Repo+"/releases/download/v"+version+"/";
        string digest=new string('a',64);
        var sums=Encoding.ASCII.GetBytes(digest+"  "+filename+"\n");
        var file=new HubRelease.Asset{name=filename,size=140,state="uploaded",browser_download_url=root+filename,digest="sha256:"+digest};
        var manifest=new HubRelease.Asset{name="SHA256SUMS.txt",state="uploaded",size=sums.Length,browser_download_url=root+"SHA256SUMS.txt",
            digest="sha256:"+HubRelease.Hash(new MemoryStream(sums))};
        var doc=new HubRelease.Entry{tag_name="v"+version,html_url=HubRelease.Repo+"/releases/tag/v"+version,published_at="2026-01-15T00:00:00Z",assets=new[]{file,manifest},draft=false,prerelease=false};
        Func<string,HubRelease> read=v=>HubRelease.Read(new JavaScriptSerializer().Serialize(doc),v);
        Action reject=()=>{
            try{read("0.2.0");}catch(InvalidDataException){return;}catch(InvalidOperationException){return;}
            Check(false);
        };
        Check(HubRelease.Repo=="https://github.com/Ryan529616/NovaHub"&&HubRelease.Latest=="https://api.github.com/repos/Ryan529616/NovaHub/releases/latest");
        var newer=read("0.9.9");
        Check(newer.Number==version&&read(version)==null&&read("1.0.0")==null);
        newer.ValidateManifest(new MemoryStream(sums));
        var wrong=(byte[])sums.Clone();wrong[0]=(byte)'f';
        bool denied=false;
        try{newer.ValidateManifest(new MemoryStream(wrong));}catch(InvalidDataException){denied=true;}
        Check(denied);
        file.name="Agent-Hub-"+version+"-setup.exe";reject();file.name=filename;
        string canonical=doc.html_url;
        doc.html_url=canonical.Replace("/NovaHub/","/agent-hub/");reject();doc.html_url=canonical;
        doc.draft=true;reject();doc.draft=false;
        doc.prerelease=true;reject();doc.prerelease=false;
        doc.assets=new[]{file,file,manifest};reject();doc.assets=new[]{file,manifest};
        doc.tag_name="v2.0.0-rc1";reject();doc.tag_name="v"+version;
        file.browser_download_url="https://example.org/"+filename;reject();file.browser_download_url=root+filename;
        file.size=0;reject();file.size=140;
        file.digest=null;reject();
        Check(HubRelease.DownloadHost(new Uri("https://release-assets.githubusercontent.com/download")));
        foreach(var bad in new[]{"https://objects.githubusercontent.com.bad.invalid/x","http://release-assets.githubusercontent.com/a","https://x@objects.githubusercontent.com/a","https://127.0.0.1/a"})
            Check(!HubRelease.DownloadHost(new Uri(bad)));
        Console.WriteLine("PASS stable release version order, strict assets, hash manifest and redirect hosts");
    }
    static void CheckHistoryBounds(string folder){
        var history=new NotificationHistory(folder);
        var empty=new List<SocialItem>();
        var seen=new HashSet<string>();
        foreach(string source in SocialNotifications.Sources)history.Load(source,empty,seen);
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var items=new List<SocialItem>();
        foreach(string source in SocialNotifications.Sources){
            for(int n=0;n<NotificationHistory.Limit;n++){
                var item=new SocialItem{key="inbox-"+source+n,source=source,at=now-600000+n*1000,
                    title="Test",preview="example "+n,unread=n==0,listOnly=n==1};
                if(source=="instagram"){item.igId="id"+n;item.igBody=new String('測',4096);}
                items.Add(item);
            }
            history.Save(source,items,seen);
            Check(!history.Error);
        }
        Check(new FileInfo(history.FileFor("instagram")).Length>4194304);
        var feed=new SocialNotifications(folder);
        int all=SocialNotifications.Sources.Length*NotificationHistory.Limit;
        Check(feed.Count==all);
        var batch=new SocialNotifications.Snapshot();
        batch.items.Add(SocialNotifications.Item("threads",1,DateTimeOffset.UtcNow.AddSeconds(1),new[]{"Test","new text"}));
        feed.Apply(batch);
        var reloaded=new SocialNotifications(folder);
        Check(reloaded.Count==all);
        var single=new NotificationHistory(folder);
        var rows=new List<SocialItem>();
        foreach(string s in SocialNotifications.Sources)single.Load(s,rows,seen);
        Check(!single.Error&&rows.Count==all&&single.Removed("threads")==1&&single.Removed("instagram")==0);
        Check(rows.Any(x=>x.key=="inbox-threads0"&&x.unread)&&!rows.Any(x=>x.key=="inbox-threads1"));
        Check(rows.Any(x=>x.preview=="new text")&&rows.Count(x=>x.individual)==512);
        var unique=new List<string>();
        foreach(var row in rows)row.avatar="data:image/jpeg;base64,AAAA";
        var compact=SocialNotifications.CompactPhotos(rows,unique);
        Check(compact.All(x=>x.avatar=="@0")&&unique.Count==1&&rows.All(x=>x.avatar==unique[0]));
        var json=new JavaScriptSerializer{MaxJsonLength=67108864}.Serialize(reloaded.Packet(false,false,true,null,true));
        Check(json.Contains("\"removed\":1")&&!json.Contains("\"igId\"")&&!json.Contains("\"threadKey\""));
        Console.WriteLine("PASS 2048 previews, independent eviction, >4 MB IG restart, compact photos and no raw identifiers");
    }
    static void CheckConnectionLog(string folder){
        var feed=new SocialNotifications(folder);
        var j=new JavaScriptSerializer();
        var changes=new InboxChanges();
        foreach(var failure in new[]{"offline","timeout","starting"})
            feed.Accept("messenger",InboxPage.Failed(failure),changes,p=>Check(!p));
        string pulse=j.Serialize(feed.SyncPulse());
        Check(pulse.Contains("\"consecutive\":2")&&pulse.Contains("\"reason\":\"timeout\"")&&pulse.Contains("\"interruptions\":1"));
        feed.Accept("messenger",new InboxPage{state="ready",rows=new List<InboxRow>()},changes,p=>Check(!p));
        pulse=j.Serialize(feed.SyncPulse());
        Check(pulse.Contains("\"consecutive\":0")&&!pulse.Contains("\"recovered\":0"));
        feed.Accept("messenger",InboxPage.Failed("example-private-text"),changes,p=>Check(!p));
        pulse=j.Serialize(feed.SyncPulse());
        Check(!pulse.Contains("example-private-text")&&pulse.Contains("\"interruptions\":2"));
        Check(feed.Command("toggle:messenger")&&!j.Serialize(feed.ListChecks()).Contains("messenger"));
        Console.WriteLine("PASS transient failures coalesce, recovery recorded, source disable clears diagnostic state");
    }
    static void CheckRecovery(){
        var desktop=new InboxRecovery(true);
        int attempts=0;
        long last=-3000;
        string[] transient={"closed","search","route","timeout"};
        for(long tick=0;tick<7L*86400000;tick+=3000){
            if(!desktop.Due(tick))continue;
            Check(tick-last>=3000&&tick-last<=60000);
            desktop.Result(transient[attempts++%transient.Length],tick);
            last=tick;
        }
        Check(attempts>10080&&attempts<10100&&desktop.Due(last-90000));
        desktop.Result("ready",last);desktop.Result("route",last);
        Check(desktop.RetryAt==last+3000);
        desktop.Result("login",last);Check(!desktop.Due(last+86400000));
        Console.WriteLine("PASS seven virtual days at 3s intervals, LINE transient polls "+attempts+", reset, clock rollback and auth stop");
        var retry=new InboxRecovery();
        long now=1000;
        foreach(int seconds in new[]{3,6,12,24,48,60,60}){
            retry.Result("offline",now);
            now+=seconds*1000;
            Check(!retry.Due(now-1)&&retry.Due(now));
            retry.Result("starting",now);
        }
        retry.Result("ready",now);
        retry.Result("error",now);
        Check(retry.RetryAt==now+3000);
        foreach(string reason in new[]{"login","account","route","prompt","signingIn"}){
            retry.Result(reason,now);
            Check(!retry.Due(long.MaxValue));
            int prior=retry.Epoch;
            retry.Reset();
            Check(retry.Due(now)&&prior!=retry.Epoch);
        }
        for(int i=0;i<7;i++)Check(retry.Result("starting",now)=="starting");
        Check(retry.Result("starting",now)=="error"&&retry.RetryAt>now);
        var pending=new System.Threading.Tasks.TaskCompletionSource<InboxPage>();
        try{InboxRecovery.Bounded(pending.Task,1).GetAwaiter().GetResult();Check(false);}
        catch(TimeoutException){}
        pending.SetException(new IOException());
        var ready=System.Threading.Tasks.Task.FromResult(InboxPage.Failed("ready"));
        Check(InboxRecovery.Bounded(ready,500).GetAwaiter().GetResult().state=="ready");
        Console.WriteLine("PASS bounded reconnect, late fault, manual reset, auth stops and capped backoff");
    }
    static void CheckStorage(string folder,string photo){
        var feed=new SocialNotifications(folder);
        var group=new SocialNotifications.Snapshot();
        for(int n=1;n<=6;n++){
            var entry=SocialNotifications.Item(n==6?"threads":"messenger",(uint)n,DateTimeOffset.UtcNow.AddSeconds(n),new[]{"Friend "+n,"Text "+n});
            entry.avatar=photo;
            group.items.Add(entry);
        }
        Check(feed.Apply(group));
        for(int n=0;n<6;n++)if(n!=1)Check(feed.Command("read:"+group.items[n].key));
        Check(feed.Command("pin:"+group.items[2].key)&&feed.Command("mute:"+group.items[3].key));
        Check(feed.Command("remind:"+group.items[4].key+":1"));
        var json=new JavaScriptSerializer();
        Func<int> revision=()=>(int)json.Deserialize<Dictionary<string,object>>(json.Serialize(feed.Packet(false)))["revision"];
        int rev=revision();
        string usage=json.Serialize(feed.StorageUsage());
        Check(usage.Contains("\"removable\":1")&&!usage.Contains("Text")&&!usage.Contains("Friend")&&!usage.Contains("base64"));
        Check(feed.Clean("read","messenger",rev-1)=="changed"&&feed.Clean("read","..",rev)=="changed");
        var history=new NotificationHistory(folder);
        string other=history.FileFor("threads");
        byte[] untouched=File.ReadAllBytes(other);
        var photos=new ToastPhotos(folder);
        photos.Sync("messenger",group.items);
        Check(File.Exists(photos.PathFor("messenger")));
        Check(feed.Clean("photos","messenger",rev)=="ok"&&!File.Exists(photos.PathFor("messenger")));
        Check(Notices(feed).Count(i=>i.source=="messenger"&&i.avatar!=null)==0);
        Check(feed.Clean("read","messenger",revision())=="ok");
        var saved=Notices(new SocialNotifications(folder));
        Check(saved.Length==5&&saved.Any(i=>i.unread)&&saved.Any(i=>i.muted)&&saved.Any(i=>i.pinned)&&saved.Any(i=>i.remindAt==1));
        Check(File.ReadAllBytes(other).SequenceEqual(untouched));
        using(File.Open(other,FileMode.Open,FileAccess.Read,FileShare.None)){
            Check(feed.Clean("read","threads",revision())=="storage");
        }
        Check(feed.Count==5&&File.ReadAllBytes(other).SequenceEqual(untouched));
        Console.WriteLine("PASS source-only cleanup, protected rows, stale revision, write failure and encrypted restart");
    }
    static void CheckListChecks(string folder){
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        var json=new JavaScriptSerializer();
        Func<string> pulse=()=>json.Serialize(feed.SyncPulse());
        var r=LineInbox.Parse("Sample, do not forward this text, 昨天");
        var page=new InboxPage{state="ready",rows=new List<InboxRow>{r}};
        feed.Accept("line",page,changes,p=>Check(!p));
        var first=pulse();
        Check(first.Contains("\"successes\":{\"line\":")&&!first.Contains("do not forward")&&!first.Contains("avatar")&&!first.Contains("items"));
        var success=first.Split(new[]{"\"successes\":"},StringSplitOptions.None)[1].Split('}')[0];
        feed.Accept("line",InboxPage.Failed("offline"),changes,p=>Check(!p));
        Check(pulse().Contains("\"successes\":"+success+"}"));
        Check(json.Serialize(feed.Packet(false)).Contains("\"line\":\"offline\""));
        Check(feed.Command("toggle:line"));
        Check(pulse().Contains("\"successes\":{}")&&pulse().Contains("\"attempts\":{}"));
        feed.Accept("line",page,changes,p=>Check(false));
        Check(pulse().Contains("\"successes\":{}"));
        Console.WriteLine("PASS list success survives offline, clears on disable, no messages in health pulse");
    }
    static long Millis(){return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}
    static InboxPage List(string viewer,params InboxRow[] rows){
        return new InboxPage{state="ready",ViewerKey=viewer,rows=rows.ToList()};
    }
    static InboxRow Unread(string id,string text,int count=1){
        return new InboxRow{id="/messages/t/"+id,title="Friend "+id,preview=text,incoming=true,unread=true,count=count,timestamp="ago:60"};
    }
    // Reads one list twice, the way the poll does, and returns how often that alerted.
    static int Twice(InboxSources sources,List<bool> alerts,string source,Func<InboxPage> page){
        int before=alerts.Count(p=>p);
        sources.Record(source,page());sources.Record(source,page());
        return alerts.Count(p=>p)-before;
    }
    static void CheckGaps(string folder){
        string me=NotificationHistory.Viewer("messenger","12345678");
        foreach(string failure in new[]{"timeout","error","offline","closed"}){
            var feed=new SocialNotifications(Path.Combine(folder,failure));
            var alerts=new List<bool>();
            using(var sources=new InboxSources(feed,p=>alerts.Add(p))){
                Func<string,Func<InboxPage>,int> read=(s,page)=>Twice(sources,alerts,s,page);
                Action<string> gap=s=>{sources.Record(s,InboxPage.Failed(failure));sources.seen[s].lastPoll-=60000;};
                Func<InboxPage> first=()=>List(me,Unread("1","before"),Unread("2","older"));
                Check(read("messenger",first)==0&&feed.Count==2&&feed.UnreadFor("messenger")==2);
                Check(read("messenger",first)==0);
                // One late or failed read, then what came in meanwhile: in a known chat and in two new ones.
                gap("messenger");
                Func<InboxPage> later=()=>List(me,Unread("4","new chat"),Unread("3","another chat"),Unread("1","during the gap",2),Unread("2","older"));
                Check(read("messenger",later)==1&&feed.Count==5&&feed.UnreadFor("messenger")==5);
                Check(read("messenger",later)==0);gap("messenger");Check(read("messenger",later)==0&&feed.Count==5);
                // Windows already announced this one while the list could not be read.
                gap("messenger");
                sources.seen["messenger"].lastPoll-=540000;feed.baseline-=TimeSpan.FromMinutes(10).Ticks;
                var toast=new SocialNotifications.Snapshot();
                toast.items.Add(SocialNotifications.Item("messenger",50,DateTimeOffset.UtcNow.AddMinutes(-5),new[]{"Friend 2","by toast"}));
                Check(feed.Apply(toast));
                Func<InboxPage> both=()=>List(me,Unread("2","by toast",2),Unread("4","new chat"),Unread("3","another chat"),Unread("1","during the gap",2));
                Check(read("messenger",both)==0&&Notices(feed).Count(i=>i.preview=="by toast")==1);
                // A chat far down the list only moved into view. It is not news.
                gap("messenger");
                Check(read("messenger",()=>List(me,Unread("2","by toast",2),Unread("4","new chat"),Unread("3","another chat"),
                    Unread("1","during the gap",2),Unread("9","long ago")))==0);
                Check(feed.Count==7);
                // After signing in again, or after consent was given again, the list is imported.
                sources.Record("messenger",InboxPage.Failed("login"));
                sources.Reset("messenger",true);
                Check(read("messenger",()=>List(me,Unread("5","after sign-in"),Unread("2","by toast",2)))==0&&feed.Count==8);
                sources.Reset("messenger");
                Check(read("messenger",()=>List(me,Unread("6","after consent"),Unread("5","after sign-in")))==0&&feed.Count==9);
                // LINE has no account id. A list with nothing in common is not a continuation.
                Func<string,InboxRow> line=text=>LineInbox.Parse(text);
                Check(read("line",()=>List(null,line("Alice, 1, hello, 今天"),line("Bob, 1, hi, 今天")))==0);
                gap("line");
                Check(read("line",()=>List(null,line("Alice, 2, second, 今天"),line("Bob, 1, hi, 今天")))==1);
                // Windows announced Bob's sticker in its own words. The list adds the row without a second alert.
                gap("line");
                sources.seen["line"].lastPoll-=540000;feed.baseline-=TimeSpan.FromMinutes(10).Ticks;
                toast=new SocialNotifications.Snapshot();
                toast.items.Add(SocialNotifications.Item("line",60,DateTimeOffset.UtcNow.AddMinutes(-5),new[]{"Bob","Bob sent a sticker."}));
                Check(feed.Apply(toast));
                int rows=feed.Count;
                Check(read("line",()=>List(null,line("Bob, 2, [sticker], 今天"),line("Alice, 2, second, 今天")))==0&&feed.Count==rows+1);
                Check(Notices(feed).Single(i=>i.preview=="[sticker]").unread);
                // Without such an announcement it is news.
                gap("line");
                Check(read("line",()=>List(null,line("Alice, 3, third, 今天"),line("Bob, 2, [sticker], 今天")))==1);
                gap("line");
                Check(read("line",()=>List(null,line("Carol, 1, other account, 今天"),line("Dave, 1, too, 今天")))==0);
            }
        }
        // The same memory must not carry one person's list over to another.
        var changes=new InboxChanges();
        changes.For("a");
        changes.Observe(new List<InboxRow>{Unread("1","mine")},null);
        changes.For(null);Check(changes.lastPoll>0);
        changes.For("b");Check(changes.lastPoll==0);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS messages from a reading gap alert once; first list, sign-in, consent, other account and Windows duplicates stay silent");
    }
    static void CheckUnknownViewer(string folder){
        var feed=new SocialNotifications(folder);
        var alerts=new List<bool>();
        string me=NotificationHistory.Viewer("messenger","12345678"),other=NotificationHistory.Viewer("messenger","87654321");
        var json=new JavaScriptSerializer();
        using(var sources=new InboxSources(feed,p=>alerts.Add(p))){
            // Until an account is known there is nothing to mix up.
            Check(Twice(sources,alerts,"messenger",()=>List(null,Unread("1","before")))==0&&feed.Count==1);
            Check(Twice(sources,alerts,"messenger",()=>List(me,Unread("1","before")))==0&&feed.Count==1);
            Check(Twice(sources,alerts,"messenger",()=>List(null,Unread("2","whose?"),Unread("1","before")))==0);
            Check(feed.Count==1&&!feed.AccountMismatch("messenger")&&json.Serialize(feed.Packet(false)).Contains("\"messenger\":\"starting\""));
            feed.Accept("messenger",List(null,Unread("2","whose?")),new InboxChanges(),p=>Check(!p));
            Check(feed.Count==1);
            for(int n=0;n<5;n++)sources.Record("messenger",List(null,Unread("2","whose?")));
            // Not a mismatch, but a page that never says who it is gets rebuilt like any other failed one.
            sources.Record("messenger",List(null,Unread("2","whose?")));
            Check(json.Serialize(feed.Packet(false)).Contains("\"messenger\":\"error\"")&&!feed.AccountMismatch("messenger"));
            Check(Twice(sources,alerts,"messenger",()=>List(me,Unread("2","mine"),Unread("1","before")))==1&&feed.Count==2);
            sources.Record("messenger",List(other,Unread("3","theirs")));
            Check(feed.AccountMismatch("messenger")&&feed.Count==2);
        }
        Directory.Delete(folder,true);
        Console.WriteLine("PASS an unreadable Messenger account id holds the list back and retries, a different one still blocks");
    }
    static void CheckTipPictures(string folder){
        string photo;
        using(var image=new Bitmap(96,64))using(var g=Graphics.FromImage(image))using(var output=new MemoryStream()){
            // The sides of a wide photo are cut off.
            g.Clear(Color.Red);g.FillRectangle(Brushes.Blue,16,0,64,64);
            image.Save(output,ImageFormat.Jpeg);photo="data:image/jpeg;base64,"+Convert.ToBase64String(output.ToArray());
        }
        var badges=Directory.CreateDirectory(Path.Combine(folder,"badges")).FullName;
        using(var art=new Bitmap(64,64))using(var g=Graphics.FromImage(art)){g.Clear(Color.Lime);art.Save(Path.Combine(badges,"line.png"),ImageFormat.Png);}
        Func<Color,Color,bool> near=(a,b)=>Math.Abs(a.R-b.R)<12&&Math.Abs(a.G-b.G)<12&&Math.Abs(a.B-b.B)<12&&a.A>240;
        Action<string,string,bool,Color,Color> draw=(source,data,locked,middle,corner)=>{
            using(var b=TipPicture.Draw(new TipNote{key="k",source=source,name="A",text="B",photo=data},locked,folder)){
                Check(b.Width==b.Height&&near(b.GetPixel(40,72),middle)&&near(b.GetPixel(118,138),corner));
            }
        };
        var green=Color.FromArgb(6,134,68);
        draw("line",photo,false,Color.Blue,Color.Lime);
        using(var b=TipPicture.Draw(new TipNote{source="line",photo=photo},false,folder)){
            // Round photo, and a clear ring around the icon.
            Check(b.GetPixel(2,2).A==0&&b.GetPixel(141,2).A==0&&b.GetPixel(83,112).A==0&&near(b.GetPixel(5,72),Color.Blue));
        }
        // No photo, an unusable one or a locked screen leaves only the app's icon.
        foreach(var bad in new[]{null,"","data:image/jpeg;base64,AAAA","data:image/jpeg;base64,!","https://example.test/a.jpg"})
            draw("line",bad,false,Color.Lime,Color.Lime);
        draw("line",photo,true,Color.Lime,Color.Lime);
        // Without artwork on this computer the mark is drawn.
        File.Delete(Path.Combine(badges,"line.png"));
        using(var b=TipPicture.Draw(new TipNote{source="line"},false,folder))Check(near(b.GetPixel(20,72),green)&&b.GetPixel(2,2).A==0);
        foreach(var source in SocialNotifications.Sources)using(var b=TipPicture.Draw(new TipNote{source=source,photo=photo},false,folder))
            Check(near(b.GetPixel(40,72),Color.Blue)&&b.GetPixel(115,90).A>240);
        Directory.Delete(badges,true);
        Console.WriteLine("PASS tips show the sender's photo with the app's icon, or only the icon when there is no photo or the screen is locked");
    }
    static void CheckTips(string folder){
        Func<string,string,string,TipNote> note=(key,name,text)=>new TipNote{key=key,source=key.StartsWith("l")?"line":"instagram",name=name,text=text};
        var one=TipNote.Words(new[]{note("i1","王小明","晚上\n要吃什麼？")},false);
        Check(one.SequenceEqual(new[]{"Instagram · 王小明","晚上 要吃什麼？"}));
        var two=new[]{note("l1","阿華","first"),note("l2","研究室群組","second")};
        Check(TipNote.Words(two,false).SequenceEqual(new[]{"LINE · 研究室群組","second\n另有 1 則新訊息"}));
        // Names and text stay off the lock screen.
        Check(TipNote.Words(two,true).SequenceEqual(new[]{"NovaHub","LINE 有 2 則新訊息"}));
        Check(TipNote.Words(new[]{note("i1","","")},false).SequenceEqual(new[]{"Instagram","傳來新訊息"}));
        var full=TipNote.Words(Enumerable.Repeat(note("i1",new string('名',300),new string('字',4000)),999).ToList(),false);
        Check(full[0].Length<=63&&full[1].Length<=255&&full[1].EndsWith("另有 998 則新訊息"));
        var known=new Dictionary<string,TipNote>();
        foreach(var n in new[]{note("i1","A","1"),note("i2","B","2"),note("i3","C","3"),note("l1","D","4")})known[n.key]=n;
        Func<string,TipNote> look=k=>known.ContainsKey(k)?known[k]:null;
        var queue=new TipQueue();
        Func<long,string> next=t=>String.Join(",",queue.Next(look,t).Select(n=>n.key));
        queue.Add(new[]{"i1"});Check(next(0)=="i1"&&queue.Empty);
        // Later ones from the same app wait together. Another app does not wait for them.
        queue.Add(new[]{"i2"});queue.Add(new[]{"i2","i3"});queue.Add(new[]{"l1"});
        Check(next(5000)=="l1"&&!queue.Empty&&next(11999)==""&&next(12000)=="i2,i3"&&queue.Empty);
        // A message that was read while it waited never pops up.
        queue.Add(new[]{"i1","i2"});known.Remove("i1");Check(next(30000)=="i2");
        queue.Add(new[]{"i3"});known.Remove("i3");Check(next(60000)==""&&queue.Empty);
        CheckTipPictures(folder);
        string account=NotificationHistory.InstagramAccount("1234567");
        var feed=new SocialNotifications(folder);
        var batch=new SocialNotifications.Snapshot();
        var push=SocialNotifications.Item("instagram",5,DateTimeOffset.UtcNow.AddSeconds(1),new[]{"Instagram","明天見"});
        push.igRoute=true;push.igRecipient=account;push.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/123456"});push.avatar="photo";
        batch.items.Add(push);feed.Apply(batch);
        Check(feed.Note(push.key).name==""||feed.Note(push.key).name.StartsWith("IG 私訊"));
        Check(feed.Command("ig:0:"+push.key+":小美")&&feed.Note(push.key).name=="小美"&&feed.Note(push.key).text=="明天見"&&feed.Note(push.key).photo=="photo");
        Check(feed.Command("read:"+push.key)&&feed.Note(push.key)==null&&feed.Note("missing")==null);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS tips name the app, the sender and the message, combine bursts, drop read messages and keep the lock screen private");
    }
    static void CheckReadOnPlatform(string folder){
        long t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string me=NotificationHistory.Viewer("messenger","12345678");
        var feed=new SocialNotifications(folder);
        feed.baseline-=TimeSpan.FromMinutes(1).Ticks;
        var changes=new InboxChanges();
        InboxPage page=null;
        // What the list shows at a given second, without waiting for it.
        Func<int,bool,InboxRow[],bool> see=(second,sync,list)=>{
            page=List(me,list);changes.Observe(page.rows,null,null,null,t+second*1000);
            return sync&&feed.ReadOnPlatform("messenger",page,t+second*1000);
        };
        Func<string,string,InboxRow> read=(id,text)=>{var r=Unread(id,text,0);r.unread=false;return r;};
        Action<int,string,string> deliver=(second,id,text)=>{
            var batch=new SocialNotifications.Snapshot();
            var item=SocialNotifications.Item("messenger",(uint)(second+500),DateTimeOffset.FromUnixTimeMilliseconds(t+second*1000),new[]{"Friend "+id,text});
            item.threadKey=NotificationHistory.Key(Unread(id,text));
            batch.items.Add(item);feed.Apply(batch);
        };
        deliver(0,"1","one");deliver(1,"2","two");
        Check(feed.Unread==2);
        for(int s=2;s<=20;s+=3)Check(!see(s,true,new[]{Unread("1","one"),Unread("2","two")}));
        // Read on the phone. The other conversation stays unread.
        Check(!see(23,true,new[]{read("1","one"),Unread("2","two")})&&!see(30,true,new[]{read("1","one"),Unread("2","two")}));
        Check(see(33,true,new[]{read("1","one"),Unread("2","two")})&&feed.Unread==1&&Notices(feed).Single(x=>x.unread).preview=="two");
        // A list that has not caught up with a new message is not a read receipt.
        deliver(40,"1","new");
        for(int s=42;s<=90;s+=6)Check(!see(s,true,new[]{read("1","one"),Unread("2","two")}));
        // It catches up, and the unread badge follows a moment later.
        Check(!see(93,true,new[]{read("1","new")})&&!see(96,true,new[]{Unread("1","new")})&&feed.Unread==2);
        // A status line over an unread chat is no receipt either.
        Func<InboxRow> typing=()=>{var r=read("1","正在輸入");r.marked=true;return r;};
        for(int s=99;s<=180;s+=9)Check(!see(s,true,new[]{typing()}));
        // Read at once, before the list ever showed a badge.
        Check(!see(183,true,new[]{read("1","new")})&&see(195,true,new[]{read("1","new")})&&feed.Unread==1);
        // After a gap the list has to settle again. Ambiguous rows say nothing.
        Check(!see(400,true,new[]{read("2","two")})&&!see(405,true,new[]{read("2","two")}));
        for(int s=408;s<=430;s+=6)Check(!see(s,true,new[]{read("2","two"),read("2","two")}));
        Check(!see(433,true,new[]{read("2","two")})&&see(444,true,new[]{read("2","two")})&&feed.Unread==0);
        // The regular poll applies it and tells the page, without an alert. It holds after a restart.
        feed=new SocialNotifications(Path.Combine(folder,"poll"));changes=new InboxChanges();feed.readDelay=0;
        int packets=0;
        Action<InboxRow> poll=r=>feed.Accept("messenger",List(me,r),changes,pop=>{Check(!pop);packets++;});
        poll(Unread("1","one"));poll(Unread("1","one"));Check(feed.Unread==1);
        packets=0;poll(read("1","one"));Check(feed.Unread==0&&packets==1);
        Check(new SocialNotifications(Path.Combine(folder,"poll")).Unread==0);
        // Another Instagram account's list never touches this one's messages.
        string a=NotificationHistory.InstagramAccount("1234567"),b=NotificationHistory.InstagramAccount("7654321");
        var ig=new SocialNotifications(Path.Combine(folder,"ig"));
        ig.baseline-=TimeSpan.FromMinutes(1).Ticks;
        var push=SocialNotifications.Item("instagram",9,DateTimeOffset.FromUnixTimeMilliseconds(t),new[]{"Instagram","hi"});
        push.igRoute=true;push.igRecipient=a;push.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/123456"});
        var pushed=new SocialNotifications.Snapshot();pushed.items.Add(push);ig.Apply(pushed);
        Func<string,InboxPage> direct=viewer=>new InboxPage{state="ready",ViewerKey=viewer,rows=new List<InboxRow>{
            new InboxRow{id="/direct/t/123456",title="Sam",preview="hi",ReadSince=t+1000}}};
        Check(ig.Unread==1&&!ig.ReadOnPlatform("instagram",direct(b),t+90000)&&!ig.ReadOnPlatform("instagram",direct(null),t+90000));
        Check(ig.ReadOnPlatform("instagram",direct(a),t+90000)&&ig.Unread==0);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS a conversation read on its platform is read here, never from a lagging list, a status line, a gap or another account");
    }
    static void CheckSentMessages(string folder){
        var json=new JavaScriptSerializer();
        long t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Func<SocialNotifications,List<SentLine>> shown=f=>Notices(f).Where(x=>x.sent!=null).SelectMany(x=>x.sent).OrderBy(x=>x.at).ToList();
        Func<SocialNotifications,string> words=f=>String.Join("|",shown(f).Select(x=>x.text));
        // Lists: only the last message, only with the platform's own "You:", only next to a saved chat.
        string me=NotificationHistory.Viewer("messenger","12345678");
        string file=Path.Combine(folder,"list");
        var feed=new SocialNotifications(file);var changes=new InboxChanges();
        int packets=0;
        Action<InboxRow[]> poll=r=>{for(int i=0;i<2;i++)feed.Accept("messenger",List(me,r),changes,pop=>{Check(!pop);packets++;});};
        Func<string,string,string,InboxRow> mine=(id,text,age)=>{
            var r=Unread(id,"你："+text,0);r.unread=r.incoming=false;r.sent=text;r.timestamp=age;r.resolution=60;return r;};
        poll(new[]{Unread("1","hello"),mine("2","nobody saved","ago:60")});
        Check(feed.Count==1&&shown(feed).Count==0);
        feed.Command("read");
        poll(new[]{mine("1","on my way","ago:0")});
        var line=shown(feed).Single();
        Check(line.text=="on my way"&&line.slack==60&&Math.Abs(line.at-t)<60000&&feed.Count==1&&feed.Unread==0&&feed.NewAlerts("messenger").Length==0);
        // The label ages and gets coarser. It is still one message.
        foreach(string age in new[]{"ago:60","ago:120"})poll(new[]{mine("1","on my way",age)});
        var old=mine("1","on my way","ago:3600");old.resolution=3600;poll(new[]{old});
        Check(shown(feed).Single().id==line.id&&shown(feed).Single().at==line.at);
        poll(new[]{mine("1","two minutes","ago:0")});
        Check(words(feed)=="on my way|two minutes");
        feed=new SocialNotifications(file);
        Check(words(feed)=="on my way|two minutes"&&feed.Count==1);
        var bytes=File.ReadAllBytes(new NotificationHistory(file).FileFor("messenger"));
        Check(!Encoding.UTF8.GetString(bytes).Contains("on my way")&&!json.Serialize(feed.Diagnostics()).Contains("on my way"));
        // A reply sent from Hub has its own line. Its echo in the list is not a second message.
        feed=new SocialNotifications(file);changes=new InboxChanges();
        poll(new[]{mine("1","two minutes","ago:60")});
        var chat=((List<SocialItem>)typeof(SocialNotifications).GetField("rows",System.Reflection.BindingFlags.Instance|
            System.Reflection.BindingFlags.NonPublic).GetValue(feed)).Single();
        chat.trail=new List<HistoryLine>{new HistoryLine{id="hub",text="see you",at=t,mine=true,delivery="submitted"}};
        poll(new[]{mine("1","see you","ago:0")});
        Check(words(feed)=="on my way|two minutes"&&chat.exchanges.Count==1);
        chat.trail[0].delivery="unsent";
        Check(words(feed)=="on my way|two minutes|see you");
        chat.trail=null;
        // Cleaning up, or switching the source off, takes the owner's side along.
        int rev=(int)json.Deserialize<Dictionary<string,object>>(json.Serialize(feed.Packet(false)))["revision"];
        Check(feed.Clean("read","messenger",rev)=="ok"&&feed.Count==0);
        var emptied=new NotificationHistory(file);emptied.Load("messenger",new List<SocialItem>(),new HashSet<string>());
        Check(!emptied.Error&&emptied.SentCount("messenger")==0);

        // Instagram: individual messages with exact times replace what the list showed roughly.
        string viewer="1234567",account=NotificationHistory.InstagramAccount(viewer),ig=Path.Combine(folder,"ig");
        feed=new SocialNotifications(ig);changes=new InboxChanges();
        var push=SocialNotifications.Item("instagram",700,DateTimeOffset.UtcNow.AddMinutes(-10),new[]{"Instagram","question"});
        push.igRoute=true;push.igRecipient=account;push.threadKey=NotificationHistory.Key(new InboxRow{id="/direct/t/998877"});
        var first=new SocialNotifications.Snapshot();first.items.Add(push);feed.Apply(first);feed.Command("read");
        Func<string,InstagramEdge[],InboxPage> direct=(text,own)=>{
            var r=new InboxRow{title="Personal",id="/direct/t/776655",alt="/direct/t/998877",preview="你："+text,sent=text,timestamp="ago:60",resolution=60};
            var page=new InboxPage{ViewerKey=account,state="ready",rows=new List<InboxRow>{r}};
            Check(feed.InstagramQuery(page,viewer,t)!=null);
            if(own!=null){
                SocialNotifications.BindInstagram(page,json.Serialize(new[]{new InstagramDelivery{key="998877",fbid="776655",at=own[0].at,
                    entries=new List<InstagramEdge>(),sent=own.ToList()}}));
                Check(page.rows[0].IgDelivery!=null);
            }
            return page;
        };
        Action<string,InstagramEdge[]> see=(text,own)=>{for(int i=0;i<2;i++)feed.Accept("instagram",direct(text,own),changes,pop=>Check(!pop));};
        see("ok",null);
        Check(shown(feed).Single().slack==60);
        var edges=new[]{new InstagramEdge{uid="mine-3",at=t-50000,text="ok"},new InstagramEdge{uid="mine-2",at=t-52000,text="ok"},
            new InstagramEdge{uid="mine-1",at=t-300000,text="long\nanswer"},new InstagramEdge{uid="mine-0",at=t-86400001,text="expired"}};
        see("ok",edges);see("ok",edges);
        Check(words(feed)=="long\nanswer|ok|ok"&&shown(feed).All(x=>x.slack==0)&&shown(feed)[2].at==t-50000);
        Check(!json.Serialize(feed.Packet(false)).Contains("mine-")&&feed.Count==1&&feed.Unread==0);
        edges[0].text="ok!";see("ok!",edges);
        Check(words(feed)=="long\nanswer|ok|ok!"&&words(new SocialNotifications(ig))==words(feed));
        // Somebody else signed in to the hidden page.
        var other=direct("not yours",null);other.ViewerKey=NotificationHistory.InstagramAccount("7654321");
        for(int i=0;i<3;i++)feed.Accept("instagram",other,changes,pop=>Check(!pop));
        Check(!words(feed).Contains("not yours"));

        // LINE: a received batch brings the other half of its page. After a reply, one quiet look does.
        string root=Path.Combine(folder,"line");
        feed=new SocialNotifications(root);changes=new InboxChanges();
        var list=new InboxPage{state="ready",rows=new List<InboxRow>()};
        var messages=new List<RelayTime.Message>();
        const string reference="12345678901234567890";
        int finds=0,reads=0,alerts=0;
        LineTiming.Fetch fixture=(q,id)=>{
            if(id==null)finds++;else reads++;
            return System.Threading.Tasks.Task.FromResult(RelayTime.Parse(q,id,id==null?
                json.Serialize(new{status="OK",candidates=new[]{new{name="Alice",match="exact",@ref=reference}}}):
                json.Serialize(new{Status="OK",Name="Alice",Ref=id,Examined=messages.Count,Rows=messages})));
        };
        Action<string> sample=label=>{
            var r=LineInbox.Parse(label);r.LineToken="test-token";list.rows=new List<InboxRow>{r};
            for(int i=0;i<3;i++)feed.Accept("line",list,changes,pop=>{if(pop)alerts++;});
        };
        Action<long> step=later=>{feed.lineSync.fetch=fixture;for(int i=0;i<3;i++)feed.SyncLine(list,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+later);};
        sample("Alice, hi, 今天");
        t=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        messages.Add(new RelayTime.Message{At=t-3*86400000L,Who="me",Text="long ago"});
        messages.Add(new RelayTime.Message{At=t-60000,Who="me",Text="are you there"});
        messages.Add(new RelayTime.Message{At=t,Who="other",Text="yes"});
        sample("Alice, 1, yes, 今天");step(0);
        Check(alerts==1&&reads==1&&feed.Unread==1&&words(feed)=="are you there");
        Check(feed.Command("read"));
        messages.Add(new RelayTime.Message{At=t+500,Who="me",Text="same"});
        messages.Add(new RelayTime.Message{At=t+500,Who="me",Text="same"});
        messages.Add(new RelayTime.Message{At=t+900,Who="me",Text="on my way"});
        sample("Alice, on my way, 今天");
        Check(Notices(feed).Single().lineCaption!=null&&!Notices(feed).Single().lineCaption.mine);
        step(0);
        Check(reads==2&&words(feed)=="are you there|same|same|on my way"&&Notices(feed).Single().lineCaption.mine);
        Check(feed.Count==1&&feed.Unread==0&&alerts==1);
        step(0);step(200000);sample("Alice, on my way, 今天");step(400000);
        Check(reads==2&&words(feed)=="are you there|same|same|on my way");
        feed=new SocialNotifications(root);changes=new InboxChanges();sample("Alice, on my way, 今天");step(0);
        Check(reads==2&&Notices(feed).Single().lineCaption.mine&&words(feed)=="are you there|same|same|on my way");
        // A sticker has no text to match. A received message confirmed earlier still proves the chat.
        messages.Add(new RelayTime.Message{At=t+950,Who="me",Text="before the sticker"});
        sample("Alice, 貼圖, 今天");
        step(0);step(1000);step(200000);
        Check(reads==3&&words(feed).EndsWith("|before the sticker")&&!Notices(feed).Single().lineCaption.mine);
        // A page without either is not this chat. Ask twice, spaced out, then leave it.
        var chatPage=messages.ToList();messages.Clear();
        messages.Add(new RelayTime.Message{At=t+1000,Who="me",Text="to another Alice"});
        sample("Alice, 照片, 今天");
        step(400000);step(401000);Check(reads==4);
        step(500000);step(600000);step(700000);Check(reads==5&&finds==5&&!words(feed).Contains("another"));
        messages.Clear();messages.AddRange(chatPage);
        // Paused sync asks nothing.
        sample("Alice, later, 今天");Check(feed.Command("line-sync-pause"));step(900000);Check(finds==5);
        Check(feed.Command("toggle:line")&&!File.Exists(Path.Combine(root,"previews-line.bin")));
        // A page that does not hold the message the list shows belongs to somebody else.
        var query=new LineTiming.Query{own=true,thread="fixture",preview="on my way",low=t,high=t+59999};
        Check(LineSync.Confirm(query,messages.ToArray()).sent.Length==6);
        query.preview="other chat";Check(LineSync.Confirm(query,messages.ToArray()).state=="no-match");
        query.preview="on my way";query.low=t+60000;query.high=t+120000;Check(LineSync.Confirm(query,messages.ToArray()).state=="no-match");
        messages.Reverse();Check(LineSync.Confirm(query,messages.ToArray()).state=="identity");

        // Bounded, and a damaged line never costs the received messages.
        var store=new NotificationHistory(Path.Combine(folder,"bounds"));
        var kept=new List<SocialItem>{new SocialItem{key="threads-1-1",source="threads",title="A",preview="x",threadKey="a",at=t,sourceAt=t}};
        store.Load("threads",new List<SocialItem>(),new HashSet<string>());
        for(int i=0;i<NotificationHistory.SentPerChat+50;i++)
            Check(store.KeepSent("threads","a",new SentLine{id="n"+i,text="m"+i,at=t+i}));
        Check(store.KeepSent("threads","gone",new SentLine{id="g",text="no chat",at=t})&&!store.KeepSent("threads","a",new SentLine{id="",text="x",at=t}));
        store.Sent("threads","a").Add(new SentLine{id="bad",text="",at=t+999});
        store.Save("threads",kept,new HashSet<string>());
        var back=new NotificationHistory(Path.Combine(folder,"bounds"));var loaded=new List<SocialItem>();
        back.Load("threads",loaded,new HashSet<string>());
        Check(!back.Error&&loaded.Count==1&&back.SentCount("threads")==NotificationHistory.SentPerChat-1&&back.Sent("threads","gone").Count==0);
        Check(back.Sent("threads","a").Max(x=>x.at)==t+NotificationHistory.SentPerChat+49);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS the owner's own messages accompany saved chats, once each, silent, encrypted, bounded, and leave with them");
    }
    static void CheckPausedChat(string folder){
        SocialSignIn.CheckLetGo();
        Check(Indicators.Tip(3,"ready",null)=="NovaHub · 3 則未讀與待處理");
        Check(Indicators.Tip(3,"ready","Instagram").Contains("Instagram 已暫停同步")&&Indicators.Tip(123456,"ready","Messenger").Length<=63);
        var feed=new SocialNotifications(folder);
        var alerts=new List<bool>();
        string me=NotificationHistory.Viewer("messenger","12345678");
        Func<string,bool> state=s=>new JavaScriptSerializer().Serialize(feed.Packet(false)).Contains("\"messenger\":\""+s+"\"");
        using(var sources=new InboxSources(feed,p=>alerts.Add(p))){
            Check(Twice(sources,alerts,"messenger",()=>List(me,Unread("1","before")))==0);
            sources.Hold("messenger",true,true);Check(state("review"));
            sources.Pause("messenger",true);Check(state("paused"));
            Check(new JavaScriptSerializer().Serialize(feed.SyncPulse()).Contains("\"interruptions\":0"));
            sources.Pause("messenger",false);Check(state("review"));
            sources.seen["messenger"].lastPoll-=900000;
            sources.Hold("messenger",false,true);
            sources.Pause("messenger",true);Check(!state("paused"));
            Check(Twice(sources,alerts,"messenger",()=>List(me,Unread("1","meanwhile",2)))==1);
            // The sign-in window may have changed the account.
            sources.Hold("messenger",true);Check(state("signingIn"));sources.Hold("messenger",false);
            Check(Twice(sources,alerts,"messenger",()=>List(me,Unread("1","after sign-in",3)))==0);
        }
        Directory.Delete(folder,true);
        Console.WriteLine("PASS a chat left out of sight closes or shows as paused, and what came in meanwhile alerts");
    }
    static void CheckSettledSend(string folder){
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        string me=NotificationHistory.Viewer("messenger","12345678");
        Action poll=()=>feed.Accept("messenger",List(me,Unread("123456789","hello")),changes,p=>{});
        poll();poll();
        var item=Notices(feed).Single();
        Check(feed.Reply(DraftCommand("save",item,0,"draft"),true).result=="ok");
        var session=feed.Reply(DraftCommand("review",item,1,"draft"),true).session;
        int told=0;
        string slot=null;
        session.settled=()=>{told++;var now=Notices(feed).Single();slot=now.replySlot;Check(!now.hasReply&&!now.sendHeld);};
        int flushed=NotificationHistory.Flushed;
        Check(!session.unsettled()&&session.apply("begin",null));
        // The record that prevents a second send is on the disk before Send is pressed. Nothing else waits for it.
        Check(NotificationHistory.Flushed==flushed+2&&session.unsettled()&&told==0);
        Check(session.apply("submitted",null)&&told==0);
        Check(session.apply("read",new List<HistoryLine>{new HistoryLine{id="message-1"}}));
        Check(told==1&&slot!=null&&slot!=item.replySlot&&!session.unsettled()&&NotificationHistory.Flushed==flushed+2);
        // The same when the confirmation comes from a history import.
        item=Notices(feed).Single();
        Check(feed.Reply(DraftCommand("save",item,2,"again"),true).result=="ok");
        session=feed.Reply(DraftCommand("review",item,3,"again"),true).session;
        session.settled=()=>told++;
        Check(session.apply("begin",null)&&session.apply("submitted",null)&&session.apply("observed",new List<HistoryLine>{new HistoryLine{id="message-2"}}));
        Check(told==1&&session.unsettled());
        Check(session.apply("history",new List<HistoryLine>{new HistoryLine{id="message-2",mine=true,text="again",at=Millis(),delivery="accepted"}}));
        Check(told==2&&!session.unsettled()&&Notices(feed).Single().replySlot!=item.replySlot);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS a settled send reports its new draft slot, and the do-not-resend record is flushed first");
    }
    static void CheckLowerCount(string folder){
        var feed=new SocialNotifications(folder);
        var changes=new InboxChanges();
        int alerts=0;
        Func<string,int> sample=label=>{
            int before=alerts;
            for(int i=0;i<2;i++)feed.Accept("line",List(null,LineInbox.Parse(label)),changes,p=>{if(p)alerts++;});
            return alerts-before;
        };
        Check(sample("Alice, 1, one, 今天")==0&&sample("Alice, 5, five, 今天")==1);
        // The five were read on the phone, then two more arrived before the next look.
        Check(sample("Alice, 2, new words, 今天")==1&&Notices(feed).Any(i=>i.preview=="new words"&&i.unread));
        // Only part was read: the same last message with a smaller badge.
        Check(sample("Alice, 1, new words, 今天")==0&&feed.Count==3);
        Check(sample("Alice, 4, four, 今天")==1&&feed.Count==4);
        // The last message was taken back and an earlier one shows again.
        Check(sample("Alice, 3, new words, 今天")==0&&sample("Alice, 2, Alice已收回訊息, 今天")==0&&feed.Count==4);
        Check(sample("Alice, 1, brand new, 今天")==1&&feed.Count==5);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS LINE messages behind a smaller badge arrive once, partial reads and taken-back messages do not");
    }
    static void CheckClockBack(string folder){
        // Every wait was set an hour ago by a clock that ran an hour ahead.
        long now=Millis();
        const long hour=3600000;
        var feed=new SocialNotifications(folder);
        feed.lastVersion=7;
        feed.refresh=now+30000;Check(feed.ScanFrom(now)==7&&feed.ScanFrom(now+30000)==-1);
        feed.refresh=now+hour;Check(feed.ScanFrom(now)==-1);
        // A Windows notification that comes after the change is news, although this run began "later".
        var other=new SocialNotifications(Path.Combine(folder,"baseline"));
        other.baseline=DateTimeOffset.UtcNow.AddHours(1).ToFileTime();
        long before=other.baseline;
        other.ClockBack(now+2*hour);Check(other.baseline==before);
        other.ClockBack(now);
        var fresh=new SocialNotifications.Snapshot();
        fresh.items.Add(SocialNotifications.Item("messenger",51,DateTimeOffset.UtcNow,new[]{"Friend","after the change"}));
        Check(other.Apply(fresh)&&Notices(other).Single().unread);
        before=other.baseline;other.ClockBack(Millis());Check(other.baseline==before);
        var plan=new LineRefreshPlan(folder);
        var time=DateTime.UtcNow;
        bool full;
        plan.Finish(new LineAvatarSweep.Result{status="partial"},0,time.AddHours(1));
        for(int i=0;i<20;i++)Check(!plan.Due("a",time.AddSeconds(3*i),out full));
        Check(plan.Due("a",time.AddSeconds(60),out full));
        var changes=new InboxChanges();
        InboxPage page=null;
        Action<string> sample=label=>{
            var r=LineInbox.Parse(label);r.LineToken="test-token";page=List(null,r);
            for(int i=0;i<2;i++)feed.Accept("line",page,changes,p=>{});
        };
        sample("Alice, 1, old, 今天");sample("Alice, 2, fresh, 今天");
        int finds=0;
        feed.lineSync.fetch=(q,id)=>{finds++;return Task.FromResult(new LineTiming.Result("unavailable"));};
        now=Millis();
        feed.SyncLine(page,now+hour);feed.SyncLine(page,now+hour);
        Check(finds==1&&feed.lineSync.cooldown>now+hour);
        feed.SyncLine(page,now+hour+3000);Check(finds==1);
        feed.SyncLine(page,now+3000);Check(finds==2);
        var row=new InboxRow{id="Lee",title="Lee",preview="outgoing",LineToken="current"};
        var item=new SocialItem{source="line",key="inbox-lee",title="Lee",preview="test text",direct=true,threadKey=NotificationHistory.Key(row),
            dayOnly=true,imported=true,sourceAt=new DateTimeOffset(DateTime.Today.AddDays(-1)).ToUnixTimeMilliseconds(),at=now,firstSeenAt=now};
        var list=new List<SocialItem>{item};
        var timing=new LineTiming();
        int lookups=0;
        timing.fetch=(q,id)=>{lookups++;return Task.FromResult(new LineTiming.Result("unavailable"));};
        page=List(null,row);
        for(int i=0;i<3;i++)timing.Step(page,list,now+hour+i*3000,1,()=>true);
        Check(lookups==1&&item.clockCheckAt>now);
        timing.Step(page,list,now+hour+100000,1,()=>true);Check(lookups==1);
        for(int i=0;i<2;i++)timing.Step(page,list,now+i*3000,1,()=>true);
        Check(lookups==2);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS notification scan, LINE sync, clock check and photo refresh go on after the clock is set back");
    }
    static void CheckSavedChats(string folder){
        var feed=new SocialNotifications(folder);
        var batch=new SocialNotifications.Snapshot();
        for(uint n=1;n<=4;n++)batch.items.Add(SocialNotifications.Item("messenger",n,DateTimeOffset.UtcNow.AddSeconds(n),new[]{"Friend "+n,"Text "+n}));
        feed.Apply(batch);
        Check(feed.Command("read"));
        long at=Millis();
        batch.items[0].trail=new List<HistoryLine>{new HistoryLine{id="in",text="theirs",at=at},new HistoryLine{id="out",mine=true,text="mine",at=at}};
        batch.items[1].trail=new List<HistoryLine>{new HistoryLine{id="sent",mine=true,text="sent from Hub",at=at,delivery="read"}};
        batch.items[2].trail=new List<HistoryLine>();
        var json=new JavaScriptSerializer();
        int revision=(int)json.Deserialize<Dictionary<string,object>>(json.Serialize(feed.Packet(false)))["revision"];
        Check(json.Serialize(feed.StorageUsage()).Contains("\"removable\":2"));
        Check(feed.Clean("read","messenger",revision)=="ok"&&feed.Count==2);
        var rows=new List<SocialItem>();
        new NotificationHistory(folder).Load("messenger",rows,new HashSet<string>());
        Check(rows.Count==2&&rows.Sum(i=>i.trail.Count)==3);
        Directory.Delete(folder,true);
        Console.WriteLine("PASS clean-up keeps saved conversations and send records, and counts only what it removes");
    }
    static void CheckConsentFile(string folder){
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"settings.json");
        var stamp=DateTime.UtcNow.AddMinutes(-10);
        Action<string> write=text=>{File.WriteAllText(file,text);File.SetLastWriteTimeUtc(file,stamp=stamp.AddSeconds(5));};
        var consent=new Consent(file);
        const string yes="{\"agreed\":{\"social\":1767000000}}";
        Check(!consent.Social());
        write(yes);Check(consent.Social());
        foreach(var damaged in new[]{"{\"agreed\":{\"soc","","null","[]","{\"agreed\":3}"}){
            write(damaged);Check(consent.Social()&&consent.Social());
        }
        File.Delete(file);Check(consent.Social());
        write("{\"agreed\":{}}");
        using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None))Check(consent.Social());
        // Readable again, and it does say no.
        Check(!consent.Social());
        write(yes);Check(consent.Social());
        write("{\"name\":\"Sam\"}");Check(!consent.Social());
        Directory.Delete(folder,true);
        Console.WriteLine("PASS only a settings file that was read in full takes consent back");
    }
    static void CheckInstallResult(string folder){
        string app=Path.Combine(folder,"app"),backup=Path.Combine(folder,"previous");
        Action<string,string> write=(path,text)=>{
            path=Path.Combine(app,path);Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text);
        };
        Func<string,string> read=path=>File.Exists(Path.Combine(app,path))?File.ReadAllText(Path.Combine(app,path)):null;
        foreach(bool samples in new[]{true,false}){
            if(Directory.Exists(folder))Directory.Delete(folder,true);
            foreach(var area in InstallUpdate.Areas)write(area+"\\file.txt","old");
            write("HubDesktop\\AgentHub.exe","old");write("server.py","old");write("user.db","theirs");
            string linked=Path.Combine(app,"extensions","linked"),elsewhere=Path.Combine(folder,"elsewhere");
            if(samples){
                write("extensions\\lagoon\\main.py","old");write("extensions\\mine\\main.py","owner");
                Directory.CreateDirectory(elsewhere);File.WriteAllText(Path.Combine(elsewhere,"own.py"),"owner");
                using(var link=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe","/c mklink /J \""+linked+"\" \""+elsewhere+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true}))link.WaitForExit();
                Check(File.Exists(Path.Combine(linked,"own.py")));
            }
            InstallUpdate.SaveFiles(app,backup);
            write("extensions\\lagoon\\main.py","new");write("extensions\\lagoon\\added.py","new");write("extensions\\fresh\\deep\\main.py","new");
            write("server.py","new");write("user.db","theirs, later");
            InstallUpdate.RestoreFiles(app,backup);
            Check(read("server.py")=="old"&&read("user.db")=="theirs, later");
            Check(read("extensions\\lagoon\\main.py")==(samples?"old":null)&&read("extensions\\mine\\main.py")==(samples?"owner":null));
            Check(read("extensions\\lagoon\\added.py")==null&&!Directory.Exists(Path.Combine(app,"extensions","fresh")));
            Check(Directory.Exists(Path.Combine(app,"extensions"))==samples);
            if(samples){ // a linked folder is left as it is, and not copied
                Check(!Directory.Exists(Path.Combine(backup,"extensions","linked"))&&File.ReadAllText(Path.Combine(linked,"own.py"))=="owner");
                Directory.Delete(linked);Check(File.Exists(Path.Combine(elsewhere,"own.py")));
            }
        }
        int tries=0,starts=0;
        InstallUpdate.Persist(()=>{if(++tries<3)throw new IOException("in use");},5,1);
        Check(tries==3);
        bool gaveUp=false;
        try{InstallUpdate.Persist(()=>{tries++;throw new UnauthorizedAccessException();},4,1);}catch(UnauthorizedAccessException){gaveUp=true;}
        Check(gaveUp&&tries==7);
        Check(!InstallUpdate.ComeBack(()=>false,()=>false,()=>starts++)&&!InstallUpdate.ComeBack(()=>true,()=>true,()=>starts++)&&starts==0);
        Check(InstallUpdate.ComeBack(()=>true,()=>false,()=>starts++)&&starts==1);
        string updates=Path.Combine(folder,"updates"),last=Path.Combine(updates,"last-install.json");
        Directory.CreateDirectory(updates);
        Check(InstallResult.Unseen(updates)==null);
        int at=0;
        Action<string> report=state=>File.WriteAllText(last,new JavaScriptSerializer().Serialize(new{from="0.2.0",to="0.3.0",state,at="t"+(++at)}));
        foreach(var state in new[]{"installed","restored","shutdown-unconfirmed","startup-unconfirmed","failed","recovery-needed"}){
            report(state);
            string text=InstallResult.Unseen(updates);
            Check(text!=null&&text.Contains("0.3.0")&&!text.Contains(state)&&text.StartsWith(state=="installed"?"已從":state=="startup-unconfirmed"?"已安裝":"上次"));
            Check(InstallResult.Unseen(updates)==null);
        }
        File.WriteAllText(last,"{");Check(InstallResult.Unseen(updates)==null);
        // Only an update the owner asked for gets a tip, only right after it, and the menu still shows it once.
        var now=DateTime.UtcNow;
        Action<bool,DateTime> result=(asked,time)=>File.WriteAllText(last,new JavaScriptSerializer().Serialize(new{from="0.2.0",to="0.3.0",state="installed",asked,at=time.ToString("o")}));
        result(false,now);Check(InstallResult.Requested(updates,now)==null);
        result(true,now.AddMinutes(-20));Check(InstallResult.Requested(updates,now)==null);
        result(true,now.AddSeconds(-20));Check(InstallResult.Requested(updates,now)=="已從 0.2.0 更新到 0.3.0");
        Check(InstallResult.Requested(updates,now)==null&&InstallResult.Unseen(updates)!=null);
        result(true,now.AddSeconds(-10));Check(InstallResult.Unseen(updates)!=null&&InstallResult.Requested(updates,now)==null);
        var nothing=new System.Collections.Generic.List<string>();
        var site=new System.Collections.Generic.List<string>{"側欄還開著網站"};
        Check(DesktopUpdates.Question("0.9.0",true,nothing).StartsWith("有新版 0.9.0，要立即更新嗎？")&&!DesktopUpdates.Question("0.9.0",true,nothing).Contains("中斷"));
        Check(DesktopUpdates.Question("0.9.0",true,site).Contains("・側欄還開著網站")&&DesktopUpdates.Question("0.9.0",false,site).EndsWith("仍要更新到 0.9.0 並重新開啟嗎？"));
        Directory.Delete(folder,true);
        Console.WriteLine("PASS rollback covers bundled extensions and no other files, waits out a locked file, never starts two Hubs, and reports once, with a tip only when asked");
    }
    [STAThread]
    public static void Main(string[] args){
        if(args.Length==1&&args[0]=="--personal-catalog"){
            var sites=PersonalWeb.CatalogFor("http://127.0.0.1:48766/").GetAwaiter().GetResult();
            Check(sites.SequenceEqual(PersonalWeb.Sites));
            Console.WriteLine("PASS native catalog and owner service agree on both installed sites");
            return;
        }
        if(args.Length==1&&(args[0]=="--personal-fixture"||args[0]=="--personal-login")){
            Environment.ExitCode=PersonalWeb.TestPanels(args[0]=="--personal-login");
            return;
        }
        if(args.Length==1&&args[0]=="--offline-panel"){
            Environment.ExitCode=SocialSignIn.TestOfflinePanel();
            return;
        }
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"HubSocial-"+Guid.NewGuid().ToString("N")));
        try{
            CheckUpdateFeed();
            CheckRecovery();
            CheckConsentFile(Path.Combine(temp.FullName,"consent"));
            CheckInstallResult(Path.Combine(temp.FullName,"install"));
            CheckGaps(Path.Combine(temp.FullName,"gaps"));
            CheckUnknownViewer(Path.Combine(temp.FullName,"viewer"));
            CheckPausedChat(Path.Combine(temp.FullName,"paused"));
            CheckTips(Path.Combine(temp.FullName,"tips"));
            CheckReadOnPlatform(Path.Combine(temp.FullName,"read-there"));
            CheckSentMessages(Path.Combine(temp.FullName,"sent"));
            CheckSettledSend(Path.Combine(temp.FullName,"settled"));
            CheckLowerCount(Path.Combine(temp.FullName,"lower"));
            CheckClockBack(Path.Combine(temp.FullName,"back"));
            CheckSavedChats(Path.Combine(temp.FullName,"chats"));
            CheckHistoryBounds(Path.Combine(temp.FullName,"bounds"));
            CheckConnectionLog(Path.Combine(temp.FullName,"checks"));
            CheckListChecks(Path.Combine(temp.FullName,"list-checks"));
            CheckDirectReview(Path.Combine(temp.FullName,"direct"));
            CheckSnapshotLock(temp.FullName);
            CheckReplies(Path.Combine(temp.FullName,"replies"));
            CheckInboxChoices(Path.Combine(temp.FullName,"inbox-choices"));
            CheckSocialDisplay(Path.Combine(temp.FullName,"timeline"));
            CheckAlreadyRead(Path.Combine(temp.FullName,"alreadyread"));
            CheckLineCaption(Path.Combine(temp.FullName,"line-caption"));
            CheckClocks(Path.Combine(temp.FullName,"clocks"));
            CheckTiming(Path.Combine(temp.FullName,"timing"));
            CheckLineSync(Path.Combine(temp.FullName,"sync"));
            CheckMessengerStream(Path.Combine(temp.FullName,"stream"));
            CheckMessengerTiming(Path.Combine(temp.FullName,"messengerTiming"));
            CheckScreenTimes(Path.Combine(temp.FullName,"screenTimes"));
            CheckInstagramTargets(Path.Combine(temp.FullName,"igtest"));
            CheckInstagramSync(Path.Combine(temp.FullName,"ig-sync"));
            string icon=Path.Combine(temp.FullName,"avatar123.tmp");
            string xml="<toast><visual><binding><image placement='appLogoOverride' src='"+
                System.Security.SecurityElement.Escape(icon)+"'/></binding></visual></toast>";
            using(var bitmap=new Bitmap(96,96)){
                using(var graphics=Graphics.FromImage(bitmap))graphics.Clear(Color.Teal);
                bitmap.Save(icon,ImageFormat.Png);
            }
            string photo=ToastImage.ReadFrom(temp.FullName,xml);
            Check(photo!=null&&photo.StartsWith("data:image/jpeg;base64,"));
            CheckStorage(Path.Combine(temp.FullName,"storage"),photo);
            Check(ToastImage.ReadFrom(temp.FullName,xml.Replace("appLogoOverride","hero"))==null);
            Check(ToastImage.ReadFrom(temp.FullName,xml.Replace("avatar123",@".\avatar123"))==null);
            Check(ToastImage.ReadFrom(temp.FullName,xml.Replace(icon,"https://example.org/avatar.tmp"))==null);
            Check(ToastImage.ReadFrom(temp.FullName,"<!DOCTYPE toast>"+xml)==null);
            File.WriteAllText(icon,"not a PNG");
            Check(ToastImage.ReadFrom(temp.FullName,xml)==null);
            File.Delete(icon);
            Check(ToastImage.ReadFrom(temp.FullName,xml)==null);
            var feed=new SocialNotifications(temp.FullName);
            var group=new SocialNotifications.Snapshot();
            var ig=SocialNotifications.Item("instagram",3,DateTimeOffset.UtcNow,new[]{"Instagram","test"});
            group.items.Add(ig);
            feed.Apply(group);
            var later=SocialNotifications.Item("instagram",3,DateTimeOffset.UtcNow,new[]{"Instagram","test"});
            later.key=ig.key;
            later.avatar=photo;
            group.items[0]=later;
            Check(!feed.Apply(group)&&feed.Count==1&&ig.avatar==photo);
            var sent=new JavaScriptSerializer().Serialize(feed.Packet(false));
            Check(sent.Contains(photo)&&!sent.Contains(icon));
            Check(feed.Receipt("social:images:1:1:1:1:1:0"));
            Check(!feed.Receipt("social:images:0:1:1:1:1:0"));
            Check(!feed.Receipt("social:images:1:1:2:1:1:0"));
            Check(!new JavaScriptSerializer().Serialize(feed.Diagnostics()).Contains(photo));
            var cache=new ToastPhotos(temp.FullName);
            var cacheFile=Path.Combine(temp.FullName,"toast-instagram.bin");
            var stored=SocialNotifications.Item("instagram",11,DateTimeOffset.UtcNow,new[]{"SensitiveTitle","SensitiveBody"});
            stored.avatar=photo;
            cache.Sync("instagram",new[]{stored});
            var encrypted=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(cacheFile));
            Check(!encrypted.Contains("Sensitive")&&!encrypted.Contains(stored.key)&&!encrypted.Contains("base64"));
            stored.avatar=null;
            var second=new ToastPhotos(temp.FullName);
            var wrong=SocialNotifications.Item("instagram",11,DateTimeOffset.UtcNow.AddDays(1),new[]{"X"});
            second.Sync("instagram",new[]{wrong,stored});
            Check(wrong.avatar==null&&stored.avatar==photo);
            second.Sync("instagram",new[]{wrong});
            Check(!File.Exists(cacheFile));
            second.Sync("instagram",new[]{stored});
            Check(feed.Command("toggle:instagram")&&!File.Exists(cacheFile));
            Check(feed.Command("toggle:instagram"));
            Console.WriteLine("PASS encrypted cache, exact arrival time, independent restore, removal and disable");
            Console.WriteLine("PASS scoped toast PNG, crop guard, expired file, late icon merge, display counts");
            var hub=new SocialNotifications(temp.FullName);
            var now=DateTimeOffset.UtcNow;
            var past=SocialNotifications.Item("line",1,now.AddDays(-1),new[]{"群組","舊通知"});
            var recent=SocialNotifications.Item("instagram",2,now.AddSeconds(1),new[]{"小明","新通知\r\n第二行"});
            Check(recent.preview=="新通知 第二行");
            Check(SocialNotifications.Item("other",2,now,new[]{"Instagram"})==null);
            Check(SocialNotifications.Native("FACEBOOK.317180B0BB486_8xx8rvfyw5nnt!App")=="messenger");
            Check(SocialNotifications.Native("Facebook.Muse_8xx8rvfyw5nnt!App")==null);
            Check(SocialNotifications.Native("FACEBOOK.FACEBOOK_8xx8rvfyw5nnt!App")==null);
            Check(SocialNotifications.Native("NAVER.WIN32_LINEwin8_8ptj331gd3tyt!LINE")=="line");
            Check(SocialNotifications.Native("Instagram.ThreadsanInstagramapp_j6x8nmkwhnr18!App")=="threads");
            Check(SocialNotifications.Native("Facebook.InstagramBeta_8xx8rvfyw5nnt!App")=="instagram");
            var batch=new SocialNotifications.Snapshot();
            batch.items.Add(past);
            Check(!hub.Apply(batch)&&hub.Count==1&&hub.Unread==0);
            Check(hub.WaitingLinePhotos()(new InboxRow{title=past.title,preview=past.preview}));
            Check(!hub.WaitingLinePhotos()(new InboxRow{title=past.title,preview="其他內容"}));
            batch.items.Add(recent);
            Check(hub.Apply(batch)&&hub.Count==2&&hub.Unread==1);
            Check(!hub.Apply(batch)&&hub.Unread==1);
            var packet=new JavaScriptSerializer().Serialize(hub.Packet(true));
            Check(packet.Contains("新通知 第二行")&&packet.Contains("hub-social-v1"));
            Check(hub.Command("read:"+recent.key)&&hub.Unread==0);
            Check(!hub.Command("reply:line")&&!hub.Command("toggle:other"));
            Check(hub.Command("toggle:instagram")&&hub.Count==1);
            var next=new SocialNotifications(temp.FullName);
            Check(!next.Apply(batch)&&next.Count==1);
            Check(!File.ReadAllText(Path.Combine(temp.FullName,"social-disabled.txt")).Contains("新通知"));
            Check(!next.Apply(new SocialNotifications.Snapshot{state="denied"})&&next.Count==0);
            var tracker=new InboxChanges();
            var old=LineInbox.Parse("友人, 2, 舊預覽, 2026年12月25日");
            var incoming=LineInbox.Parse("友人, 3, 這一則是, 新訊息, 2026年12月26日");
            Check(old.unread&&old.count==2&&incoming.preview=="這一則是, 新訊息");
            Check(LineInbox.Parse("群組, 5人, 只有預覽, 2026年12月26日").count==0);
            Check(LineInbox.Parse("沒有時間的列")==null);
            var page=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{old}};
            bool alert=false;
            next.Accept("line",page,tracker,pop=>alert=pop);
            next.Accept("line",page,tracker,pop=>alert=pop);
            Check(next.Count==1&&next.Unread==1&&!alert);
            Check(next.NewAlerts("line").Length==0);
            var replay=new SocialNotifications(temp.FullName);
            var restartTracker=new InboxChanges();
            replay.Accept("line",page,restartTracker,pop=>Check(!pop));
            replay.Accept("line",page,restartTracker,pop=>Check(!pop));
            Check(replay.Count==1&&replay.Unread==1);
            Check(replay.Command("read-source:line")&&!replay.Command("read-source:unknown"));
            var afterRead=new SocialNotifications(temp.FullName);
            restartTracker=new InboxChanges();
            afterRead.Accept("line",page,restartTracker,pop=>Check(!pop));
            afterRead.Accept("line",page,restartTracker,pop=>Check(!pop));
            Check(afterRead.Count==1&&afterRead.Unread==0&&old.unread);
            var storedText=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(temp.FullName,"previews-line.bin")));
            Check(!storedText.Contains(old.title)&&!storedText.Contains(old.preview)&&!storedText.Contains("nativeCount"));
            next=afterRead;
            page.rows[0]=incoming;
            next.Accept("line",page,tracker,pop=>alert=pop);
            Check(next.Count==1);
            next.Accept("line",page,tracker,pop=>alert=pop);
            Check(next.Unread==1&&alert);
            Check(next.NewAlerts("line").Select(k=>next.Note(k).name+next.Note(k).text).SequenceEqual(new[]{"友人"+incoming.preview}));
            var same=new SocialNotifications.Snapshot();
            same.items.Add(SocialNotifications.Item("line",9,DateTimeOffset.UtcNow,new[]{"友人",incoming.preview}));
            Check(!next.Apply(same)&&next.Count==2);
            Check(next.NewAlerts("line").Length==0);
            Console.WriteLine("PASS LINE inbox alert, no import or duplicate Windows notification alert");
            page.rows[0]=old;
            next.Accept("line",page,tracker,pop=>alert=pop);
            next.Accept("line",page,tracker,pop=>alert=pop);
            Check(next.Count==2);
            // The second real message with the same text must survive a matched pair.
            same.items.Add(SocialNotifications.Item("line",10,DateTimeOffset.UtcNow.AddSeconds(1),new[]{"友人",incoming.preview}));
            Check(next.Apply(same)&&next.Count==3);
            var pairedReplay=new SocialNotifications(temp.FullName);
            Check(!pairedReplay.Apply(same)&&pairedReplay.Count==3);
            Check(pairedReplay.Command("toggle:line")&&!File.Exists(Path.Combine(temp.FullName,"previews-line.bin")));
            Check(pairedReplay.Command("toggle:line"));
            Console.WriteLine("PASS stable unread import, encrypted restart, local read, disabled purge, OS + inbox replay");
            var unseen=new InboxChanges();
            unseen.Observe(page.rows);unseen.Observe(page.rows);
            page.rows[0]=incoming;
            Check(unseen.Observe(page.rows).Count==0);
            unseen.Observe(new System.Collections.Generic.List<InboxRow>());
            Check(unseen.Observe(page.rows).Count==0);
            Check(unseen.Observe(page.rows).Count==1);
            Check(unseen.Observe(page.rows).Count==0);
            Check(new MetaInbox("instagram").Allowed("https://www.instagram.com/direct/inbox/"));
            Check(LineInbox.Parse("討論, 5人, 3, 內容, 2026年12月26日").IsGroup&&!incoming.IsGroup);
            var lineTracker=new InboxChanges();
            page.rows[0]=old;
            lineTracker.Observe(page.rows);lineTracker.Observe(page.rows);
            Check(!lineTracker.PhotoCandidates()(old));
            page.rows[0]=incoming;
            lineTracker.Observe(page.rows);
            Check(lineTracker.PhotoCandidates()(incoming)&&!lineTracker.PhotoCandidates()(old));
            string face;
            using(var tile=new Bitmap(108,108)){
                using(var g=Graphics.FromImage(tile))g.Clear(Color.Black);
                Check(LinePhoto.Crop(tile)==null);
                using(var g=Graphics.FromImage(tile)){
                    g.Clear(Color.White);
                    g.FillEllipse(Brushes.DarkGreen,28,14,79,79);
                    g.FillEllipse(Brushes.Coral,45,22,42,44);
                }
                face=LinePhoto.Crop(tile);
                Check(face!=null);
                using(var g=Graphics.FromImage(tile))g.FillRectangle(Brushes.Blue,1,2,30,85);
                Check(LinePhoto.Crop(tile)==null);
            }
            CheckProfiles(Path.Combine(temp.FullName,"profile-check"));
            CheckInboxPhotos(Path.Combine(temp.FullName,"inbox-photos"),photo,face);
            CheckInstagramPhotos(Path.Combine(temp.FullName,"ig-photos"),photo,face);
            var checkedLine=new SocialNotifications(temp.FullName);
            incoming.Avatar=face;
            incoming.LineToken="synthetic-1/direct/person";
            checkedLine.Accept("line",page,lineTracker,p=>{});
            Check(checkedLine.Count==1&&new JavaScriptSerializer().Serialize(checkedLine.Packet(false)).Contains("lineContact"));
            string album=Path.Combine(temp.FullName,"line-preview-photos.bin");
            var ciphertext=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(album));
            Check(!ciphertext.Contains(incoming.LineToken)&&!ciphertext.Contains("data:image")&&!ciphertext.Contains(incoming.preview));
            var replayPhotos=new SocialNotifications(temp.FullName);
            var replayJSON=new JavaScriptSerializer().Serialize(replayPhotos.Packet(false));
            Check(replayPhotos.Count==1&&replayJSON.Contains(face)&&!replayJSON.Contains(incoming.LineToken));
            var archive=new LinePreviewPhotos(temp.FullName);
            var mismatch=new SocialItem{source="line",key="inbox-other",threadKey=NotificationHistory.Key(incoming)};
            archive.Restore(new[]{mismatch});
            Check(mismatch.avatar==null);
            var rowCheck=new InboxRow{LineToken="different"};
            archive.Reuse(rowCheck);Check(rowCheck.Avatar==null);
            rowCheck.LineToken=incoming.LineToken;rowCheck.IsGroup=true;
            archive.Reuse(rowCheck);Check(rowCheck.Avatar==null);
            rowCheck.IsGroup=false;
            archive.Reuse(rowCheck);Check(rowCheck.Avatar==face);
            archive.Sync(new SocialItem[0]);
            Check(!File.Exists(album));
            Console.WriteLine("PASS LINE encrypted notification pictures, exact restore, mismatch, group and eviction");
            var pictureCache=new LinePhotoMemory();
            Func<string,string,InboxRow> contact=(name,key)=>new InboxRow{title=name,id=name,LineToken=key,preview="preview"};
            var one=contact("A","1/1/direct/A");
            var two=contact("B","1/2/direct/B");
            one.Avatar=face;two.Avatar=photo;
            var visible=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{one,two}};
            pictureCache.Update(visible);
            Check(pictureCache.Count==2&&!pictureCache.Warmup()(one));
            var moved=contact("A","1/1/direct/A");
            moved.preview="new text";
            var minimized=new InboxPage{state="ready",rows=new System.Collections.Generic.List<InboxRow>{contact("B","1/2/direct/B"),moved}};
            pictureCache.Update(minimized);
            Check(moved.Avatar==face&&minimized.rows[0].Avatar==photo);
            minimized.rows[0]=contact("B","1/3/direct/B");
            minimized.rows[1]=contact("A","2/1/direct/A");
            pictureCache.Update(minimized);
            Check(pictureCache.Count==0&&minimized.rows.All(x=>x.Avatar==null));
            pictureCache.Update(visible);
            minimized.rows[0]=contact("A","1/1/direct/A");
            minimized.rows[1]=contact("A","1/5/group/A");
            pictureCache.Update(minimized);
            Check(pictureCache.Count==0&&minimized.rows.All(x=>x.Avatar==null));
            pictureCache.Update(visible);
            pictureCache.Update(InboxPage.Failed("closed"));
            Check(pictureCache.Count==0);
            Check(checkedLine.Command("toggle:line")&&checkedLine.Command("toggle:line"));
            var lateHub=new SocialNotifications(temp.FullName);
            var lateTracker=new InboxChanges();
            one.Avatar=null;
            lateHub.Accept("line",visible,lateTracker,p=>{});
            lateHub.Accept("line",visible,lateTracker,p=>{});
            one.unread=true;one.count=1;
            lateHub.Accept("line",visible,lateTracker,p=>{});
            lateHub.Accept("line",visible,lateTracker,p=>{});
            Check(lateHub.Count==1&&lateHub.WaitingLinePhotos()(moved));
            Check(!lateHub.WaitingLinePhotos()(contact("A","2/1/direct/A")));
            visible.rows[0]=moved;
            lateHub.Accept("line",visible,lateTracker,p=>{});
            var restored=new JavaScriptSerializer().Serialize(lateHub.Packet(false));
            Check(lateHub.Count==1&&restored.Contains(face)&&!restored.Contains("1/1/direct/A"));
            Check(lateHub.LinePhotos.Count>0);
            Check(new JavaScriptSerializer().Serialize(new SocialNotifications(temp.FullName).Packet(false)).Contains(face));
            lateHub.ResetSource("line");
            Check(lateHub.LinePhotos.Count==0);
            Check(lateHub.Command("toggle:line")&&!File.Exists(album));
            Console.WriteLine("PASS LINE in-memory warmup, reorder, duplicate, stale token, late delivery and clear");
            File.Delete(Path.Combine(temp.FullName,"social-disabled.txt"));
            foreach(var source in SocialNotifications.Sources)new NotificationHistory(temp.FullName).Clear(source);
            CheckAutomaticPictures(temp.FullName,photo,face);
            CheckPreviewRecovery(Path.Combine(temp.FullName,"recovery"),photo,face);
            CheckRules(temp.FullName);
            var igCheck=new InstagramPhotos();
            var person=new InboxRow{title="A",id="1",preview="hi",unread=true,Avatar=face};
            var list=new InboxPage{state="ready",SiteIcon=InstagramPhotos.Sample(photo),
                rows=new System.Collections.Generic.List<InboxRow>{person}};
            igCheck.Update(list);
            Func<string,string,string,SocialItem> sample=(name,body,pic)=>{
                var it=new SocialItem{key="instagram-test",source="instagram",title=name,preview=body,notificationPhoto=pic};
                igCheck.Resolve(it);return it;
            };
            Check(sample("A","hi",photo).avatar==null&&sample("A","hi",photo).avatarKind=="igLogo");
            Check(sample("Instagram","hi",face).avatarKind=="igMatched");
            Check(sample("Instagram","wrong",face).avatarKind=="igSimilar");
            person.unread=false;
            igCheck.Update(list);
            Check(sample("Instagram","hi",face).avatarKind!="igMatched");
            Check(sample("A","hi",face).avatarKind=="igMatched");
            list.rows.Add(new InboxRow{title="B",preview="hi",id="2",Avatar=face});
            igCheck.Update(list);
            Check(sample("A","hi",face).avatarKind!="igMatched");
            Console.WriteLine("PASS LINE crop bounds, candidate and group checks; IG logo, corroboration and ambiguity");
            CheckOwnerChoice(Path.Combine(temp.FullName,"choice"));
            CheckLinks(Path.Combine(temp.FullName,"links"));
            Check(!new MetaInbox("messenger").Allowed("https://www.facebook.com/messages/t/123/"));
            Check(!new MetaInbox("threads").Allowed("https://www.threads.com/messages/123/"));
            if(args.Length==1)using(var origin=new BrowserOrigin(args[0])){
                Check(origin.Ready&&origin.Version()>0);
                Check(origin.Match("Chrome",1,11)=="instagram");
                Check(origin.Match("Chrome",2,12)=="messenger");
                Check(origin.Match("MSEdge",3,13)=="threads");
                Check(origin.Match("Chrome",3,13)==null);
                Check(origin.Match("Chrome",1,12)==null);
                Check(origin.Match("Chrome",4,14)==null);
                Check(origin.Match("Chrome",5,15)==null);
                Check(origin.Match("Chrome",6,16)==null);
            }
            Console.WriteLine("PASS native IDs, origin checks, timestamp, dedup, read, privacy, source settings, revocation");
        }finally{
            foreach(string name in new[]{"direct","bounds","checks","storage","links","timeline","alreadyread","line-caption","list-checks","igtest","ig-sync","clocks","screenTimes","timing","messengerTiming","sync","stream"}){
                var timeline=Path.Combine(temp.FullName,name);
                if(Directory.Exists(timeline)){
                    foreach(var source in SocialNotifications.Sources)new NotificationHistory(timeline).Clear(source);
                    new LinePreviewPhotos(timeline).Clear();
                    if(name=="direct"||name=="sync"||name=="list-checks"||name=="checks")File.Delete(Path.Combine(timeline,"social-disabled.txt"));
                    Directory.Delete(timeline);
                }
            }
            File.Delete(Path.Combine(temp.FullName,"line-photo-refreshed"));
            new LinePreviewPhotos(temp.FullName).Clear();
            File.Delete(Path.Combine(temp.FullName,"social-disabled.txt"));
            foreach(var source in SocialNotifications.Sources)new NotificationHistory(temp.FullName).Clear(source);
            temp.Delete();
        }
    }
}

// Only compiled into the test executable. No existing profile is accepted.
sealed partial class PersonalWeb {
    sealed class TestForm : Form {
        protected override bool ShowWithoutActivation {get{return true;}}
    }
    bool fake;
    int requests;
    partial void SetTestSource(CoreWebView2Environment environment,CoreWebView2 view){
        if(!fake)return;
        view.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        view.WebResourceRequested+=(o,e)=>{
            requests++;
            byte[] html=Encoding.UTF8.GetBytes("<!doctype html><title>Offline</title><textarea id='note'></textarea>");
            e.Response=environment.CreateWebResourceResponse(new MemoryStream(html),200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
    }
    static void Verify(bool pass,string label){if(!pass)throw new Exception("Personal panel: "+label);}
    static async Task WaitFor(Func<bool> condition,int ms){
        var stop=DateTime.UtcNow.AddMilliseconds(ms);
        while(!condition()&&DateTime.UtcNow<stop)await Task.Delay(80);
        Verify(condition(),"timeout waiting for panel");
    }
    internal static int TestPanels(bool live){
        string home=Environment.GetEnvironmentVariable("AGENT_HUB_HOME");
        Verify(!String.IsNullOrEmpty(home)&&Path.GetFileName(home).StartsWith("PanelQA-")&&!Directory.Exists(home),"empty disposable profile");
        var parent=new TestForm{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-12000,-12000),ClientSize=new Size(1800,850)};
        int result=1;
        parent.Shown+=async delegate{
            try{
                foreach(var site in Sites){
                    Verify(Allowed(site,Address(site)),"official HTTPS");
                    foreach(string bad in new[]{"https://discord.com.bad.example/","http://discord.com/app","https://web.telegram.org:8443/","https://user@discord.com/app","file:///C:/fake","https://127.0.0.1:8780/",Address(site=="discord"?"telegram":"discord")})
                        Verify(!Allowed(site,bad),"wrong origin");
                }
                Verify(Folder("discord")!=Folder("telegram")&&!Folder("discord").Contains("Relay"),"isolated profiles");
                PersonalWeb dock=null;
                Rectangle area=Rectangle.Empty;
                bool active=true;
                Action layout=()=>area=dock.Arrange(active);
                dock=new PersonalWeb(parent,layout,site=>dock.SelectSite(site)){fake=!live,English=true};
                bool loginReady=true;
                dock.Configure(Sites);
                dock.SelectSite("other");
                Verify(!dock.Holding&&!Directory.Exists(home),"install does not connect");
                foreach(string site in Sites){
                    dock.SelectSite(site);
                    var p=dock.pages[site];
                    await WaitFor(()=>p.failed||!p.note.Visible,48000);
                    Verify(!p.failed&&p.controller!=null&&p.controller.IsVisible,"loaded "+site);
                    var view=p.controller.CoreWebView2;
                    Verify(!view.Settings.IsWebMessageEnabled&&!view.Settings.AreHostObjectsAllowed&&!view.Settings.IsPasswordAutosaveEnabled&&Allowed(site,view.Source),"isolated document");
                    Verify(p.surface.Top>=dock.bar.Height&&p.surface.Height>300&&area.Right==dock.Left,"viewport");
                    if(live){
                        // Boolean labels only. No screenshots, QR contents, input, messages or cookies.
                        bool login=false;
                        for(int n=0;n<60&&!login;n++){
                            await Task.Delay(500);
                            string probe=site=="discord"?
                              "!!(location.pathname.startsWith('/login') && document.querySelector('input[type=password]') && document.querySelectorAll('input:not([type=hidden])').length>=2 && /log in|登入|登錄|QR/i.test(document.body.innerText))":
                              "!!(document.querySelector('canvas, .qr-container, .auth-pages, input[type=tel], .input-field-phone') && /log in|sign in|phone number|QR code|登入|電話號碼|登錄/i.test(document.body.innerText))";
                            login=await view.ExecuteScriptAsync(probe)=="true";
                        }
                        Console.WriteLine(site+" fresh HTTPS page=true login controls="+login);
                        if(!login){
                            loginReady=false;
                            Console.WriteLine("Page flags: "+await view.ExecuteScriptAsync(
                              "({ready:document.readyState,vis:document.visibilityState,app:location.pathname==='/app',login:location.pathname.startsWith('/login'),inputs:document.querySelectorAll('input').length,password:!!document.querySelector('input[type=password]'),canvas:!!document.querySelector('canvas'),bodyLength:document.body.innerText.length,signIn:/log in|sign in|登入|登錄/i.test(document.body.innerText),qr:/QR/i.test(document.body.innerText),browser:/unsupported|not supported/i.test(document.body.innerText),blocked:/captcha|access denied|cloudflare/i.test(document.body.innerText)})"));
                        }
                    }else{
                        await view.ExecuteScriptAsync("document.querySelector('#note').value='"+site+" fictional';localStorage.setItem('sample','local')");
                        Verify(dock.requests>0,"network intercepted");
                    }
                    dock.fold.PerformClick();
                    Verify(dock.Collapsed&&!p.controller.IsVisible&&area.Top>0,"fold");
                    dock.fold.PerformClick();
                    Verify(!dock.Collapsed&&p.controller.IsVisible,"restore");
                    Console.WriteLine("PASS "+site+" page, origin, disabled bridge, fold and restore");
                }
                if(!live){
                    var first=dock.pages["discord"];
                    var second=dock.pages["telegram"];
                    Verify(!first.controller.IsVisible&&second.controller.IsVisible,"switch hides previous site");
                    await dock.Rest("telegram");
                    Verify(!second.controller.CoreWebView2.IsSuspended,"active page protected");
                    await dock.Rest("discord");
                    Verify(first.controller.CoreWebView2.IsSuspended&&dock.Usage().Length==2,"suspended hidden page");
                    dock.tabs["discord"].PerformClick();
                    Verify(!first.controller.CoreWebView2.IsSuspended,"resumed on select");
                    Console.WriteLine("PASS web memory and suspension, current stays active, select wakes");
                    Verify(first.controller.IsVisible&&!second.controller.IsVisible,"switch back");
                    Verify(Badge("(42) Inbox")=="42"&&Badge("[12+] Sample")=="12+"&&Badge("Chat (4)")==null&&Badge("Kai")==null,"title hints only");
                    await first.controller.CoreWebView2.ExecuteScriptAsync("document.title='(17) Test'");
                    await WaitFor(()=>dock.Unread.ContainsKey("discord"),2000);
                    Verify(dock.Unread["discord"]=="17","live tab hint");
                    dock.Cycle(1);Verify(dock.Current=="telegram","quick switch");
                    dock.Cycle(-1);Verify(dock.Current=="discord","reverse switch");
                    int priorWidth=area.Width;
                    dock.ratio=0.33;layout();Verify(area.Width!=priorWidth,"adjustable split");
                    string text=null,token=null;
                    dock.selected=(site,id,excerpt)=>{token=id;text=excerpt;};
                    dock.Offer(first,"fictional selection");
                    Verify(dock.Collapsed&&text=="fictional selection"&&token!=null,"single explicit excerpt");
                    Verify(!dock.BringDraft("telegram",token,"wrong tab")&&!dock.BringDraft("discord","stale","wrong id"),"wrong destination");
                    Verify(dock.BringDraft("discord",token,"draft only")&&dock.returnBox.Visible&&dock.returnDraft.Text=="draft only","return to isolated draft");
                    Verify(!dock.BringDraft("discord",token,"overwrite"),"one-use return");
                    dock.SelectSite("telegram");Verify(!dock.returnBox.Visible,"private tray hidden");
                    dock.SelectSite("discord");Verify(dock.returnDraft.Text=="draft only","bound review");
                    dock.Offer(first,"again");
                    await first.controller.CoreWebView2.ExecuteScriptAsync("location.hash='elsewhere'");
                    await WaitFor(()=>first.ticket==null,2000);
                    first.draft=null;
                    Verify(!dock.BringDraft("discord",token,"changed thread"),"navigation expires transfer");
                    dock.SelectSite("discord");
                    Console.WriteLine("PASS quick switch, split, title badge, selected excerpt, private review, stale navigation and no cross-tab draft");
                    Verify(await first.controller.CoreWebView2.ExecuteScriptAsync("document.querySelector('#note').value")=="\"discord fictional\"","draft retained");
                    Verify(await second.controller.CoreWebView2.ExecuteScriptAsync("document.querySelector('#note').value")=="\"telegram fictional\"","second draft retained");
                    dock.expand.PerformClick();Verify(area.Width==0,"full");
                    parent.ClientSize=new Size(480,600);layout();
                    Verify(area.Width==0&&dock.dismiss.Right<=dock.Width&&dock.tabs["telegram"].Right<=dock.retry.Left,"narrow");
                    active=false;layout();Verify(!first.controller.IsVisible&&!second.controller.IsVisible,"tray");
                    active=true;layout();dock.Configure(new[]{"telegram"});
                    Verify(first.controller==null&&dock.Current=="telegram"&&dock.Collapsed,"disable");
                    dock.SelectSite("discord");Verify(dock.pages.Count==1,"disabled blocked");
                    dock.Configure(Sites);
                    Verify(dock.tabs["discord"].Visible&&dock.Collapsed&&dock.pages.Count==1,"re-enable adds tab without navigation");
                    dock.dismiss.PerformClick();
                    Verify(!dock.Holding&&!dock.Visible&&second.controller==null,"close");
                    string key="site-0123456789abcdef";
                    var config=new Catalog{sites=new[]{"discord","telegram",key},custom=new[]{
                        new SiteInfo{site=key,home="https://chat.example.com/",name="Workspace",icon="W"}}};
                    dock.ApplyCatalog(config);dock.SelectSite(key);
                    var added=dock.pages[key];
                    await WaitFor(()=>added.failed||!added.note.Visible,6000);
                    Verify(!added.failed&&dock.switcher.Visible&&dock.PageAllowed(key,"https://chat.example.com/channel")&&
                        !dock.PageAllowed(key,"https://evil.example.com/")&&!dock.PageAllowed(key,"file:///fake"),"custom isolated web tab");
                    Verify(!added.controller.CoreWebView2.Settings.IsWebMessageEnabled&&Folder(key)!=Folder("telegram"),"custom bridge");
                    dock.ApplyCatalog(new Catalog{sites=Sites});
                    Verify(!dock.Holding&&!dock.tabs.ContainsKey(key),"remove custom without stale shortcut");
                    Console.WriteLine("PASS custom site, same origin gate, profile isolation, disabled page bridge and removal");
                    config.custom[0].accountFor="discord";config.custom[0].home=Address("discord");
                    dock.ApplyCatalog(config);
                    Verify(Folder(key)!=Folder("discord")&&dock.PageAllowed(key,Address("discord")),"account folder");
                    dock.ApplyCatalog(new Catalog{sites=Sites});
                    dock.Configure(Sites);dock.SelectSite("discord");dock.Configure(new string[0]);
                    await Task.Delay(700);
                    Verify(!dock.Holding&&!dock.Visible,"late browser creation cannot reopen");
                    Console.WriteLine("PASS switch, separate drafts, expand, narrow, tray, disable, close and late completion");
                }
                dock.Dispose();
                Verify(loginReady,"official login controls");
                result=0;
            }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);}
            finally{parent.Close();}
        };
        Application.Run(parent);
        return result;
    }
}
