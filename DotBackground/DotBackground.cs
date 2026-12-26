// Interactive sign-in is a separate, user-started process. The worker has no
// visible window, no listening port, and receives jobs only over inherited pipes.
using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class DotBackground : Form {
#if !(DUET || MUSE)
    const string Home = "https://chatgpt.com/dots";
    const string Agent = "Dot";
    const string Origin = "https://chatgpt.com";
    static readonly Regex Conversation = new Regex(@"^https://chatgpt\.com/dots/[a-f0-9-]+~[a-f0-9-]+$");
#endif
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    // The service hands its folder over. A program started by hand uses the same default.
    static readonly string Data = Path.Combine(HubHome(),"agents",Agent);
    static string HubHome(){
        string set=Environment.GetEnvironmentVariable("AGENT_HUB_HOME");
        return Path.GetFullPath(String.IsNullOrEmpty(set)?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentHub"):set);
    }
    bool paired; // the owner left the sign-in window on their own private conversation
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    readonly bool login;
    readonly Label banner = new Label();
    CoreWebView2Controller controller;
    CoreWebView2 web;
    int world, generation;
    bool failed;
    string navigation="starting";
    string scripts;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static StreamWriter output;
    static void Emit(object value) { output.WriteLine(Json.Serialize(value)); }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    bool HiddenHost(){return !login&&!Visible&&!IsWindowVisible(Handle)&&GetForegroundWindow()!=Handle;}
    DotBackground(bool interactive) {
        login=interactive;
        ClientSize=new Size(1152,780);
        Text="Agent Hub · 登入 "+Agent;
        ShowInTaskbar=login;
        if(login) {
            banner.Height=50;banner.Dock=DockStyle.Top;banner.TextAlign=ContentAlignment.MiddleCenter;
#if DUET || MUSE
            PairControls();
#else
            banner.Text="請登入 ChatGPT，打開你和 Dot 的私人對話，再關掉這個視窗。";
            FormClosing+=delegate{paired=web!=null&&Conversation.IsMatch(web.Source);};
            var go=new Button {Text="前往 Dot",Dock=DockStyle.Right,Width=100};
            go.Click+=delegate {if(web!=null)web.Navigate(Home);};
            banner.Controls.Add(go);
#endif
            Controls.Add(banner);
        }
        Resize+=delegate { ResizeView(); };
    }
    void ResizeView() {
        int y=login?banner.Height:0;
        if(controller!=null)controller.Bounds=new Rectangle(0,y,ClientSize.Width,Math.Max(1,ClientSize.Height-y));
    }
    static bool SafeUrl(string url,bool interactive) {
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!="")return false;
#if DUET || MUSE
        return CompanionUrl(u,interactive);
#else
        if(u.Host=="chatgpt.com")return interactive||u.AbsolutePath=="/dots"||u.AbsolutePath.StartsWith("/dots/");
        return interactive&&(u.Host=="auth.openai.com"||u.Host=="auth0.openai.com"||
            u.Host=="accounts.google.com"||u.Host=="login.live.com"||u.Host=="login.microsoftonline.com"||
            u.Host=="appleid.apple.com"||u.Host=="account.apple.com");
#endif
    }
    async Task StartView() {
        string profile=Path.Combine(Data,"Profile");
#if FIXTURE
        profile=Path.Combine(Path.GetTempPath(),"AgentHub-"+Agent+"Fixture-"+Guid.NewGuid().ToString("N"));
#endif
        var env=await CoreWebView2Environment.CreateAsync(null,profile);
        controller=await env.CreateCoreWebView2ControllerAsync(Handle);
        controller.IsVisible=login;
#if DUET || MUSE
        // Both sites defer rendering or history refresh until the child is painting.
        // The parent Win32 window stays hidden throughout the worker lifetime.
        if(HiddenHost())controller.IsVisible=true;
#endif
        ResizeView();
        web=controller.CoreWebView2;
        web.Settings.AreHostObjectsAllowed=false;
        web.Settings.IsWebMessageEnabled=false;
        web.Settings.AreDefaultScriptDialogsEnabled=false;
        web.Settings.AreDevToolsEnabled=false;
        web.Settings.AreDefaultContextMenusEnabled=false;
        web.Settings.IsPasswordAutosaveEnabled=false;
        web.Settings.IsGeneralAutofillEnabled=false;
        web.IsMuted=true;
        web.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        web.NewWindowRequested+=(s,e)=>{
            e.Handled=true;
#if DUET || MUSE
            if(login&&e.IsUserInitiated&&SafeUrl(e.Uri,true))web.Navigate(e.Uri);
#endif
        };
        web.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;};
        web.DownloadStarting+=(s,e)=>{e.Cancel=true;};
        web.ProcessFailed+=(s,e)=>{failed=true;};
        web.NavigationStarting+=(s,e)=>{
            generation++;world=0;
            navigation="opening";
            if(!SafeUrl(e.Uri,login)){
                e.Cancel=true;
                navigation=SafeUrl(e.Uri,true)?"sign-in":"restricted";
#if DUET || MUSE
                Uri target;
                if(Uri.TryCreate(e.Uri,UriKind.Absolute,out target))navigation+=":"+target.Scheme+"//"+target.IdnHost;
#endif
                if(login)banner.Text="已停止未允許的導向。請改用其他登入方式。";
            }
        };
        web.NavigationCompleted+=(s,e)=>{
            if(navigation=="opening")navigation=e.IsSuccess?"loaded":e.WebErrorStatus.ToString();
#if (DUET || MUSE) && !FIXTURE
            if(e.IsSuccess)SavePicture();
#endif
        };
        web.SourceChanged+=(s,e)=>{
#if DUET || MUSE
            if(login&&SafeUrl(web.Source,true))ShowLocation();
#else
            if(login&&SafeUrl(web.Source,true))
                banner.Text=new Uri(web.Source).Host+"    ·    "+(Conversation.IsMatch(web.Source)?
                    "如果這是你和 Dot 的私人對話，關掉這個視窗就會連上。":
                    "請登入 ChatGPT，打開你和 Dot 的私人對話，再關掉這個視窗。");
#endif
        };
#if FIXTURE
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        web.WebResourceRequested+=(s,e)=>{
            var doc=File.ReadAllBytes(Path.Combine(Root,Agent=="Dot"?"fixture.html":"CompanionFixture.html"));
            e.Response=env.CreateWebResourceResponse(new MemoryStream(doc),200,"OK","Content-Type: text/html; charset=utf-8");
        };
        web.Navigate(Agent=="Dot"?Home+"/ab12~cd34":Home);
#else
#if DUET || MUSE
        web.Navigate(login?Home:Target());
#else
        web.Navigate(Home);
#endif
#endif
    }
    async Task<dynamic> Cdp(string method,object args) {
        return Json.DeserializeObject(await web.CallDevToolsProtocolMethodAsync(method,Json.Serialize(args)));
    }
    async Task<object> Evaluate(string expression,int context) {
        dynamic result=await Cdp("Runtime.evaluate",new { expression,contextId=context,awaitPromise=true,returnByValue=true });
        if(result.ContainsKey("exceptionDetails"))throw new InvalidOperationException();
        return result["result"]["value"];
    }
    async Task<object> Execute(string line) {
        if(failed||(!login&&!HiddenHost()))return new {state="fault"};
#if !(DUET || MUSE)
        if(!login&&controller.IsVisible)return new {state="fault"};
#endif
        var command=Json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(line);
        string op=(string)command["op"];
        if(login){
            if(op!="bind"||!Visible||!controller.IsVisible)return new {error="changed"};
            LoadScripts();
        }else if(op!="probe"&&op!="prepare"&&op!="click"&&op!="read")return new {error="changed"};
#if (DUET || MUSE) && !FIXTURE
        if(!pairMain&&(selected==null||(!login&&selectionProof==null)))return new {state="unpaired"};
        if(pairMain&&op!="probe")return new {error="changed"};
#endif
#if DUET || MUSE
        if(!BoundPage(web.Source)){
#else
        if(!Conversation.IsMatch(web.Source)){
#endif
            if(op!="probe")return new {error="changed"};
            bool verify=Regex.IsMatch(web.DocumentTitle??"", "請稍候|请稍候|Just a moment|Checking your browser|Verify you are",RegexOptions.IgnoreCase);
            return new {state=verify?"verification":navigation.StartsWith("sign-in")||web.Source.StartsWith("https://")?"login":"loading",reason=navigation};
        }
        int nav=generation;
        if(world==0){
            if(op!="probe"&&op!="bind")return new {error="changed"};
            dynamic tree=await Cdp("Page.getFrameTree",new {});
            string frame=tree["frameTree"]["frame"]["id"];
            dynamic response=await Cdp("Page.createIsolatedWorld",new {frameId=frame,worldName="AgentHubPrivate"+Agent});
            int ctx=response["executionContextId"];
            string installed=(string)await Evaluate("(()=>{if(location.origin!=="+Json.Serialize(Origin)+"||window!==window.top)return 'stop';if(!globalThis.agentHubHandle){globalThis.agentHubPrivateWorld=true;globalThis.agentHubHiddenHost="+(HiddenHost()?"true":"false")+";\n"+scripts+"\n}return typeof agentHubHandle})()",ctx);
            if(nav!=generation||installed!="function")return new {state="loading"};
            world=ctx;
        }
        // Pass a data argument, never interpolate message text into JavaScript.
        if(!login&&!HiddenHost())return new {error="changed"};
        dynamic reply=await Cdp("Runtime.callFunctionOn",new {
            functionDeclaration="function(job){return globalThis.agentHubHandle(job)}",
            executionContextId=world,arguments=new[]{new {value=command}},awaitPromise=true,returnByValue=true});
        if(nav!=generation||reply.ContainsKey("exceptionDetails"))return new {error="changed"};
#if MUSE
        // Insert only into this hidden, pinned WebView after its isolated script
        // verified the empty active composer. No OS keyboard, Enter or clipboard.
        if(op=="prepare" && reply["result"]["value"].ContainsKey("insert") &&
            Object.Equals(reply["result"]["value"]["insert"],true)){
            if(!HiddenHost()||!BoundPage(web.Source)||nav!=generation)return new {error="changed"};
            await Cdp("Input.insertText",new {text=(string)command["text"]});
            if(!HiddenHost()||!BoundPage(web.Source)||nav!=generation)return new {error="changed"};
            command["op"]="verifyInsert";
            reply=await Cdp("Runtime.callFunctionOn",new {
                functionDeclaration="function(job){return globalThis.agentHubHandle(job)}",
                executionContextId=world,arguments=new[]{new {value=command}},awaitPromise=true,returnByValue=true});
            if(nav!=generation||reply.ContainsKey("exceptionDetails"))return new {error="changed"};
        }
#endif
#if DUET || MUSE
        if(op=="probe")reply["result"]["value"]["selection"]=selectionProof;
#endif
        if(!login&&!HiddenHost())return new {error="changed"};
        return reply["result"]["value"];
    }
    void LoadScripts() {
        string dir=Path.Combine(Root,"..","DotBridge");
        scripts=File.ReadAllText(Path.Combine(dir,"turn.js"))+"\n;\n"+File.ReadAllText(Path.Combine(dir,Agent=="Dot"?"dot.js":"companion.js"));
    }
    async Task RunWorker() {
        LoadScripts();
        using(var input=new StreamReader(Console.OpenStandardInput(),Utf8)){
            while(true) {
                string line=await Task.Run(()=>input.ReadLine());
                if(line==null||line.Length>200000)return;
                object result;
                try {result=await Execute(line);}
                catch (Exception ex) {
                    world=0;
                    result=new {state="fault",reason=ex.GetType().Name};
                }
                Emit(result);
            }
        }
    }
    async void Begin(object sender,EventArgs args) {
        Application.Idle-=Begin;
        try {
            await StartView();
            if(login)return;
#if (DUET || MUSE) && !FIXTURE
            if(pairMain){await PairMain();Application.ExitThread();return;}
#endif
            await RunWorker();
        } catch(Exception ex) {
            if(login){ banner.Text="無法啟動 WebView2 · "+ex.GetType().Name;return; }
            try{Emit(new {state="fault",reason=ex.GetType().Name});}catch{}
        }
        Application.ExitThread();
    }
    [STAThread] static int Main(string[] args) {
        bool login=args.Length==0;
#if (DUET || MUSE) && !FIXTURE
        pairMain=args.Length==1&&args[0]=="--pair-main";
        if(!login&&!pairMain&&(args.Length!=1||args[0]!="--worker"))return 2;
#else
        if(!login&&(args.Length!=1||args[0]!="--worker"))return 2;
#endif
#if FIXTURE
        if(login)return 2;
        string key=@"Local\AgentHubFixture:"+Data.Replace('\\','/').ToLowerInvariant();
#else
        string key=@"Local\AgentHub:"+Data.Replace('\\','/').ToLowerInvariant();
#endif
        if(!login)output=new StreamWriter(Console.OpenStandardOutput(),Utf8){AutoFlush=true};
        bool first;
        using(var mutex=new Mutex(true,key,out first)){
            if(!first){
                if(!login)Emit(new {state="occupied"});
                else MessageBox.Show("Agent Hub 正在使用 "+Agent+"。請先在 Agent Hub 中斷連接，再重新登入。","Agent Hub");
                return 3;
            }
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using(var form=new DotBackground(login)){
                var handle=form.Handle;
                Application.Idle+=form.Begin;
                try{if(login)Application.Run(form);else Application.Run();}
                finally{if(form.controller!=null)form.controller.Close();}
                return login&&!form.paired?4:0;
            }
        }
    }
}
