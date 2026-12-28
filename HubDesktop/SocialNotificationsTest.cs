// Offline fixtures only. Never access the signed-in user's notification store.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Web.Script.Serialization;

static class SocialNotificationsTest {
    static void Check(bool pass,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){
        if(!pass){Console.Error.WriteLine("Failure at line "+line);throw new Exception("Social notification regression at "+line);}
    }
    static SocialItem[] Notices(SocialNotifications f){
        var j=new JavaScriptSerializer();
        var packet=j.Deserialize<System.Collections.Generic.Dictionary<string,object>>(j.Serialize(f.Packet(false)));
        return j.ConvertToType<SocialItem[]>(packet["items"]);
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
        Check(!live(second)&&feed.Unread==2&&feed.UnreadFor("messenger")==2&&feed.AudibleUnreadFor("messenger")==0);
        Check(feed.NewMessengerAlertCount()==0&&feed.NewestUnread("messenger")==null);
        var socialJson=new JavaScriptSerializer().Serialize(feed.Packet(true,true));
        Check(socialJson.Contains("\"arrival\":null")&&socialJson.Contains("\"pop\":false")&&!socialJson.Contains(id));
        Check(live(make("threads",3))&&!Notices(feed).Single(x=>x.source=="threads").muted);
        var other=make("messenger",4);other.threadKey=NotificationHistory.Key(new InboxRow{id="different"});
        other.key="inbox-"+Guid.NewGuid().ToString("N");
        var later=make("messenger",5);later.key="inbox-"+Guid.NewGuid().ToString("N");
        var mixed=new SocialNotifications.Snapshot();mixed.items.Add(later);mixed.items.Add(other);
        Check(feed.Apply(mixed)&&feed.NewMessengerAlertCount()==1&&feed.Unread==5&&feed.NewestUnread("messenger")==other.key);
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
        Check(feed.Destination("inbox-"+new string('0',32))==null&&feed.NewestUnread("messenger")==fb.key);
        // Neither the page packet nor the diagnostics may carry an id or an address.
        var j=new JavaScriptSerializer();
        string sent=j.Serialize(feed.Packet(false))+j.Serialize(feed.Diagnostics());
        Check(!sent.Contains("7890001")&&!sent.Contains("/t/")&&!sent.Contains("facebook.com"));
        feed.Opened(fb,"failed");Check(feed.UnreadFor("messenger")==1);
        feed.Opened(fb,"opened");Check(feed.UnreadFor("messenger")==0&&feed.NewestUnread("messenger")==null);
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
        var reconnect=new SocialNotifications(folder);
        Check(Notices(reconnect).Count(x=>x.igBody!=null)==2&&reconnect.Unread==0);
        messages[0].latest=false;
        messages.Insert(0,new InstagramEdge{uid="live-1",at=t+900,text="OK"});
        messages.Insert(0,new InstagramEdge{uid="live-2",at=t+1100,text="OK",latest=true});
        for(int i=0;i<3;i++){
            var page=prepare(true);page.rows[0].preview="2則新訊息";
            feed.Accept("instagram",page,changes,receive);
            if(i==0)Check(feed.NewInstagramAlertCount()==2);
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
        Check(feed.InstagramQuery(ambiguous,viewer,t)==null);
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
        Check(trips==1&&feed.NewInstagramAlertCount()==0&&feed.Unread==2&&Notices(feed).All(i=>i.muted));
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
        Check(feed.Unread==3&&feed.Count==3&&feed.NewMessengerAlertCount()==3&&feed.NewLineAlertCount()==0&&pops==1);
        var items=Notices(feed);
        Check(items.Select(x=>x.messengerOrder).SequenceEqual(new long[]{3,2,1})&&items.Count(x=>x.preview=="A")==2);
        sample();Check(feed.Unread==3&&pops==1);
        page.messengerEvents.Clear();sample();sample();
        feed=new SocialNotifications(folder);changes=new InboxChanges();sample();sample();
        Check(feed.Count==3&&feed.Unread==3&&pops==1&&feed.NewMessengerAlertCount()==0);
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
        Check(feed.Unread==1&&feed.NewMessengerAlertCount()==0&&pops==1&&Notices(feed).All(x=>x.muted));
        Check(feed.Command("mute:"+items[0].key)&&feed.Command("read:"+Notices(feed).Single(n=>n.preview=="quiet").key));
        page.rows[0].unread=false;page.rows[0].incoming=false;
        Check(feed.Command("rule:ignore:"+Notices(feed)[0].key));
        page.messengerEvents=new List<InboxRow>{ev("ignored",11)};sample();
        Check(!Notices(feed).Any(x=>x.preview=="ignored")&&feed.NewMessengerAlertCount()==0);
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
        string version="0.10.0",filename="Agent-Hub-"+version+"-setup.exe";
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
        var newer=read("0.9.9");
        Check(newer.Number==version&&read(version)==null&&read("1.0.0")==null);
        newer.ValidateManifest(new MemoryStream(sums));
        var wrong=(byte[])sums.Clone();wrong[0]=(byte)'f';
        bool denied=false;
        try{newer.ValidateManifest(new MemoryStream(wrong));}catch(InvalidDataException){denied=true;}
        Check(denied);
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
    public static void Main(string[] args){
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"HubSocial-"+Guid.NewGuid().ToString("N")));
        try{
            CheckUpdateFeed();
            CheckRecovery();
            CheckHistoryBounds(Path.Combine(temp.FullName,"bounds"));
            CheckConnectionLog(Path.Combine(temp.FullName,"checks"));
            CheckListChecks(Path.Combine(temp.FullName,"list-checks"));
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
            Check(next.NewLineAlertCount()==0);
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
            Check(next.NewLineAlertCount()==1);
            var same=new SocialNotifications.Snapshot();
            same.items.Add(SocialNotifications.Item("line",9,DateTimeOffset.UtcNow,new[]{"友人",incoming.preview}));
            Check(!next.Apply(same)&&next.Count==2);
            Check(next.NewLineAlertCount()==0);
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
            foreach(string name in new[]{"bounds","checks","storage","links","timeline","alreadyread","line-caption","list-checks","igtest","ig-sync","clocks","screenTimes","timing","messengerTiming","sync","stream"}){
                var timeline=Path.Combine(temp.FullName,name);
                if(Directory.Exists(timeline)){
                    foreach(var source in SocialNotifications.Sources)new NotificationHistory(timeline).Clear(source);
                    new LinePreviewPhotos(timeline).Clear();
                    if(name=="sync"||name=="list-checks"||name=="checks")File.Delete(Path.Combine(timeline,"social-disabled.txt"));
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
