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
    static readonly string[] Areas={"HubDesktop","DotBackground","DotBridge","NativeHistory","LineReader","runtime","licenses","dist","guest-dist","community"};
    static string app,exe,oldVersion,newVersion;
    static string[] tasks;
    static string language;
    static readonly Dictionary<string,object> oldKeys=new Dictionary<string,object>();
    static readonly Dictionary<string,RegistryValueKind> kinds=new Dictionary<string,RegistryValueKind>();
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static void Report(string state){
        try{File.WriteAllText(Path.Combine(InstalledHub.Folder,"last-install.json"),
            new JavaScriptSerializer().Serialize(new {from=oldVersion,to=newVersion,state,at=DateTime.UtcNow.ToString("o")}));}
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
            string name="Agent Hub.lnk";
#endif
            if(File.Exists(Path.Combine(Environment.GetFolderPath(folder),name)))selected.Add(id);
        }
        tasks=selected.ToArray();
    }
    static void CopyTree(string src,string dest){
        InstalledHub.Regular(src);
        Directory.CreateDirectory(dest);InstalledHub.Regular(dest);
        foreach(var file in Directory.GetFiles(src)){
            InstalledHub.Regular(file);
            string target=Path.Combine(dest,Path.GetFileName(file));
            if(File.Exists(target))InstalledHub.Regular(target);
            File.Copy(file,target,true);
        }
        foreach(var dir in Directory.GetDirectories(src))CopyTree(dir,Path.Combine(dest,Path.GetFileName(dir)));
    }
    static void SaveProgram(){
        Directory.CreateDirectory(Backup);InstalledHub.Regular(Backup);
        // Deliberately exclude the user's profile, cache, accounts and database.
        foreach(string name in Areas)CopyTree(Path.Combine(app,name),Path.Combine(Backup,name));
        foreach(string f in Directory.GetFiles(app)){
            string name=Path.GetFileName(f);
            if(!name.EndsWith(".py",StringComparison.OrdinalIgnoreCase)&&name!="LICENSE.txt"&&
                !System.Text.RegularExpressions.Regex.IsMatch(name,@"^unins[0-9]{3}\.(exe|dat|msg)$"))continue;
            InstalledHub.Regular(f);File.Copy(f,Path.Combine(Backup,name));
        }
        Require(File.Exists(Path.Combine(Backup,"HubDesktop","AgentHub.exe"))&&File.Exists(Path.Combine(Backup,"server.py")));
    }
    static void Restore(){
        CopyTree(Backup,app);
        using(var key=Registry.CurrentUser.CreateSubKey(InstalledHub.Key)){
            foreach(var item in oldKeys)key.SetValue(item.Key,item.Value,kinds[item.Key]);
        }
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
        return Process.Start(new ProcessStartInfo(exe,"--background"){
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
            Require(info.Length==5&&File.Exists(InstalledHub.Flag));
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
                        Report("shutdown-unconfirmed");return 4;
                    }
                    if(File.Exists(InstalledHub.Flag)&&InstalledHub.Registered(app)==oldVersion){
                        File.WriteAllText(Blocked,newVersion);
                        SaveProgram();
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
                    Report("installed");File.Delete(Blocked);
                    // Only our own snapshot in this unique run directory.
                    try{Directory.Delete(Backup,true);File.Delete(Installer);}catch(IOException){}catch(UnauthorizedAccessException){}
                    return 0;
                }
                if(!next.HasExited){Report("startup-unconfirmed");return 3;}
            }
            // A process still running must never be stopped or overwritten.
            if(!OtherInstance()){
                Restore();using(Restart()){}Report("restored");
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
                }catch(Exception){Report("recovery-needed");}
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
