using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

// Read-only join for a live, origin-verified Windows toast. Chrome's launch
// token is not a sender. Only the matching site's notification.uri determines
// the conversation. Neither the token nor the URI is kept in the Hub.
static class InstagramTargets {
    const string Origin="https://www.instagram.com/";
    const string Prefix="DATA:https_www.instagram.com_0\0";
    const int MaxBlock=4194304;
    static readonly Regex Route=new Regex(@"\Ahttps://www\.instagram\.com/direct/t/([0-9]{1,40})/?(?:\?[^\s#]*)?\z",RegexOptions.CultureInvariant);
    internal static string Token(string browser,string source,string xml){
        if(browser!="Chrome"||source!="instagram"||String.IsNullOrEmpty(xml)||xml.Length>65536)return null;
        try{
            var doc=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))
                doc.Load(reader);
            var parts=doc.DocumentElement.GetAttribute("launch").Split('|');
            if(parts.Length!=7||parts[2]!="Default"||parts[5]!=Origin)return null;
            var tag=Uri.UnescapeDataString(parts[6]);
            return tag.StartsWith("p#"+Origin+"#",StringComparison.Ordinal)&&tag.Length<=512&&
                !tag.Any(Char.IsControl)?tag:null;
        }catch(XmlException){return null;}catch(UriFormatException){return null;}
    }
    internal static void Resolve(Dictionary<string,SocialItem> tokens){
        if(tokens.Count==0)return;
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Google\Chrome\User Data\Default\Platform Notifications");
        Resolve(folder,tokens);
    }
    internal static void Resolve(string folder,Dictionary<string,SocialItem> tokens){
        if(tokens.Count==0||!Directory.Exists(folder))return;
        var wanted=tokens.Where(t=>t.Value!=null&&t.Value.source=="instagram"&&t.Value.threadKey==null&&
            t.Key.StartsWith("p#"+Origin+"#",StringComparison.Ordinal)).ToDictionary(t=>Prefix+t.Key,t=>t.Value);
        if(wanted.Count==0)return;
        var found=new Dictionary<SocialItem,string>();
        try{
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)return;
            long budget=32*1024*1024;
            foreach(var f in new DirectoryInfo(folder).EnumerateFiles()){
                if(!Regex.IsMatch(f.Name,@"\A[0-9]{6,12}\.(?:ldb|log)\z")||(f.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                if((budget-=f.Length)<0)return;
                using(var stream=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    if(stream.Length>16*1024*1024)return;
                    using(var reader=new BinaryReader(stream)){
                        var b=reader.ReadBytes((int)stream.Length);
                        try{
                            if(f.Extension==".ldb")Table(b,wanted,found);
                            else Journal(b,wanted,found);
                        }finally{Array.Clear(b,0,b.Length);}
                    }
                }
            }
        }catch(IOException){return;}catch(UnauthorizedAccessException){return;}catch(InvalidDataException){return;}
        catch(ArgumentException){return;}catch(OverflowException){return;}
        foreach(var kv in found)if(kv.Value!=null){
            kv.Key.threadKey=kv.Value;kv.Key.igRoute=true;
        }
    }
    // Bounded LevelDB decoding. Compare the exact DATA key before reading
    // any protobuf fields. Do not open the store as a writer, recover it,
    // deserialize executable objects, or visit a link.
    static void Require(bool valid){if(!valid)throw new InvalidDataException();}
    static long Number(byte[] b,ref int i,int end){
        long result=0;
        for(int shift=0;shift<63;shift+=7){
            Require(i<end);
            byte x=b[i++];result|=(long)(x&127)<<shift;
            if(x<128)return result;
        }
        throw new InvalidDataException();
    }
    static int Size(byte[] b,ref int i,int end){return checked((int)Number(b,ref i,end));}
    static byte[] Block(byte[] b,int off,int length){
        Require(length>0&&length<=MaxBlock&&off>=0&&off<b.Length-length);
        int end=off+length;
        if(b[end]==0){var raw=new byte[length];Buffer.BlockCopy(b,off,raw,0,length);return raw;}
        Require(b[end]==1);
        int i=off,n=Size(b,ref i,end),pos=0;
        Require(n<=MaxBlock);
        var output=new byte[n];
        while(i<end){
            int x=b[i++],type=x&3,v=x>>2;
            if(type==0){
                if(v>=60){
                    int bytes=v-59;Require(i<=end-bytes);v=0;
                    for(int j=0;j<bytes;j++)v|=b[i++]<<(8*j);
                }
                Require(v>=0&&v<end-i&&v<n-pos);
                Buffer.BlockCopy(b,i,output,pos,v+1);pos+=v+1;i+=v+1;
            }else{
                int bytes=type==3?4:type,offset=0;
                Require(i<=end-bytes);
                for(int j=0;j<bytes;j++)offset|=b[i++]<<(8*j);
                int amount=1+v;
                if(type==1){offset+=(x&224)<<3;amount=4+(v&7);}
                Require(offset>0&&offset<=pos&&amount<=n-pos);
                for(int j=0;j<amount;j++,pos++)output[pos]=output[pos-offset];
            }
        }
        Require(pos==n);
        return output;
    }
    static void Entries(byte[] b,Action<byte[],int,int,int> visit){
        Require(b.Length>=4);
        int restart=BitConverter.ToInt32(b,b.Length-4);
        Require(restart>=0&&restart<=(b.Length-4)/4);
        int end=b.Length-4-restart*4,i=0;
        byte[] key=new byte[4096];int used=0;
        while(i<end){
            int shared=Size(b,ref i,end),extra=Size(b,ref i,end),size=Size(b,ref i,end);
            Require(shared<=used&&extra<=key.Length-shared&&extra<=end-i);
            Buffer.BlockCopy(b,i,key,shared,extra);i+=extra;used=shared+extra;
            Require(size<=end-i);
            visit(key,used,i,size);i+=size;
        }
    }
    static void Table(byte[] raw,Dictionary<string,SocialItem> wanted,Dictionary<SocialItem,string> found){
        int pos=raw.Length-48;
        Require(pos>=0&&BitConverter.ToUInt64(raw,raw.Length-8)==0xdb4775248b80fb57UL);
        Size(raw,ref pos,raw.Length);Size(raw,ref pos,raw.Length);
        var index=Block(raw,Size(raw,ref pos,raw.Length),Size(raw,ref pos,raw.Length));
        var offsets=new HashSet<int>();
        var routes=wanted.Keys.Select(Encoding.UTF8.GetBytes).ToArray();
        byte[] previous=null;
        int budget=32*1024*1024;
        Entries(index,(separator,k,start,size)=>{
            // Skip blocks outside the requested key ranges. The last eight
            // bytes of each internal separator contain the sequence/type.
            Require(k>=8);
            byte[] upper=new byte[k-8];
            Buffer.BlockCopy(separator,0,upper,0,upper.Length);
            bool relevant=routes.Any(r=>(previous==null||Compare(r,previous)>=0)&&Compare(r,upper)<=0);
            previous=upper;
            if(!relevant)return;
            int stop=start+size;
            int off=Size(index,ref start,stop),len=Size(index,ref start,stop);
            Require(offsets.Add(off));
            var block=Block(raw,off,len);
            Require((budget-=block.Length)>=0);
            try{
                Entries(block,(key,n,i,bytes)=>{
                    if(n<=8||key[n-8]!=1)return;
                    Match(key,0,n-8,block,i,wanted,found,bytes);
                });
            }finally{Array.Clear(block,0,block.Length);}
        });
    }
    static int Compare(byte[] a,byte[] b){
        for(int i=0;i<Math.Min(a.Length,b.Length);i++)if(a[i]!=b[i])return a[i]-b[i];
        return a.Length-b.Length;
    }
    static void Journal(byte[] b,Dictionary<string,SocialItem> wanted,Dictionary<SocialItem,string> found){
        int i=0;
        using(var batch=new MemoryStream()){
            while(i<=b.Length-7){
                int remain=32768-i%32768;
                if(remain<7){i+=remain;continue;}
                int len=BitConverter.ToUInt16(b,i+4),type=b[i+6];i+=7;
                if(type==0||len>b.Length-i)break;
                Require(type<=4&&len<=remain-7);
                if(type==1||type==2)batch.SetLength(0);
                batch.Write(b,i,len);i+=len;
                if(type!=1&&type!=4)continue;
                var data=batch.GetBuffer();int end=(int)batch.Length;
                Require(end>=12);
                int n=BitConverter.ToInt32(data,8),p=12;
                for(int j=0;j<n;j++){
                    Require(p<end);
                    int action=data[p++],key=Size(data,ref p,end),start=p;
                    Require(action<=1&&key<=end-p);p+=key;
                    if(action==0)continue;
                    int size=Size(data,ref p,end);Require(size<=end-p);
                    Match(data,start,key,data,p,wanted,found,size);p+=size;
                }
                Array.Clear(data,0,end);
            }
        }
    }
    static void Match(byte[] key,int start,int count,byte[] data,int i,Dictionary<string,SocialItem> wanted,Dictionary<SocialItem,string> found,int size){
        if(count<Prefix.Length||count>Prefix.Length+512)return;
        for(int j=0;j<Prefix.Length;j++)if(key[start+j]!=Prefix[j])return;
        string id=Encoding.UTF8.GetString(key,start,count);
        SocialItem item;
        if(!wanted.TryGetValue(id,out item))return;
        Require(size<=data.Length-i);
        string owner;
        string hash=ReadTarget(data,i,i+size,id.Substring(Prefix.Length),item.at,out owner);
        if(hash==null)return;
        string earlier;
        if(found.TryGetValue(item,out earlier)&&(earlier!=hash||item.igRecipient!=owner)){
            found[item]=null;item.igRecipient=null;
        }else{
            found[item]=hash;item.igRecipient=owner;
        }
    }
    // Chromium NotificationDatabaseData fields 2 (origin), 5 (id),
    // 9 (creation time), 4 (NotificationData) and nested 8 (data).
    internal static string ReadTarget(byte[] data,int i,int end,string token,long at){
        string unused;
        return ReadTarget(data,i,end,token,at,out unused);
    }
    internal static string ReadTarget(byte[] data,int i,int end,string token,long at,out string owner){
        owner=null;
        long created=0;
        int payload=-1,limit=0;
        bool origin=false,id=false;
        for(int depth=0;depth<2;depth++){
            while(i<end){
                int field=Size(data,ref i,end),wire=field&7;field>>=3;
                if(wire==0){long num=Number(data,ref i,end);if(depth==0&&field==9)created=num;continue;}
                Require(wire==1||wire==2||wire==5);
                int len=wire==2?Size(data,ref i,end):wire==1?8:4;
                Require(len<=end-i);
                if(wire==2&&depth==0&&field==2)origin=len==Origin.Length&&Encoding.UTF8.GetString(data,i,len)==Origin;
                if(wire==2&&depth==0&&field==5)id=len==token.Length&&Encoding.UTF8.GetString(data,i,len)==token;
                if(wire==2&&field==(depth==0?4:8)){payload=i;limit=i+len;}
                i+=len;
            }
            if(!id||!origin||payload<0||created==0||Math.Abs(created/1000-11644473600000L-at)>30000)return null;
            i=payload;end=limit;payload=-1;
        }
        // Only the observed leading string property "uri" of the V8 object.
        // A link embedded in a message or another field cannot match.
        if(end-i<25||data[i]!=255||data[i+2]!=254||data[i+15]!=255||
            Encoding.ASCII.GetString(data,i+17,7)!="o\"\u0003uri\"")return null;
        i+=24;
        int length=Size(data,ref i,end);
        if(length<1||length>2048||length>end-i)return null;
        var m=Route.Match(Encoding.UTF8.GetString(data,i,length));
        if(!m.Success)return null;
        // The current five-property IG envelope ends with targetUserId.
        // The recipient is never a sender. Ignore unknown encodings.
        if(data[end-2]=='{'&&data[end-1]==5){
            const string last="\"\u000ctargetUserId\"";
            for(int n=4;n<=24;n++){
                int start=end-2-n-last.Length-1;
                if(start<i+length)break;
                if(data[start+last.Length]!=n||data[start]!='"'||Encoding.ASCII.GetString(data,start,last.Length)!=last)continue;
                owner=NotificationHistory.InstagramAccount(Encoding.ASCII.GetString(data,end-2-n,n));
                break;
            }
        }
        string path="/direct/t/"+m.Groups[1].Value,thread=NotificationHistory.Key(new InboxRow{id=path});
        SocialLinks.Remember("instagram",thread,path);
        return thread;
    }
}
