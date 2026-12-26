using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// The Windows Muse app keeps a separate snapshot of its main transcript.
// Read that single, fixed file with the signed-in user's normal OS permissions.
// No app launch, profile scan, browser data, network request or on-disk plaintext.
static class MuseTranscript {
    const string Package = "Facebook.Muse_8xx8rvfyw5nnt";
    const string Route = "https://muse.ai/";
    const int Limit = 8 * 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    static string Hash(string value){
        using(var h=SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(Utf8.GetBytes(value))).Replace("-","").ToLowerInvariant();
    }
    static object Field(Dictionary<string,object> data,string key){
        object val;
        return data.TryGetValue(key,out val)?val:null;
    }
    static object Parse(byte[] buffer){
        var raw=Utf8.GetString(buffer);
        if(!Regex.IsMatch(raw,@"\A[0-9a-fA-F]{16}\n\{"))return new{state="unsupported"};
        var json=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=80};
        var record=json.DeserializeObject(raw.Substring(17)) as Dictionary<string,object>;
        if(record==null||!Object.Equals(Field(record,"schemaVersion"),7))return new{state="unsupported"};
        var ids=Field(record,"messageIds") as object[];
        var messages=Field(record,"messagesById") as Dictionary<string,object>;
        if(ids==null||messages==null||ids.Length<1||ids.Length>500)return new{state="unsupported"};
        long cached;
        if(!Int64.TryParse(Convert.ToString(Field(record,"cachedAtMs"),CultureInfo.InvariantCulture),out cached)||
            cached<946684800000L||cached>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+300000L)
            return new{state="unsupported"};
        var seen=new HashSet<string>();
        var rows=new List<object>();
        foreach(var key in ids){
            string id=key as string;
            if(id==null||!Regex.IsMatch(id,@"\A[A-Za-z0-9:_-]{1,180}\z")||!seen.Add(id))
                return new{state="unsupported"};
            var item=Field(messages,id) as Dictionary<string,object>;
            if(item==null||!Object.Equals(Field(item,"messageId"),id))return new{state="unsupported"};
            string sender=Field(item,"role") as string;
            string role=sender=="assistant"?"agent":sender=="user"?"me":null;
            string body=Field(item,"content") as string;
            DateTimeOffset created;
            if(role==null||String.IsNullOrWhiteSpace(body)||body.Length>65536||
                !Object.Equals(Field(item,"isTextStreaming"),false)||Field(item,"contentElision")!=null||
                Field(item,"delivery")!=null||
                !DateTimeOffset.TryParse(Field(item,"createdAt") as string,CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out created))continue;
            long ts=created.ToUnixTimeMilliseconds();
            if(ts<946684800000L||ts>cached+300000L)continue;
            // Same identity as DotBridge/companion.js and the offline WebView reader.
            string reference=Hash(json.Serialize(new[]{"muse",Route,role,id}));
            rows.Add(new{key=reference,role,body,ts});
        }
        return new{state="snapshot",data=new{finger=Hash("muse|"+Route),rows,cachedAt=cached,
            omitted=ids.Length-rows.Count,partial=!Object.Equals(Field(record,"hasMore"),false)||rows.Count!=ids.Length}};
    }
    public static object Read(){
        try{
            var dir=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach(var part in new[]{"Packages",Package,"LocalState","HatchEmbedDurableCache","chat-main-transcript.bin"}){
                dir=Path.Combine(dir,part);
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return new{state="unsupported"};
            }
            var file=new FileInfo(dir);
            long size=file.Length;
            DateTime modified=file.LastWriteTimeUtc;
            if(size<=0||size>Limit)return new{state="unsupported"};
            var data=File.ReadAllBytes(dir);
            file.Refresh();
            if(file.Length!=size||file.LastWriteTimeUtc!=modified||data.Length!=size)return new{state="changing"};
            var plain=ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser);
            try{return Parse(plain);}
            finally{Array.Clear(plain,0,plain.Length);}
        }catch(FileNotFoundException){return new{state="absent"};}
        catch(DirectoryNotFoundException){return new{state="absent"};}
        catch(IOException){return new{state="changing"};}
        catch(Exception){return new{state="unsupported"};}
    }
}
