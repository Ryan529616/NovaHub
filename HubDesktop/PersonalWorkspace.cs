using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class PersonalWeb {
    internal sealed class SiteInfo {
        public string site {get;set;}
        public string home {get;set;}
        public string name {get;set;}
        public string icon {get;set;}
        public string accountFor {get;set;}
    }
    internal sealed class Catalog {
        public string[] sites {get;set;}
        public SiteInfo[] custom {get;set;}
    }
    internal static bool ValidKey(string key){
        return key!=null&&(Sites.Contains(key)||Regex.IsMatch(key,@"\Asite-[0-9a-f]{16}\z"));
    }
    readonly Dictionary<string,SiteInfo> custom=new Dictionary<string,SiteInfo>();
    readonly ComboBox switcher=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat};
    readonly Panel grip=new Panel{Dock=DockStyle.Left,Width=6,Cursor=Cursors.VSplit,BackColor=Color.FromArgb(70,76,100)};
    readonly Panel returnBox=new Panel{Dock=DockStyle.Bottom,Height=86,Visible=false};
    readonly TextBox returnDraft=new TextBox{Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=4000};
    Button selectText;
    double ratio;
    bool dragging,painting;
    internal Action<string,string,string> selected;
    internal Action changed;
    internal Dictionary<string,string> Unread {get{return pages.Where(k=>k.Value.count!=null).ToDictionary(k=>k.Key,k=>k.Value.count);}}
    internal SiteInfo[] ExtraSites {get{return custom.Values.ToArray();}}
    string HomeOf(string key){return custom.ContainsKey(key)?custom[key].home:Address(key);}
    string LabelOf(string key){return custom.ContainsKey(key)?custom[key].name:key=="discord"?"Discord":"Telegram";}
    bool PageAllowed(string key,string value){
        if(!custom.ContainsKey(key))return Allowed(key,value);
        Uri u;
        return Uri.TryCreate(value,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.Port==443&&u.UserInfo==""&&
               u.IdnHost==new Uri(HomeOf(key)).IdnHost;
    }
    internal void ApplyCatalog(Catalog info){
        var next=new Dictionary<string,SiteInfo>();
        foreach(var item in info.custom??new SiteInfo[0]){
            Uri u;
            if(item==null||!ValidKey(item.site)||Sites.Contains(item.site)||!info.sites.Contains(item.site)||
               String.IsNullOrWhiteSpace(item.name)||item.name.Length>60||!Uri.TryCreate(item.home,UriKind.Absolute,out u)||
               u.Scheme!="https"||u.Port!=443||u.UserInfo!=""||u.IsLoopback||u.HostNameType!=UriHostNameType.Dns||
               !u.Host.Contains(".")||u.Query!=""||u.Fragment!=""||(u.Host=="discord.com"||u.Host=="web.telegram.org")&&
               (!Sites.Contains(item.accountFor)||item.home!=Address(item.accountFor))||
               custom.ContainsKey(item.site)&&custom[item.site].home!=item.home)throw new InvalidDataException();
            next.Add(item.site,item);
        }
        if(info.sites.Any(k=>!Sites.Contains(k)&&!next.ContainsKey(k)))throw new InvalidDataException();
        foreach(var entry in next){
            var key=entry.Key;
            custom[key]=entry.Value;
            if(tabs.ContainsKey(key))continue;
            tabs[key]=Make(entry.Value.name,()=>choose(key));
            hints.SetToolTip(tabs[key],new Uri(entry.Value.home).Host);
        }
        Configure(info.sites);
        foreach(var key in custom.Keys.Where(k=>!next.ContainsKey(k)).ToArray()){
            tabs[key].Dispose();tabs.Remove(key);custom.Remove(key);
        }
    }
    internal static string Badge(string title){
        // A leading site-reported count is only a hint. Never persist titles.
        var m=Regex.Match(title??"", @"^\s*(?:\(([1-9]\d{0,4}\+?)\)|\[([1-9]\d{0,4}\+?)\])(?:\s|$)");
        return m.Success?m.Groups[1].Value+m.Groups[2].Value:null;
    }
    void InitWorkspace(){
        selectText=Make("AI",()=>{Browser p;if(Current!=null&&pages.TryGetValue(Current,out p))Offer(p,"");});
        switcher.SelectionChangeCommitted+=delegate{
            int n=switcher.SelectedIndex;
            if(!painting&&n>=0&&n<Installed.Length)choose(Installed[n]);
        };
        bar.Controls.Add(switcher);
        Controls.Add(grip);
        grip.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left){dragging=true;grip.Capture=true;}};
        grip.MouseMove+=(s,e)=>{
            if(!dragging||!grip.Capture||owner.ClientSize.Width<1)return;
            double split=owner.PointToClient(Cursor.Position).X/(double)owner.ClientSize.Width;
            ratio=Math.Max(0.28,Math.Min(0.68,split));
            layout();
        };
        grip.MouseUp+=delegate{dragging=false;grip.Capture=false;};
        grip.MouseDoubleClick+=delegate{ratio=0;layout();};
        var copy=new Button{Text="複製草稿",Dock=DockStyle.Right,Width=92,FlatStyle=FlatStyle.Flat};
        var clear=new Button{Text="×",Dock=DockStyle.Right,Width=36,FlatStyle=FlatStyle.Flat};
        var hint=new Label{Dock=DockStyle.Top,Height=24,Text="請先核對對話，再自行貼上。 · Check the chat before pasting."};
        returnBox.Controls.AddRange(new Control[]{returnDraft,copy,clear,hint});
        returnBox.Padding=new Padding(6);
        Controls.Add(returnBox);
        returnDraft.TextChanged+=delegate{if(Current!=null&&pages.ContainsKey(Current)&&!painting)pages[Current].draft=returnDraft.Text;};
        copy.Click+=delegate{
            if(String.IsNullOrWhiteSpace(returnDraft.Text))return;
            try{Clipboard.SetText(returnDraft.Text);hints.Show(T("已複製，請核對對象。","Copied. Check recipient."),copy,0,-30,1800);}
            catch(System.Runtime.InteropServices.ExternalException){returnDraft.SelectAll();returnDraft.Focus();}
        };
        clear.Click+=delegate{if(Current!=null){pages[Current].draft=null;layout();}};
    }
    Rectangle WorkspaceArea(Size size,int dpi){
        Rectangle area=SocialSignIn.OwnerArea(size,dpi,folded,expanded);
        if(ratio>0&&area.Width>0&&!folded)area.Width=Math.Max(350*dpi/96,Math.Min(size.Width-480*dpi/96,(int)(ratio*size.Width)));
        grip.Visible=!folded&&area.Width>0;
        return area;
    }
    void TabLayout(int right,int dpi){
        painting=true;
        try{
            foreach(var item in tabs){
                string count;
                Browser p;
                count=pages.TryGetValue(item.Key,out p)?p.count:null;
                item.Value.Text=LabelOf(item.Key)+(count==null?"":"  "+count);
            }
            bool compact=Installed.Length>2||right<Installed.Length*82*dpi/96||custom.ContainsKey(Current);
            switcher.Visible=compact;
            if(compact&&!switcher.DroppedDown){
                string[] labels=Installed.Select(k=>tabs[k].Text+(custom.ContainsKey(k)?" · "+new Uri(HomeOf(k)).Host:"")).ToArray();
                if(!switcher.Items.Cast<string>().SequenceEqual(labels)){
                    switcher.Items.Clear();switcher.Items.AddRange(labels);
                }
                switcher.SelectedIndex=Array.IndexOf(Installed,Current);
                switcher.SetBounds(3,Math.Max(0,(bar.Height-switcher.Height)/2),Math.Max(1,right-8),switcher.Height);
                switcher.DropDownWidth=Math.Max(switcher.Width,300*dpi/96);
                hints.SetToolTip(switcher,new Uri(HomeOf(Current)).Host);
            }
            int left=0,part=Math.Min(126*dpi/96,Math.Max(0,right/Math.Max(1,Installed.Length)));
            foreach(var k in Installed){
                var b=tabs[k];
                b.Visible=!compact;
                b.BackColor=k!=Current?BackColor:k=="discord"?Color.FromArgb(74,81,192):Color.FromArgb(14,106,159);
                b.SetBounds(left,0,part,bar.Height);left+=part;
            }
            foreach(var k in tabs.Keys.Except(Installed))tabs[k].Visible=false;
            var draft=pages[Current].draft;
            returnBox.Visible=!folded&&draft!=null;
            if(returnDraft.Text!=(draft??""))returnDraft.Text=draft??"";
        }finally{painting=false;}
    }
    internal void Cycle(int delta){
        if(Current==null||Installed.Length<2)return;
        int n=Array.IndexOf(Installed,Current);
        choose(Installed[(n+delta+Installed.Length)%Installed.Length]);
    }
    void Offer(Browser p,string text){
        if(!Alive(p)||p.site!=Current||!Visible||folded||p.failed||p.controller==null||
           !PageAllowed(p.site,p.controller.CoreWebView2.Source)||selected==null)return;
        if(text.Length>3000){Blocked(p,T("一次最多選取 3,000 字。","Select up to 3,000 characters."));return;}
        p.ticket=Guid.NewGuid().ToString("N");
        folded=true;layout();
        selected(p.site,p.ticket,text);
    }
    internal bool BringDraft(string key,string ticket,string body){
        Browser p;
        if(!pages.TryGetValue(key,out p)||p.controller==null||p.failed||String.IsNullOrEmpty(ticket)||p.ticket!=ticket||
           !PageAllowed(key,p.controller.CoreWebView2.Source)||String.IsNullOrWhiteSpace(body)||body.Length>4000||
           !String.IsNullOrWhiteSpace(p.draft))return false;
        p.ticket=null;p.draft=body;
        SelectSite(key);
        return true;
    }
    void WireWorkspace(Browser p,CoreWebView2Environment env,CoreWebView2Controller controller){
        var view=controller.CoreWebView2;
        controller.AcceleratorKeyPressed+=(o,e)=>{
            if(e.VirtualKey==9&&(Control.ModifierKeys&Keys.Control)!=0&&
               e.KeyEventKind==CoreWebView2KeyEventKind.KeyDown&&Alive(p)&&p.site==Current){
                int delta=(Control.ModifierKeys&Keys.Shift)!=0?-1:1;
                e.Handled=true;
                BeginInvoke((Action)(()=>Cycle(delta)));
            }
        };
        view.SourceChanged+=delegate{p.ticket=null;};
        view.DocumentTitleChanged+=delegate{
            if(!Alive(p)||!PageAllowed(p.site,view.Source))return;
            string count=Badge(view.DocumentTitle);
            if(p.count==count)return;
            p.count=count;
            if(changed!=null)changed();
        };
        view.ContextMenuRequested+=(sender,args)=>{
            var target=args.ContextMenuTarget;
            if(!Alive(p)||!target.IsRequestedForMainFrame||target.IsEditable||!target.HasSelection||!PageAllowed(p.site,target.PageUri)){
                args.Handled=true;return;
            }
            var item=env.CreateContextMenuItem(T("在 NovaHub 預覽選取文字…","Review selection in NovaHub…"),null,CoreWebView2ContextMenuItemKind.Command);
            string location=view.Source;
            string selection=target.SelectionText??"";
            item.CustomItemSelected+=delegate{
                if(Alive(p)&&location==view.Source)Offer(p,selection);
            };
            var copy=args.MenuItems.FirstOrDefault(i=>i.Name=="copy");
            args.MenuItems.Clear();
            if(copy!=null)args.MenuItems.Add(copy);
            args.MenuItems.Add(item);
        };
    }
}
