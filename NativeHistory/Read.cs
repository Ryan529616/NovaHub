using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed class HistoryReader : Form {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=16777216};
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static string agent,origin;
    static StreamWriter output;
    CoreWebView2Controller controller;
    CoreWebView2 view;
    int blocked,served;
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    void CheckHidden(){
        if(Visible||IsWindowVisible(Handle)||GetForegroundWindow()==Handle)throw new InvalidOperationException();
    }
    async Task<dynamic> Cdp(string method,object args){
        return Json.DeserializeObject(await view.CallDevToolsProtocolMethodAsync(method,Json.Serialize(args)));
    }
    static string Data(){
        string set=Environment.GetEnvironmentVariable("AGENT_HUB_HOME");
        return Path.Combine(Path.GetFullPath(String.IsNullOrEmpty(set)?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentHub"):set),"agents",agent);
    }
    async Task<object> Read(){
        string profile=Path.Combine(Data(),"Profile");
        if(!Directory.Exists(profile))return new{state="no_profile"};
        var options=new CoreWebView2EnvironmentOptions();
        options.AdditionalBrowserArguments="--disable-background-networking --proxy-server=127.0.0.1:0";
        var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
        controller=await env.CreateCoreWebView2ControllerAsync(Handle);
        controller.IsVisible=false;
        view=controller.CoreWebView2;
        view.Settings.AreHostObjectsAllowed=false;
        view.Settings.IsWebMessageEnabled=false;
        view.Settings.AreDefaultScriptDialogsEnabled=false;
        view.Settings.AreDevToolsEnabled=false;
        view.IsMuted=true;
        view.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        view.NewWindowRequested+=(s,e)=>{e.Handled=true;};
        view.DownloadStarting+=(s,e)=>{e.Cancel=true;};
        view.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;};
        string shell=origin+"/__agent_hub_offline__";
        view.NavigationStarting+=(s,e)=>{if(e.Uri!=shell)e.Cancel=true;};
        view.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        view.WebResourceRequested+=(s,e)=>{
            bool local=e.Request.Uri==shell&&e.Request.Method=="GET"&&e.ResourceContext==CoreWebView2WebResourceContext.Document;
            if(local)served++;else blocked++;
            e.Response=env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(local?"<!doctype html><title>Offline</title>":"")),
                local?200:403,local?"OK":"Blocked","Content-Type: text/html\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; connect-src 'none'");
        };
        await Cdp("Network.enable",new {});
        await Cdp("Network.setBypassServiceWorker",new{bypass=true});
        await Cdp("Network.emulateNetworkConditions",new{offline=true,latency=0,downloadThroughput=0,uploadThroughput=0});
        var done=new TaskCompletionSource<bool>();
        view.NavigationCompleted+=(s,e)=>done.TrySetResult(e.IsSuccess);
        CheckHidden();
        view.Navigate(shell);
        if(await Task.WhenAny(done.Task,Task.Delay(5000))!=done.Task||!done.Task.Result||served!=1||view.Source!=shell)
            return new{state="offline_failed",served,blocked};
        dynamic tree=await Cdp("Page.getFrameTree",new {});
        string frame=tree["frameTree"]["frame"]["id"];
        dynamic world=await Cdp("Page.createIsolatedWorld",new{frameId=frame,worldName="HubHistory"});
        int ctx=world["executionContextId"];
        string script=File.ReadAllText(Path.Combine(Root,"offline.js"));
        CheckHidden();
        dynamic result=await Cdp("Runtime.evaluate",new{expression="(async()=>{if(location.href!=="+Json.Serialize(shell)+"||document.title!=='Offline'||!document.hidden||navigator.onLine)throw Error('offline guard');\n"+script+"\n})()",contextId=ctx,awaitPromise=true,returnByValue=true});
        CheckHidden();
        if(result.ContainsKey("exceptionDetails"))return new{state="reader_failed",served,blocked};
        return new{state="offline",served,blocked,hidden=true,data=result["result"]["value"]};
    }
    async void Run(object sender,EventArgs e){
        Application.Idle-=Run;
        try{output.WriteLine(Json.Serialize(await Read()));}
        catch(Exception ex){output.WriteLine(Json.Serialize(new{state="failed",reason=ex.GetType().Name}));}
        Application.ExitThread();
    }
    [STAThread] static int Main(string[] args){
        bool desktop=args.Length==2&&args[0]=="Muse"&&args[1]=="--desktop";
        bool snapshot=args.Length==2&&args[0]=="Muse"&&args[1]=="--snapshot";
        if(args.Length!=1&&!desktop&&!snapshot)return 2;
        agent=args[0];
        switch(agent){
            case "Dot":origin="https://chatgpt.com";break;
            case "Duet":origin="https://claude.ai";break;
            case "Muse":origin="https://muse.ai";break;
            default:return 2;
        }
        output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        if(snapshot){
            output.WriteLine(Json.Serialize(MuseTranscript.Read()));
            return 0;
        }
        if(desktop||agent!="Muse"){
            try{output.WriteLine(Json.Serialize(ScreenReader.Scan(agent)));}
            catch(Exception e){output.WriteLine(Json.Serialize(new{state=e.GetType().Name}));}
            return 0;
        }
        bool first;
        using(var guard=new Mutex(true,@"Local\AgentHub:"+Data().Replace('\\','/').ToLowerInvariant(),out first)){
            if(!first){output.WriteLine("{\"state\":\"busy\"}");return 0;}
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using(var form=new HistoryReader()){
                form.ShowInTaskbar=false;
                var handle=form.Handle;
                Application.Idle+=form.Run;
                try{Application.Run();}finally{if(form.controller!=null)form.controller.Close();}
            }
        }
        return 0;
    }
}
