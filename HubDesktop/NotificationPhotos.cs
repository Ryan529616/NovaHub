using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Optional artwork from this computer. Keep it out of the distributed site
// and the guest page. Backgrounds do not count as decoded sender photos.
static class SocialBadges {
    // The PNG of one site, or nothing when it is absent or unusable.
    internal static byte[] Read(string desktop,string site){
        var path=Path.Combine(desktop,"badges",site+".png");
        try{
            if(!File.Exists(path)||new FileInfo(path).Length>65536)return null;
            var bytes=File.ReadAllBytes(path);
            using(var input=new MemoryStream(bytes))
            using(var icon=Image.FromStream(input,false,true))
                return icon.RawFormat.Guid==System.Drawing.Imaging.ImageFormat.Png.Guid&&
                    icon.Width==icon.Height&&icon.Width>=16&&icon.Width<=256?bytes:null;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
         catch(OutOfMemoryException){} // GDI+ also uses this for invalid images.
        return null;
    }
    internal static string Styles(string desktop){
        var css=new StringBuilder();
        foreach(string site in SocialNotifications.Sources){
            var bytes=Read(desktop,site);
            if(bytes==null)continue;
            string badge=".sender."+site+">i";
            css.Append(badge).Append("{width:16px;height:16px;right:-2px;bottom:-1px;border:0;border-radius:")
                .Append(site=="messenger"?"50%":"28%")
                .Append(";background:var(--paper);box-shadow:0 0 0 1.5px var(--paper);pointer-events:none}")
                .Append(badge).Append(">svg{display:none}")
                .Append(badge).Append("::after{content:'';position:absolute;inset:0;background:center/contain no-repeat url(data:image/png;base64,")
                .Append(Convert.ToBase64String(bytes)).Append(")}");
        }
        return css.ToString();
    }
}

// One encrypted file per source. A picture only belongs to an exact retained
// preview and conversation. A display name is never a persistent identity.
class PreviewPhotos {
    internal string StorageFile {get{return file;}}
    protected sealed class Picture {
        public string kind,jpeg,element;
    }
    readonly string file,source;
    protected readonly Dictionary<string,Picture> saved=new Dictionary<string,Picture>();
    readonly byte[] purpose;
    const int MaxBytes=16777216;
    internal bool Error {get;private set;}
    internal int Restored {get;private set;}
    internal int Count {get{return saved.Count;}}
    protected bool blocked;
    protected static string Digest(string input){
        if(String.IsNullOrEmpty(input))return null;
        using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(input)));
    }
    protected static string Key(SocialItem row){
        return Digest(row.key+"\n"+row.threadKey);
    }
    // Restore before the website loads only when the retained receipts identify
    // one account. The viewer digest never enters a page packet or a file name.
    internal static string InstagramOwner(IEnumerable<SocialItem> items){
        var owners=items.Where(i=>i.source=="instagram"&&i.igRoute&&i.igRecipient!=null)
            .Select(i=>i.igRecipient).Distinct().Take(2).ToArray();
        return owners.Length==1?owners[0]:null;
    }
    static string InstagramKey(SocialItem row,string owner){
        return Digest(owner+"\n"+row.key+"\n"+row.threadKey);
    }
    bool Valid(Picture p){
        return p!=null&&(source=="line"?(p.kind=="lineContact"||p.kind=="lineGroup"):p.kind==source+"Inbox")&&p.jpeg!=null&&
            p.jpeg.Length<=24000&&p.jpeg.StartsWith("data:image/jpeg;base64,",StringComparison.Ordinal);
    }
    internal PreviewPhotos(string directory,string source){
        if(source!="line"&&source!="threads"&&source!="messenger"&&source!="instagram")throw new ArgumentException("source");
        this.source=source;
        // Preserve the existing LINE file name and DPAPI purpose exactly.
        purpose=Encoding.ASCII.GetBytes("AgentHub/"+(source=="line"?"Line":source)+"PreviewPhoto/1");
        file=Path.Combine(directory,source+"-preview-photos.bin");
        if(!File.Exists(file))return;
        try{
            if(new FileInfo(file).Length>MaxBytes)throw new InvalidDataException();
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),purpose,DataProtectionScope.CurrentUser);
            try{
                var records=new JavaScriptSerializer{MaxJsonLength=MaxBytes}
                    .Deserialize<Dictionary<string,Picture>>(Encoding.UTF8.GetString(bytes));
                if(records==null||records.Count>NotificationHistory.Limit||
                    records.Values.Any(x=>!Valid(x)))throw new InvalidDataException();
                saved=records;
            }finally{Array.Clear(bytes,0,bytes.Length);}
        }catch(Exception){blocked=Error=true;}
    }
    internal void Clear(){
        saved.Clear();Restored=0;
        try{
            File.Delete(file);File.Delete(file+".new");
            blocked=Error=false;
        }catch(Exception){Error=true;}
    }
    internal void Restore(IEnumerable<SocialItem> items){
        Restored=0;
        string owner=source=="instagram"?InstagramOwner(items):null;
        foreach(var row in items.Where(i=>i.source==source&&!String.IsNullOrEmpty(i.threadKey))){
            if(source=="instagram"&&(owner==null||row.igRecipient!=null&&row.igRecipient!=owner))continue;
            Picture pic;
            if(saved.TryGetValue(owner==null?Key(row):InstagramKey(row,owner),out pic)){
                if(owner!=null)row.igPhotoOwner=owner;
                row.avatar=pic.jpeg;row.avatarKind=pic.kind;Restored++;
            }
        }
    }
    internal void Sync(IEnumerable<SocialItem> items){
        if(blocked)return;
        var next=new Dictionary<string,Picture>();
        string owner=source=="instagram"?InstagramOwner(items):null;
        foreach(var row in items.Where(i=>i.source==source&&!String.IsNullOrEmpty(i.threadKey)).Take(NotificationHistory.Limit)){
            if(source=="instagram"&&(owner==null||row.igPhotoOwner!=owner||row.igRecipient!=null&&row.igRecipient!=owner))continue;
            string id=owner==null?Key(row):InstagramKey(row,owner);
            Picture prior;
            saved.TryGetValue(id,out prior);
            var pic=new Picture{jpeg=row.avatar,kind=row.avatarKind,element=Digest(row.lineToken)};
            if(prior!=null&&pic.element==null&&prior.jpeg==pic.jpeg)pic.element=prior.element;
            if(Valid(pic))next[id]=pic;
        }
        if(!Error&&saved.Count==next.Count&&next.All(p=>saved.ContainsKey(p.Key)&&
           saved[p.Key].jpeg==p.Value.jpeg&&saved[p.Key].kind==p.Value.kind&&saved[p.Key].element==p.Value.element))return;
        if(next.Count==0){Clear();return;}
        string tmp=file+".new";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=MaxBytes}.Serialize(next));
            try{
                var cipher=ProtectedData.Protect(bytes,purpose,DataProtectionScope.CurrentUser);
                File.WriteAllBytes(tmp,cipher);
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            }finally{Array.Clear(bytes,0,bytes.Length);}
            saved.Clear();foreach(var pair in next)saved.Add(pair.Key,pair.Value);
            Error=false;
        }catch(Exception){Error=true;}
        finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(Exception){Error=true;}}
    }
}

sealed class LinePreviewPhotos : PreviewPhotos {
    internal LinePreviewPhotos(string directory):base(directory,"line"){}
    // Only reuse an old picture for a new arrival when LINE's process,
    // instance, UIA runtime ID, group type and unique label still agree.
    internal void Reuse(InboxRow row){
        if(row.Avatar!=null||row.PhotoAttempted||row.LineToken==null||saved.Count==0)return;
        string token=Digest(row.LineToken);
        var matches=saved.Values.Where(x=>x.element==token&&x.kind==(row.IsGroup?"lineGroup":"lineContact"))
            .Select(x=>x.jpeg).Distinct().Take(2).ToList();
        if(matches.Count==1)row.Avatar=matches[0];
    }
    internal bool SameElement(SocialItem item,InboxRow row){
        if(row.LineToken==null)return false;
        if(item.lineToken!=null)return item.lineToken==row.LineToken;
        Picture pic;
        return saved.TryGetValue(Key(item),out pic)&&pic.element==Digest(row.LineToken);
    }
    // A backfilled message has its own notification key, and its preview
    // differs from the live last line. Use a verified delivery from the
    // same private thread, never a name-only photo or another relay page.
    internal int AttachVerified(List<SocialItem> items,InboxPage page){
        if(blocked||Error||page==null||page.state!="ready"||page.rows==null)return 0;
        int added=0;
        var eligible=items.Where(x=>x.source=="line"&&x.lineId!=null&&x.threadKey!=null&&x.nativeAt>0&&
            !x.group&&!x.business&&x.ignored==null&&x.avatarKind!="lineGroup").ToList();
        foreach(var g in eligible.GroupBy(x=>x.threadKey)){
            var missing=g.Where(i=>i.avatar==null&&i.imported&&i.nativeCount==0).ToArray();
            if(missing.Length==0)continue;
            var name=missing[0].title;
            if(g.Any(i=>i.title!=name)||items.Any(i=>i.source=="line"&&i.title==name&&
               i.threadKey!=null&&i.threadKey!=g.Key))continue;
            var matches=page.rows.Where(r=>r.title==name).Take(2).ToArray();
            if(matches.Length!=1)continue;
            var row=matches[0];
            if(row.IsGroup||row.group||row.business||String.IsNullOrEmpty(row.LineToken)||
               NotificationHistory.Key(row)!=g.Key||NotificationRules.Reason(row.title,row.preview,false,false)!=null)continue;
            var donors=g.Where(i=>i.nativeCount>0&&i.avatar!=null&&i.avatarKind=="lineContact").ToArray();
            foreach(var item in missing){
                var near=donors.Where(i=>Math.Abs(i.nativeAt-item.nativeAt)<=86400000L).ToArray();
                var bound=near.Where(i=>SameElement(i,row)).ToArray();
                var candidates=bound.Length>0?bound:near;
                if(candidates.Length==0||candidates.Select(i=>i.avatar).Distinct().Take(2).Count()!=1)continue;
                item.avatar=candidates[0].avatar;item.avatarKind="lineContact";
                if(bound.Length>0)item.lineToken=row.LineToken;
                added++;
            }
        }
        return added;
    }
}

// No directory of contacts. The encrypted records are reachable only by
// the exact active Windows toast (origin + OS id + arrival time).
sealed class ToastPhotos {
    readonly string folder;
    internal ToastPhotos(string data){folder=data;}
    internal string PathFor(string source){
        if(!SocialNotifications.Sources.Contains(source))throw new ArgumentException("source");
        return Path.Combine(folder,"toast-"+source+".bin");
    }
    static string Id(string key){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(key)));
    }
    static readonly byte[] version=Encoding.ASCII.GetBytes("AgentHub/ToastPhoto/1");
    static Dictionary<string,string> Load(string file){
        if(File.Exists(file)&&new FileInfo(file).Length<=2400000){
            try{
                var clear=ProtectedData.Unprotect(File.ReadAllBytes(file),version,DataProtectionScope.CurrentUser);
                try{
                    var data=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(clear));
                    if(data!=null&&data.Count<=80)return data;
                }finally{Array.Clear(clear,0,clear.Length);}
            }catch(CryptographicException){}catch(ArgumentException){}catch(InvalidOperationException){}
        }
        return new Dictionary<string,string>();
    }
    internal void Clear(string source){
        var file=PathFor(source);
        if(File.Exists(file))File.Delete(file);
    }
    internal void Sync(string source,IEnumerable<SocialItem> active){
        var file=PathFor(source);
        var old=Load(file);
        var next=new Dictionary<string,string>();
        foreach(var item in active.Where(i=>i.source==source&&i.key.StartsWith(source+"-",StringComparison.Ordinal))
                                  .OrderByDescending(i=>i.at).Take(80)){
            var key=Id(item.key);
            string pic=item.avatar;
            if(pic==null)old.TryGetValue(key,out pic);
            if(String.IsNullOrEmpty(pic)||pic.Length>24000||!pic.StartsWith("data:image/jpeg;base64,",StringComparison.Ordinal))continue;
            item.avatar=pic;
            next[key]=pic;
        }
        if(next.Count==0){Clear(source);return;}
        if(old.Count==next.Count&&old.All(kv=>next.ContainsKey(kv.Key)&&next[kv.Key]==kv.Value))return;
        Directory.CreateDirectory(folder);
        var temp=file+".tmp";
        var plain=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(next));
        try{
            var bytes=ProtectedData.Protect(plain,version,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(temp,bytes);
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }finally{
            Array.Clear(plain,0,plain.Length);
            if(File.Exists(temp))File.Delete(temp);
        }
    }
}

// The Windows appLogoOverride slot can contain either a sender photo or
// branding. Use the signed-in inbox as the authority, not the slot name.
sealed class InstagramPhotos {
    sealed class Entry {
        internal string title,photo,body;
        internal byte[] pixels;
        internal bool unread;
    }
    readonly string salt=Guid.NewGuid().ToString("N");
    List<Entry> list=new List<Entry>();
    byte[] logo;
    internal bool HasLogo {get{return logo!=null;}}
    internal void Clear(){list.Clear();logo=null;}
    string Digest(string value){
        using(var hash=SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(salt+value)));
    }
    internal static byte[] Sample(Stream stream){
        using(var image=new Bitmap(stream))
        using(var reduced=new Bitmap(image,24,24)){
            var rgb=new byte[24*24*3];
            int i=0;
            for(int y=0;y<24;y++)for(int x=0;x<24;x++){
                var c=reduced.GetPixel(x,y);
                rgb[i++]=c.R;rgb[i++]=c.G;rgb[i++]=c.B;
            }
            return rgb;
        }
    }
    internal static byte[] Sample(string photo){
        const string prefix="data:image/jpeg;base64,";
        if(String.IsNullOrEmpty(photo)||photo.Length>24000||!photo.StartsWith(prefix,StringComparison.Ordinal))return null;
        try{using(var input=new MemoryStream(Convert.FromBase64String(photo.Substring(prefix.Length))))return Sample(input);}
        catch(ArgumentException){}catch(FormatException){}catch(OutOfMemoryException){}
        return null;
    }
    internal static double Distance(byte[] a,byte[] b){
        if(a==null||b==null)return Double.MaxValue;
        int sum=0,n=0;
        // Ignore avatar corners, which can be transparent or already clipped.
        for(int y=0;y<24;y++)for(int x=0;x<24;x++){
            if((x-11.5)*(x-11.5)+(y-11.5)*(y-11.5)>110)continue;
            int k=(y*24+x)*3;
            for(int i=k;i<k+3;i++){sum+=Math.Abs(a[i]-b[i]);n++;}
        }
        return (double)sum/n;
    }
    // The white-backed XIG xxhdpi_launcher.png used for generic notifications
    // differs from the website favicon. Compare 6x6 block colours after resizing.
    static readonly byte[] launcher=Convert.FromBase64String(
        "/////v7+/v7+/v7+/v7+/////v7++fPz7sPS5L3b8ePx/f39/Pz89tXL8NTX3anA3rrX+/v7+vr6+eLK8tXJ7cDF4rzM+vr6+vr6+/Xr9OLM8NTH9uDj+vr5/v7+9vb29fX19PT09/f3/P39");
    static bool IsLauncher(byte[] rgb){
        int index=0,error=0;
        for(int y=0;y<24;y+=4)for(int x=0;x<24;x+=4)for(int c=0;c<3;c++){
            int sum=0;
            for(int j=0;j<4;j++)for(int k=0;k<4;k++)sum+=rgb[((y+j)*24+x+k)*3+c];
            error+=Math.Abs(sum/16-launcher[index++]);
        }
        return error<6*launcher.Length;
    }
    internal bool IsLogo(byte[] pic){
        if(pic==null)return false;
        if(IsLauncher(pic)||Distance(pic,logo)<24)return true;
        // The large touch icon and small favicon can have different padding.
        // Recognize the camera glyph only with the surrounding pink gradient.
        int white=0,ring=0,pink=0;
        for(int y=0;y<24;y++)for(int x=0;x<24;x++){
            int i=(y*24+x)*3;
            bool light=pic[i]>205&&pic[i+1]>205&&pic[i+2]>205;
            double d=(x-11.5)*(x-11.5)+(y-11.5)*(y-11.5);
            if(light){white++;if(d>=9&&d<=29)ring++;}
            else if(pic[i]>150&&pic[i]-pic[i+1]>55&&pic[i+2]>60)pink++;
        }
        return white>=65&&pink>=120&&ring>=19;
    }
    internal bool Update(InboxPage page){
        bool changed=logo!=page.SiteIcon;
        logo=page.SiteIcon;
        var next=new List<Entry>();
        foreach(var row in page.rows){
            var prior=list.FirstOrDefault(x=>x.photo==row.Avatar);
            var entry=new Entry{title=row.title,photo=row.Avatar,body=Digest(row.preview),unread=row.unread,
                pixels=prior==null?Sample(row.Avatar):prior.pixels};
            if(!changed&&!list.Any(x=>x.title==entry.title&&x.unread==entry.unread&&x.photo==entry.photo&&x.body==entry.body))
                changed=true;
            next.Add(entry);
        }
        changed|=list.Count!=next.Count;
        list=next;
        return changed;
    }
    internal bool Resolve(SocialItem item){
        if(item.source!="instagram"||item.key.StartsWith("inbox-")||item.avatarKind=="igMatched"||item.igPhotoOwner!=null)return false;
        var raw=item.notificationPhoto;
        if(raw==null)return false;
        var pixels=Sample(raw);
        bool brand=IsLogo(pixels);
        string body=Digest(item.preview);
        // A title by itself, a common phrase, or similar colours do not
        // identify a sender. Reject ambiguous matches and duplicate photos.
        var similar=list.Where(e=>Distance(e.pixels,pixels)<14).ToList();
        var same=similar.Count==1?similar[0]:null;
        bool verified=!brand&&same!=null&&Distance(same.pixels,pixels)<8&&
            !String.IsNullOrEmpty(same.title)&&!IsLogo(same.pixels)&&
            !String.Equals(same.title,"Instagram",StringComparison.OrdinalIgnoreCase)&&
            list.Count(e=>e.title==same.title)==1&&
            (same.title==item.title||item.preview.StartsWith(same.title+"：",StringComparison.Ordinal)||
             item.preview.StartsWith(same.title+": ",StringComparison.Ordinal)||
             (item.preview.Length>0&&same.unread&&same.body==body&&list.Count(e=>e.body==body)==1));
        string kind=verified?"igMatched":brand?"igLogo":similar.Count==1?"igSimilar":"igNotification";
        string photo=verified?same.photo:brand?null:raw;
        bool changed=item.avatarKind!=kind||item.avatar!=photo;
        item.avatarKind=kind;
        item.avatar=photo;
        if(verified)item.notificationPhoto=null;
        return changed;
    }
}
