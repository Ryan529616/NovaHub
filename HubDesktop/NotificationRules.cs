using System;
using System.Text.RegularExpressions;

// Use only the local one-line preview and sender evidence. No remote classifier.
// Never treat an ordinary verified checkmark as a business designation.
static class NotificationRules {
    const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex LineService=new Regex(
        @"^LINE\s*(?:購物|禮物|旅遊|貼圖|社群小幫手|發票|影音|健康|漫畫|熱點|錢包|官方|行動支付|口袋商店|遊戲中心|服務中心|推薦服務|好友推薦|優惠訊息|禮物通知|會員卡|集點卡|點數|購物護照|VOOM|POINTS|TODAY|WEBTOON|MUSIC|TV\b|GO\b|Pay\b|Bank\b|Wallet\b)",RegexOptions.CultureInvariant);
    static readonly Regex Official=new Regex(
        @"官方(?:帳號|賬號|账号|客服|商城|商店|服務|通知|頻道)|(?:^|[ |｜·\-])官方$|\bofficial (?:account|store|shop|support)\b|\bbusiness account\b|客服中心|客戶服務中心|通知型訊息|^LINE\s*(?:Pay|購物|旅遊|禮物|熱點|官方帳號|官方通知|服務通知|點數|VOOM|Wallet|POINTS|TODAY|MUSIC|貼圖小舖|社群小幫手|發票管家|Bank)(?:\b|[ ·|｜]|$)",Options);
    static readonly Regex Merchant=new Regex(
        @"股份有限公司|有限公司$|(?:商業銀行|銀行|人壽保險|產物保險|證券|信用卡|電信|百貨公司|購物網|購物中心|旗艦店|專賣店|直營店|連鎖藥局|線上商城|網路商店|網路商城|網路書店|購物平台|品牌館|會員中心|生活百貨|便利商店|超級市場|物流中心|配送中心)(?:$|[ ·|｜(【\-])|^(?:蝦皮購物|momo購物網|PChome 24h購物|7-ELEVEN|全家便利商店|Uber Eats|foodpanda|家樂福|屈臣氏|星巴克|麥當勞|台灣大哥大|中華電信|遠傳電信|台灣高鐵|全聯福利中心)(?:$|[ |｜(【\-])",Options);
    static readonly Regex ExplicitAd=new Regex(
        @"^\s*(?:【|\[)(?:廣告|广告|商業推廣|贊助內容|促銷通知|sponsored|advertisement)(?:】|\])|^(?:sponsored|promoted|贊助內容|推廣貼文|廣告訊息)\s*[:：·]",Options);
    static readonly Regex Offer=new Regex(
        @"限時(?:特價|優惠|折扣|搶購|下殺|特賣|免運)|全館(?:滿|免運|折扣|下殺|結帳)|折扣碼|優惠券|折價券|買一送一|會員獨享|快閃優惠|滿額贈|全品項|折起|特賣會|限量優惠|flash sale|limited.time offer|\d+%\s*off\b",Options);
    static readonly Regex CTA=new Regex(
        @"立即(?:領取|搶購|下單|選購|購買|兌換|前往|預購|領券)|點我(?:領|買|搶|購|逛)|馬上(?:領|買|搶|購)|立即買|現在下單|趕快搶|shop now|buy now|claim (?:now|your)|order now",Options);
    static readonly Regex Sales=new Regex(
        @"滿\s*\$?\d+\s*(?:元)?(?:折|送|減|免運)|下殺\s*\d|省\s*\$?\d+\s*元|原價\s*\$?\d+|(?:結帳|消費)滿|輸入(?:優惠|折扣)碼|(?:即日起|活動期間).{0,16}(?:至|到)\s*\d",Options);
    static readonly Regex Campaign=new Regex(
        @"(?:活動期間|會員獨享|早鳥價|週年慶|期間限定|限時|限量|全館|優惠價|結帳輸入|專屬優惠|買\d+送\d+|滿額|新品上市|獨家優惠|下殺|好禮|加碼送|最高享|超值優惠|特價|折價券)",Options);
    static readonly Regex Buy=new Regex(
        @"(?:點我|免費領|立即|快來|購買|搶購|領券|立即參加|下單|門市|優惠碼|商城|送完為止|數量有限|全台門市|活動詳情|折扣碼|加入會員|快搶|預購|馬上領)",Options);
    internal static string Reason(string title,string preview,bool group,bool business){
        if(group)return null;
        if(business)return "official";
        string name=(title??"").Trim(),body=(preview??"").Trim();
        if(Official.IsMatch(name)||LineService.IsMatch(name))return "official";
        if(Merchant.IsMatch(name))return "merchant";
        if(ExplicitAd.IsMatch(body)||Offer.IsMatch(body)&&(CTA.IsMatch(body)||Sales.IsMatch(body))||
           Campaign.IsMatch(body)&&Buy.IsMatch(body)&&Regex.IsMatch(body,@"https?://|🎁|📣|🛒|💰|滿\d+|\d+折|\d+%|[＄$]\s*\d+"))
            return "promotion";
        return null;
    }
    internal static string Scope(SocialItem item){return item.threadKey??item.key;}
    internal static void Classify(SocialItem item,NotificationHistory history){
        bool group=item.group||item.avatarKind=="lineGroup"||
            (item.source=="line"&&item.threadKey!=null&&item.threadKey==NotificationHistory.Key(new InboxRow{id=item.title,IsGroup=true}));
        item.group=group;
        string choice=history.Choice(item.source,Scope(item));
        item.explicitKeep=choice=="keep";
        item.forThread=item.threadKey!=null;
        item.ignored=item.explicitKeep?null:choice=="ignore"?"manual":Reason(item.title,item.preview,group,item.business);
    }
}
