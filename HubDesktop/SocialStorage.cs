using System;
using System.IO;
using System.Linq;

sealed partial class SocialNotifications {
    static long SizeOf(string file){
        try{return new FileInfo(file).Length;}
        catch(FileNotFoundException){return 0;}
        catch(DirectoryNotFoundException){return 0;}
        catch(IOException){return -1;}
        catch(UnauthorizedAccessException){return -1;}
    }
    static bool CanPrune(SocialItem i){
        // An imported conversation or a send record is more than a preview, even after everything in it is settled.
        return i.reply==null&&(i.trail==null||i.trail.Count==0)&&!i.unread&&!i.pinned&&!i.muted&&i.remindAt==0&&!i.explicitKeep&&i.ignored==null;
    }
    PreviewPhotos Archive(string source){return source=="line"?lineArchive:inboxArchives[source];}
    internal object StorageUsage(){
        return Sources.ToDictionary(s=>s,s=>{
            long archive=SizeOf(Archive(s).StorageFile),toast=SizeOf(cache.PathFor(s));
            return new {count=rows.Count(i=>i.source==s),unread=UnreadFor(s),limit=NotificationHistory.Limit,removed=history.Removed(s),
                removable=rows.Count(i=>i.source==s&&CanPrune(i)),bytes=SizeOf(history.FileFor(s)),
                photos=archive<0||toast<0?-1:archive+toast};
        });
    }
    // Only fixed paths belonging to the selected source. Never open a profile,
    // change consent, mark a message read, or clear the duplicate filter.
    internal string Clean(string action,string source,int expected){
        if(expected!=revision||expected<=0||!Sources.Contains(source)||!Enabled(source))return "changed";
        var archive=Archive(source);
        if(action=="read"){
            var keep=rows.Where(i=>i.source!=source||!CanPrune(i)).ToList();
            if(keep.Count==rows.Count)return "changed";
            if(!history.Prune(source,keep,seen))return "storage";
            rows.Clear();rows.AddRange(keep);
            generation++;
            archive.Sync(rows);
            return archive.Error?"partial":"ok";
        }
        if(action!="photos")return "changed";
        generation++;
        icons.Remove(source);
        if(source=="line")LinePhotos.Clear();
        if(source=="instagram")instagram.Clear();
        foreach(var i in rows.Where(i=>i.source==source))
            i.avatar=i.avatarKind=i.notificationPhoto=i.igPhotoOwner=null;
        archive.Clear();
        try{cache.Clear(source);}
        catch(IOException){return "partial";}
        catch(UnauthorizedAccessException){return "partial";}
        return archive.Error?"partial":"ok";
    }
}
