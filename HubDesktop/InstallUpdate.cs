using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Security.Principal;
using Microsoft.Win32;

// This helper is embedded in the desktop program. It runs outside the folder
// replaced by Inno Setup, holds the exact verified file open, and never kills Hub.
static class InstallUpdate {
    static readonly string Run=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string Installer=Path.Combine(Run,"setup.exe");
    static readonly string Backup=Path.Combine(Run,"previous");
    static readonly string Blocked=Path.Combine(InstalledHub.Folder,"failed-version");
    internal static readonly string[] Areas={"HubDesktop","DotBackground","DotBridge","NativeHistory","LineReader","runtime","licenses","dist","guest-dist","community"};
    // The bundled samples. Versions before them have no such folder, and an owner may have put one of their own there.
    const string Extensions="extensions";
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int MessageBoxW(IntPtr owner,string text,string title,uint flags);
    static string app,exe,oldVersion,newVersion;
    static string[] tasks;
    static string language;
    // asked: the owner chose to update now. show: their window was open, so it opens again.
    static bool asked,show;
    static readonly Dictionary<string,object> oldKeys=new Dictionary<string,object>();
    static readonly Dictionary<string,RegistryValueKind> kinds=new Dictionary<string,RegistryValueKind>();
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static void Report(string state){
        try{File.WriteAllText(Path.Combine(InstalledHub.Folder,"last-install.json"),
            new JavaScriptSerializer().Serialize(new {from=oldVersion,to=newVersion,state,asked,at=DateTime.UtcNow.ToString("o")}));}
        catch(Exception){}
    }
    static void SaveKeys(){
        using(var key=Registry.CurrentUser.OpenSubKey(InstalledHub.Key)){
            foreach(string name in key.GetValueNames()){
                oldKeys.Add(name,key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames));
                kinds.Add(name,key.GetValueKind(name));
            }
            language=(string)key.GetValue("Inno Setup: Language","zh");
            Require(language=="zh"||language=="en");
        }
        var selected=new List<string>();
        foreach(var id in new[]{"startup","desktop"}){
            var folder=id=="startup"?Environment.SpecialFolder.Startup:Environment.SpecialFolder.DesktopDirectory;
#if UPDATE_TEST
            string name="Agent Hub QA 020-Codex.lnk";
#else
            string name="NovaHub.lnk";
#endif
            if(File.Exists(Path.Combine(Environment.GetFolderPath(folder),name)))selected.Add(id);
        }
        tasks=selected.ToArray();
    }
    static bool Link(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
    // The owner's extensions may link to folders elsewhere. Those stay as they are and are not copied.
    static void CopyTree(string src,string dest,bool leaveLinks=false){
        if(leaveLinks&&Link(src))return;
        InstalledHub.Regular(src);
        Directory.CreateDirectory(dest);InstalledHub.Regular(dest);
        foreach(var file in Directory.GetFiles(src)){
            if(leaveLinks&&Link(file))continue;
            InstalledHub.Regular(file);
            string target=Path.Combine(dest,Path.GetFileName(file));
            if(File.Exists(target))InstalledHub.Regular(target);
            File.Copy(file,target,true);
        }
        foreach(var dir in Directory.GetDirectories(src))CopyTree(dir,Path.Combine(dest,Path.GetFileName(dir)),leaveLinks);
    }
    // What the failed version added. Everything that was there before it, the owner's files included, is in the backup.
    static void RemoveAdded(string saved,string live){
        if(!Directory.Exists(live)||Link(live))return;
        foreach(var file in Directory.GetFiles(live))
            if(!Link(file)&&!File.Exists(Path.Combine(saved,Path.GetFileName(file))))File.Delete(file);
        foreach(var dir in Directory.GetDirectories(live))RemoveAdded(Path.Combine(saved,Path.GetFileName(dir)),dir);
        if(!Directory.Exists(saved)&&!Directory.EnumerateFileSystemEntries(live).Any())Directory.Delete(live);
    }
    internal static void SaveFiles(string app,string Backup){
        Directory.CreateDirectory(Backup);InstalledHub.Regular(Backup);
        // Deliberately exclude the user's profile, cache, accounts and database.
        foreach(string name in Areas)CopyTree(Path.Combine(app,name),Path.Combine(Backup,name));
        if(Directory.Exists(Path.Combine(app,Extensions)))CopyTree(Path.Combine(app,Extensions),Path.Combine(Backup,Extensions),true);
        foreach(string f in Directory.GetFiles(app)){
            string name=Path.GetFileName(f);
            if(!name.EndsWith(".py",StringComparison.OrdinalIgnoreCase)&&name!="LICENSE.txt"&&
                !System.Text.RegularExpressions.Regex.IsMatch(name,@"^unins[0-9]{3}\.(exe|dat|msg)$"))continue;
            InstalledHub.Regular(f);File.Copy(f,Path.Combine(Backup,name));
        }
        Require(File.Exists(Path.Combine(Backup,"HubDesktop","AgentHub.exe"))&&File.Exists(Path.Combine(Backup,"server.py")));
    }
    internal static void RestoreFiles(string app,string Backup){
        CopyTree(Backup,app);
        RemoveAdded(Path.Combine(Backup,Extensions),Path.Combine(app,Extensions));
    }
    // A scanner or an ending process can hold one file for some seconds. Half a rollback is worse than a late one.
    internal static void Persist(Action step,int tries,int pause){
        for(int n=1;;n++){
            try{step();return;}
            catch(IOException){if(n>=tries)throw;}
            catch(UnauthorizedAccessException){if(n>=tries)throw;}
            Thread.Sleep(pause);
        }
    }
    static void Restore(){
        Persist(()=>RestoreFiles(app,Backup),12,2500);
        using(var key=Registry.CurrentUser.CreateSubKey(InstalledHub.Key)){
            foreach(var item in oldKeys)key.SetValue(item.Key,item.Value,kinds[item.Key]);
        }
    }
    // Brings Hub back only after the old window and its service have really ended, and never beside another one.
    internal static bool ComeBack(Func<bool> ended,Func<bool> running,Action start){
        if(!ended()||running())return false;
        start();return true;
    }
    static bool Ready(Process proc){
        string path=Path.Combine(InstalledHub.Home,"desktop","status.json");
        for(int i=0;i<90&&!proc.HasExited;i++){
            Thread.Sleep(500);
            try{
                var info=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
                if(Convert.ToInt32(info["pid"])==proc.Id&&(string)info["state"]=="ready")return true;
            }catch(Exception){}
        }
        return false;
    }
    static Process Restart(){
        return Process.Start(new ProcessStartInfo(exe,show?"show":"--background"){
            UseShellExecute=false,WorkingDirectory=app,WindowStyle=ProcessWindowStyle.Hidden
        });
    }
    static bool Apply(){
        var args="/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NORESTARTAPPLICATIONS /SP- /LANG="+language+
            " /DIR=\""+app+"\" /TASKS=\""+String.Join(",",tasks)+"\"";
        using(var setup=Process.Start(new ProcessStartInfo(Installer,args){
            UseShellExecute=false,WorkingDirectory=Run,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        })){
            setup.WaitForExit();
            return setup.ExitCode==0&&InstalledHub.Registered(app)==newVersion&&File.Exists(exe)&&
                File.Exists(Path.Combine(app,"server.py"))&&File.Exists(Path.Combine(app,"dist","index.html"))&&
                File.Exists(Path.Combine(app,"runtime","python.exe"));
        }
    }
    static int Main(){
        bool committed=false,changed=false,restarting=false;
        EventWaitHandle gate=null;
        try{
            Require(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator));
            Require(Directory.GetParent(Run).FullName.Equals(InstalledHub.Folder,StringComparison.OrdinalIgnoreCase));
            InstalledHub.Regular(Run);InstalledHub.Regular(InstalledHub.Folder);
            var info=Console.ReadLine().Split('|');
            Require(info.Length==6&&(info[5]=="idle"||info[5]=="asked"||info[5]=="show"));
            show=info[5]=="show";asked=show||info[5]=="asked";
            Require(asked||File.Exists(InstalledHub.Flag));
            oldVersion=info[2];newVersion=info[3];
            Require(HubRelease.Parse(newVersion)>HubRelease.Parse(oldVersion));
            using(var desktop=Process.GetProcessById(Int32.Parse(info[0])))
            using(var service=Process.GetProcessById(Int32.Parse(info[1]))){
                exe=desktop.MainModule.FileName;
                app=Directory.GetParent(Path.GetDirectoryName(exe)).FullName;
                Require(String.Equals(exe,Path.Combine(app,"HubDesktop","AgentHub.exe"),StringComparison.OrdinalIgnoreCase));
                Require(String.Equals(service.MainModule.FileName,Path.Combine(app,"runtime","python.exe"),StringComparison.OrdinalIgnoreCase));
                Require(!InstalledHub.Below(Run,app)&&InstalledHub.Registered(app)==oldVersion);
                InstalledHub.Regular(app);InstalledHub.Regular(Installer);
                SaveKeys();
                using(var file=new FileStream(Installer,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    Require(HubRelease.Hash(file)==info[4]&&FileVersionInfo.GetVersionInfo(Installer).ProductVersion.Trim()==newVersion);
                    bool first;
                    gate=new EventWaitHandle(false,EventResetMode.ManualReset,InstalledHub.LockName,out first);
                    Require(first);
                    Console.WriteLine("ready");Console.Out.Flush();
                    if(Console.ReadLine()!="apply")return 0;
                    committed=true;
                    if(!desktop.WaitForExit(45000)||!service.WaitForExit(15000)){
                        // Too late to install. Nothing was changed, so let go of the start lock and bring Hub back.
                        Report("shutdown-unconfirmed");
                        gate.Dispose();gate=null;
                        bool ended=false;
                        ComeBack(()=>ended=desktop.WaitForExit(600000)&&service.WaitForExit(600000),OtherInstance,()=>{
                            using(Restart())restarting=true;
                        });
                        // The window is gone but its program is not. Without Hub this is the only way to say so.
                        if(!ended)MessageBoxW(IntPtr.Zero,"NovaHub 沒有更新到 "+newVersion+"：舊的程式一直沒有結束，所以也沒有自動重新開啟。\n"+
                            "請重新開機，或在工作管理員結束 NovaHub 後再開啟。你的訊息和設定沒有變更。\n\nNovaHub was not updated to "+newVersion+
                            " because the old program did not close, so Hub was not reopened. Restart the computer, or end NovaHub in Task Manager "+
                            "and open it again. Your messages and settings were not changed.","NovaHub",0x30);
                        return 4;
                    }
                    if((asked||File.Exists(InstalledHub.Flag))&&InstalledHub.Registered(app)==oldVersion){
                        File.WriteAllText(Blocked,newVersion);
                        SaveFiles(app,Backup);
                        changed=true;
                        if(!Apply()){
                            Restore();changed=false;
                        }
                    }
                }
            }
            gate.Dispose();gate=null;
            using(var next=Restart()){
                restarting=true;
                if(!changed){Report("restored");return 2;}
                if(Ready(next)){
                    Report("installed");
                    // Only our own snapshot in this unique run directory.
                    try{File.Delete(Blocked);Directory.Delete(Backup,true);File.Delete(Installer);}catch(IOException){}catch(UnauthorizedAccessException){}
                    return 0;
                }
                if(!next.HasExited){Report("startup-unconfirmed");return 3;}
            }
            // A process still running must never be stopped or overwritten.
            if(!OtherInstance()){
                bool free;
                gate=new EventWaitHandle(false,EventResetMode.ManualReset,InstalledHub.LockName,out free);
                restarting=false;Restore();changed=false;
                gate.Dispose();gate=null;
                using(Restart())restarting=true;
                Report("restored");
            }else Report("startup-unconfirmed");
            return 3;
        }catch(Exception){
            if(committed){
                Report("failed");
                try{
                    if(!restarting&&!OtherInstance()){
                        if(changed)Restore();
                        if(gate!=null){gate.Dispose();gate=null;}
                        using(Restart()){}Report("restored");
                    }
                }catch(Exception){
                    // A mix of two versions must not be started. Without Hub this window is the only way to say so.
                    Report("recovery-needed");
                    if(gate!=null){gate.Dispose();gate=null;}
                    MessageBoxW(IntPtr.Zero,"NovaHub 更新到 "+newVersion+" 沒有完成，程式可能沒有完全還原，所以沒有重新啟動。\n"+
                        "請重新執行 NovaHub 安裝檔。你的訊息和設定沒有變更。\n\nThe update to "+newVersion+" did not finish and the previous version may not be "+
                        "fully restored, so Hub was not started. Run the NovaHub installer again. Your messages and settings were not changed.",
                        "NovaHub",0x30);
                }
            }
            return 1;
        }finally{if(gate!=null)gate.Dispose();}
    }
    static bool OtherInstance(){
        foreach(var p in Process.GetProcessesByName("AgentHub")){
            using(p)if(!p.HasExited&&String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))return true;
        }
        return false;
    }
}
