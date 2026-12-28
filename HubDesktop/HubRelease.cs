using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// Only the registered per-user Windows installation can opt in.
// Keep version numbers, profile contents and access tokens out of HTTP requests.
static class InstalledHub {
#if UPDATE_TEST
    internal const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{3E3B92BC-E337-4783-BF23-B048749FCAB9}_is1";
    internal static readonly string Home=Environment.GetEnvironmentVariable("AGENT_HUB_HOME");
#else
    internal const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7E1D3C4-2F0A-4C59-9D3E-6A6B1C8F4E17}_is1";
    internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentHub");
#endif
    internal static string Folder {get{return Path.Combine(Home,"updates");}}
    internal static string Flag {get{return Path.Combine(Folder,"enabled");}}
    internal static string LockName {get{return @"Local\AgentHubUpdating:"+Home.Replace('\\','/').ToLowerInvariant();}}
    internal static bool Updating(){
        System.Threading.EventWaitHandle signal;
        if(!System.Threading.EventWaitHandle.TryOpenExisting(LockName,out signal))return false;
        signal.Dispose();return true;
    }
    internal static string Registered(string app){
        using(var key=Registry.CurrentUser.OpenSubKey(Key)){
            if(key==null||!String.Equals(((string)key.GetValue("InstallLocation","")).TrimEnd('\\'),
                app.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return null;
            return (string)key.GetValue("DisplayVersion");
        }
    }
    internal static bool Below(string path,string root){
        return Path.GetFullPath(path).TrimEnd('\\').StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    internal static void Regular(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected link");
    }
}

sealed class HubRelease {
    internal const string Repo="https://github.com/Ryan529616/agent-hub";
    internal const string Latest="https://api.github.com/repos/Ryan529616/agent-hub/releases/latest";
    const int Limit=160*1024*1024;
    internal sealed class Asset {
        public string name{get;set;} public string state{get;set;} public string browser_download_url{get;set;}
        public string digest{get;set;} public long size{get;set;}
    }
    internal sealed class Entry {
        public bool? draft{get;set;} public bool? prerelease{get;set;}
        public string tag_name{get;set;} public string html_url{get;set;} public string published_at{get;set;}
        public Asset[] assets{get;set;}
    }
    internal string Number;
    internal Asset Setup,Checksums;
    internal static Version Parse(string value){
        if(!Regex.IsMatch(value??"",@"\A(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\z"))
            throw new InvalidDataException("Invalid version");
        return new Version(value);
    }
    internal static HubRelease Read(string json,string current){
        var doc=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=32}.Deserialize<Entry>(json);
        if(doc==null||doc.draft!=false||doc.prerelease!=false||String.IsNullOrEmpty(doc.published_at)||
           doc.tag_name==null||!doc.tag_name.StartsWith("v",StringComparison.Ordinal)||
           doc.html_url!=Repo+"/releases/tag/"+doc.tag_name)throw new InvalidDataException("Not a stable release");
        string version=doc.tag_name.Substring(1);
        if(Parse(version)<=Parse(current))return null;
        return new HubRelease{Number=version,Setup=Get(doc,"Agent-Hub-"+version+"-setup.exe",Limit),
            Checksums=Get(doc,"SHA256SUMS.txt",65536)};
    }
    static Asset Get(Entry release,string name,int limit){
        if(release.assets==null)throw new InvalidDataException();
        var a=release.assets.Single(f=>f!=null&&f.name==name);
        if(a.state!="uploaded"||a.size<1||a.size>limit||!Regex.IsMatch(a.digest??"",@"\Asha256:[a-f0-9]{64}\z")||
            a.browser_download_url!=Repo+"/releases/download/"+release.tag_name+"/"+name)throw new InvalidDataException();
        return a;
    }
    internal static bool DownloadHost(Uri u){
        return u.IsAbsoluteUri&&u.Scheme=="https"&&u.Port==443&&u.UserInfo==""&&u.Fragment==""&&
            (u.IdnHost=="release-assets.githubusercontent.com"||u.IdnHost=="objects.githubusercontent.com");
    }
    internal static void Fetch(string address,Stream output,long limit){
#if UPDATE_TEST
        // A separate test installation only. No network or production registration.
        var fixture=Path.Combine(InstalledHub.Home,"feed",address==Latest?"latest.json":new Uri(address).Segments.Last());
        if(new FileInfo(fixture).Length>limit)throw new InvalidDataException();
        using(var f=File.OpenRead(fixture))f.CopyTo(output);
#else
        // The desktop is built against the legacy .NET Framework network defaults.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var url=new Uri(address);
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        for(int hop=0;hop<=3;hop++){
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="AgentHub-Windows-Updater";req.Accept=address==Latest?"application/vnd.github+json":"application/octet-stream";
            req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.Timeout=18000;req.ReadWriteTimeout=18000;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var res=(HttpWebResponse)req.GetResponse()){
                int status=(int)res.StatusCode;
                if(status==302||status==301||status==307||status==308||status==303){
                    Uri next;
                    if(address==Latest||!Uri.TryCreate(url,res.Headers["Location"],out next)||!DownloadHost(next))throw new InvalidDataException();
                    url=next;continue;
                }
                if(status!=200||res.ContentLength>limit)throw new InvalidDataException();
                using(var input=res.GetResponseStream()){
                    byte[] data=new byte[65536];long total=0;int n;
                    while((n=input.Read(data,0,data.Length))!=0){
                        if((total+=n)>limit||elapsed.Elapsed.TotalMinutes>4)throw new InvalidDataException();
                        output.Write(data,0,n);
                    }
                    if(total==0||(res.ContentLength>=0&&total!=res.ContentLength))throw new InvalidDataException();
                }
                return;
            }
        }
        throw new InvalidDataException();
#endif
    }
    internal static HubRelease Check(string current){
        using(var m=new MemoryStream()){
            Fetch(Latest,m,1048576);
            return Read(Encoding.UTF8.GetString(m.ToArray()),current);
        }
    }
    internal static string Hash(Stream stream){
        stream.Position=0;
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    internal void ValidateManifest(Stream data){
        if(data.Length!=Checksums.size||"sha256:"+Hash(data)!=Checksums.digest)throw new InvalidDataException();
        data.Position=0;
        string[] lines;
        using(var reader=new StreamReader(data,Encoding.UTF8))lines=reader.ReadToEnd().Split('\n');
        var found=lines.Select(x=>x.TrimEnd('\r')).Where(x=>x.EndsWith(" "+Setup.name,StringComparison.Ordinal)||x.EndsWith("*"+Setup.name,StringComparison.Ordinal)).ToArray();
        if(found.Length!=1||!Regex.IsMatch(found[0],@"\A"+Setup.digest.Substring(7)+@" [ *]"+Regex.Escape(Setup.name)+@"\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new InvalidDataException("Checksum mismatch");
    }
    internal void Download(string path){
        using(var m=new MemoryStream()){
            Fetch(Checksums.browser_download_url,m,Checksums.size);ValidateManifest(m);
        }
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            Fetch(Setup.browser_download_url,file,Setup.size);file.Flush(true);
            if(file.Length!=Setup.size||"sha256:"+Hash(file)!=Setup.digest)throw new InvalidDataException("Download mismatch");
        }
    }
}
