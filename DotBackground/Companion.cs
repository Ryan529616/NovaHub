using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed partial class DotBackground {
#if DUET
    const string Agent="Duet", Origin="https://claude.ai", Home=Origin+"/duet";
#elif MUSE
    const string Agent="Muse", Origin="https://muse.ai", Home=Origin+"/";
#endif
    string selected, selectionProof;
#if !FIXTURE
    static bool pairMain;
#endif
    static bool CompanionUrl(Uri u,bool interactive){
        if(u.GetLeftPart(UriPartial.Authority)==Origin)return true;
        if(!interactive)return false;
        if(u.Host=="accounts.google.com"||u.Host=="appleid.apple.com"||u.Host=="account.apple.com"||
            u.Host=="login.microsoftonline.com"||u.Host=="login.live.com")return true;
#if DUET
        return u.Host=="console.anthropic.com"||u.Host=="auth.anthropic.com"||u.Host=="platform.claude.com";
#else
        return u.Host=="auth.muse.ai"||u.Host=="www.muse.ai"||u.Host=="auth.meta.com"||u.Host=="accountscenter.meta.com"||
            u.Host=="www.meta.com"||u.Host=="accountscenter.facebook.com"||u.Host=="www.facebook.com"||
            u.Host=="www.instagram.com"||u.Host=="accountscenter.instagram.com";
#endif
    }
    static bool PrivateRoute(string url){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.GetLeftPart(UriPartial.Authority)!=Origin||
            u.UserInfo!=""||u.Query!=""||u.Fragment!="")return false;
#if DUET
        return Regex.IsMatch(u.AbsolutePath,@"^/(messages|duet)/?$");
#else
        return Regex.IsMatch(u.AbsolutePath,@"^/(?:[a-zA-Z0-9_-]{1,100}/){0,4}[a-zA-Z0-9_-]{0,100}$") &&
            !Regex.IsMatch(u.AbsolutePath,@"(?i)/(login|auth|sign.?in|oauth|verify|callback|settings|share|invite|explore|feed)(/|$)");
#endif
    }
    string Target(){
        string file=Path.Combine(Data,"conversation.txt");
        string[] lines=File.Exists(file)?File.ReadAllLines(file):new string[0];
        selected=lines.Length>0?lines[0]:null;
        selectionProof=lines.Length==2&&Regex.IsMatch(lines[1],"^[0-9a-f]{64}$")?lines[1]:null;
        if(selected==null)return Home;
        if(!PrivateRoute(selected))throw new InvalidDataException();
        return selected;
    }
    bool BoundPage(string url){
#if FIXTURE
        return url==Home;
#else
        if(pairMain)return MainPage(url);
        return url==selected&&PrivateRoute(url);
#endif
    }
    static bool MainPage(string url){
#if DUET
        return PrivateRoute(url);
#else
        return url==Home;
#endif
    }
    // Explicit local commissioning only. Never change an existing selection,
    // accept a channel/deep link or give this process a send command.
    async System.Threading.Tasks.Task PairMain(){
        string file=Path.Combine(Data,"conversation.txt");
        if(File.Exists(file)){Emit(new {state="already_selected"});return;}
        LoadScripts();
        string previous=null,priorPage=null,state="loading";
        for(int i=0;i<32;i++){
            await System.Threading.Tasks.Task.Delay(1000);
            if(!HiddenHost())break;
            var result=await Execute("{\"op\":\"probe\"}") as System.Collections.Generic.Dictionary<string,object>;
            if(result==null||!result.ContainsKey("state")){previous=null;continue;}
            state=result["state"] as string;
            if(state!="ready"||!result.ContainsKey("main")||!object.Equals(result["main"],true)
                ||!MainPage(web.Source)){previous=null;continue;}
            string proof=result["last"] as string, page=result["page"] as string;
            if(proof==null||!Regex.IsMatch(proof,"^[0-9a-f]{64}$")||page==null)break;
            if(previous==proof&&priorPage==page){
                using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,Utf8)){writer.WriteLine(web.Source);writer.WriteLine(proof);}
                Emit(new {state="selected",agent=Agent,hidden=HiddenHost()});return;
            }
            previous=proof;priorPage=page;
        }
        Emit(new {state="not_selected",reason=state});
    }
    // The icon the site gives its own app, kept as this agent's picture. It is read from the page that is open anyway,
    // at most once a month, and nothing waits for it. Without one the drawn face stays.
    bool pictured;
    async void SavePicture(){
        string file=Path.Combine(Data,"picture.png");
        try{
            if(pictured||File.Exists(file)&&File.GetLastWriteTimeUtc(file)>DateTime.UtcNow.AddDays(-30))return;
            int nav=generation;
            await System.Threading.Tasks.Task.Delay(3000);
            if(pictured||IsDisposed||failed||nav!=generation||!PrivateRoute(web.Source))return;
            pictured=true;
            dynamic tree=await Cdp("Page.getFrameTree",new {});
            string frame=tree["frameTree"]["frame"]["id"];
            foreach(string url in await PictureUrls()){
                Uri u;
                if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https")continue;
                using(var picture=Square(await Fetch(frame,url))){
                    if(picture==null)continue;
                    picture.Save(file+".new",System.Drawing.Imaging.ImageFormat.Png);
                    if(File.Exists(file))File.Delete(file);
                    File.Move(file+".new",file);
                    return;
                }
            }
        }catch(Exception){}
    }
    async System.Threading.Tasks.Task<System.Collections.Generic.List<string>> PictureUrls(){
        var found=new System.Collections.Generic.List<Tuple<int,string>>();
        try{
            dynamic manifest=await Cdp("Page.getAppManifest",new {});
            string address=manifest["url"];
            if(!String.IsNullOrEmpty(address)&&manifest.ContainsKey("data")){
                dynamic content=Json.DeserializeObject((string)manifest["data"]);
                foreach(dynamic icon in content["icons"]){
                    if(icon.ContainsKey("purpose")&&!((string)icon["purpose"]).Contains("any"))continue;
                    found.Add(Tuple.Create(1000+Side(icon.ContainsKey("sizes")?(string)icon["sizes"]:""),new Uri(new Uri(address),(string)icon["src"]).AbsoluteUri));
                }
            }
        }catch(Exception){}
        // Without an app manifest, use the largest icon the page names for the home screen or its tab.
        dynamic links=await Cdp("Runtime.evaluate",new {returnByValue=true,expression=
            "[...document.querySelectorAll('link[rel~=icon],link[rel=apple-touch-icon]')].map(e=>[e.getAttribute('sizes')||'',e.href])"});
        foreach(dynamic link in links["result"]["value"])found.Add(Tuple.Create(Side((string)link[0]),(string)link[1]));
        found.Sort((a,b)=>b.Item1.CompareTo(a.Item1));
        return found.ConvertAll(x=>x.Item2);
    }
    static int Side(string sizes){
        int best=0;
        foreach(Match m in Regex.Matches(sizes,@"(\d{1,4})x\d{1,4}"))best=Math.Max(best,Int32.Parse(m.Groups[1].Value));
        return best>512?1:best;
    }
    async System.Threading.Tasks.Task<byte[]> Fetch(string frame,string url){
        dynamic answer=await Cdp("Network.loadNetworkResource",new {frameId=frame,url,options=new {disableCache=false,includeCredentials=false}});
        if(!object.Equals(answer["resource"]["success"],true))return null;
        string stream=answer["resource"]["stream"];
        using(var all=new MemoryStream()){
            bool end=false;
            while(!end&&all.Length<1<<21){
                dynamic part=await Cdp("IO.read",new {handle=stream});
                string data=part["data"];
                byte[] bytes=part.ContainsKey("base64Encoded")&&object.Equals(part["base64Encoded"],true)?Convert.FromBase64String(data):Utf8.GetBytes(data);
                all.Write(bytes,0,bytes.Length);
                end=object.Equals(part["eof"],true);
            }
            await Cdp("IO.close",new {handle=stream});
            return end?all.ToArray():null;
        }
    }
    // An .ico file holds one picture per size. The larger ones are complete PNG files, which .NET's own Icon cannot always read.
    static byte[] LargestPng(byte[] ico){
        int best=0,at=0,size=0;
        for(int i=0;i<BitConverter.ToUInt16(ico,4);i++){
            int entry=6+16*i,side=ico[entry]==0?256:ico[entry],length=BitConverter.ToInt32(ico,entry+8),start=BitConverter.ToInt32(ico,entry+12);
            if(side>best&&BitConverter.ToUInt32(ico,start)==0x474E5089){best=side;at=start;size=length;}
        }
        var png=new byte[size];Array.Copy(ico,at,png,0,size);return png;
    }
    static System.Drawing.Bitmap Square(byte[] data){
        if(data==null||data.Length<100)return null;
        try{
            if(data[0]==0&&data[1]==0&&data[2]==1&&data[3]==0)data=LargestPng(data);
            using(var stream=new MemoryStream(data))
            using(var image=new System.Drawing.Bitmap(stream)){
                if(image.Width!=image.Height||image.Width<48)return null;
                var result=new System.Drawing.Bitmap(256,256);
                using(var g=System.Drawing.Graphics.FromImage(result)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    // The chat list shows a circle. A bare mark gets a white ground and some room, the way its own app shows it.
                    int room=image.GetPixel(0,0).A<16&&image.GetPixel(image.Width-1,image.Height-1).A<16?40:0;
                    if(room>0)g.Clear(System.Drawing.Color.White);
                    g.DrawImage(image,room,room,256-2*room,256-2*room);
                }
                return result;
            }
        }catch(Exception){return null;}
    }
    void ShowLocation(){
        banner.Text=new Uri(web.Source).Host+"   ·   請登入 "+Agent+"，打開你平常用的私人對話，再按右邊的按鈕。";
    }
    void PairControls(){
        banner.Text="請登入 "+Agent+"，打開你平常用的私人對話，再按右邊的按鈕。";
        var go=new Button{Text="回到 "+Agent,Dock=DockStyle.Left,Width=112};
        go.Click+=delegate{if(web!=null)web.Navigate(Home);};
        var done=new Button{Text="用這個對話連接",Dock=DockStyle.Right,Width=164};
        done.Click+=async delegate{
            if(web==null||!PrivateRoute(web.Source)){
                banner.Text="現在停在登入、設定或分享頁。請先回到你和 "+Agent+" 的對話。";return;
            }
            var here=web.Source;
            done.Enabled=false;
            try {
                selected=here;
                var result=await Execute("{\"op\":\"bind\"}") as System.Collections.Generic.Dictionary<string,object>;
                if(web.Source!=here||result==null||!result.ContainsKey("proof")||
                    !Regex.IsMatch(result["proof"] as string??"", "^[0-9a-f]{64}$")){
                    banner.Text="還讀不到這個對話。請等它載入完成、關掉彈出視窗，再按一次。";return;
                }
                File.WriteAllLines(Path.Combine(Data,"conversation.txt"),new[]{here,(string)result["proof"]},Utf8);
                paired=true;Close();
            }catch(Exception){banner.Text="還讀不到這個對話，請等網頁載入完成再按一次。";}
            finally{if(!IsDisposed)done.Enabled=true;}
        };
        banner.Controls.Add(go);banner.Controls.Add(done);
    }
}
