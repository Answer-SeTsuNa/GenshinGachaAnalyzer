namespace GenshinGachaAnalyzer.WinUI;
internal sealed partial class Shell
{
    int sorting,historyPool,era;
    bool footprints,raw;
    WishCatalogService Catalog=>archive.Catalog;
    async Task Popup(string title,UIElement content){
        var dlg=new ContentDialog{Title=title,Content=content,XamlRoot=root.XamlRoot,RequestedTheme=root.RequestedTheme,CloseButtonText="关闭"};
        dlg.Resources["ContentDialogMaxWidth"]=920d;await dlg.ShowAsync();
    }
    UIElement RecordTable(IEnumerable<GachaRecord> source){
        var items=source.OrderByDescending(r=>r.Time).ThenByDescending(r=>r.Id.Length).ThenByDescending(r=>r.Id).ToArray();
        var panel=Stack(5);int index=0,filter=0;string q="";
        void Show(){
            var rows=items.Where(x=>(filter==0||Catalog.Resolve(x).Rank==(6-filter).ToString())&&Catalog.Resolve(x).Name.Contains(q)).ToArray();
            panel.Children.Clear();
            foreach(var r in rows.Skip(index).Take(15)){
                var a=Catalog.Resolve(r);
                panel.Children.Add(GridOf("38 * 70 60 * 160",5,Avatar(a.Id,34),Text(a.Name),Text(a.Kind),Text(a.Rank+" 星",13,a.Rank=="5"?Gold:Sub),Text(PoolCatalog.NameOf(r.PoolType)),Text($"{r.Time:yyyy-MM-dd HH:mm:ss}",13,Sub)));
            }
            var prev=ButtonOf("上一页",()=>{index-=15;Show();});prev.IsEnabled=index>0;
            var next=ButtonOf("下一页",()=>{index+=15;Show();});next.IsEnabled=index+15<rows.Length;
            panel.Children.Add(Row(12,prev,Text($"共 {rows.Length} 条   ·   第 {index/15+1} 页"),next));
        }
        Show();
        return Stack(12,GridOf("* 145",10,Field("","搜索名称",s=>{q=s;index=0;Show();}),Choose(["全部星级","五星","四星","三星"],0,i=>{filter=i;index=0;Show();})),panel);
    }
    Button CollectionTile(ItemSummary item, Action<ItemSummary> select){
        var image=new Grid();image.Children.Add(Avatar(item.Item.Id,88));
        var count=Box(Text("×"+item.Count,14,Ink,true),Surface,5,3);count.HorizontalAlignment=Right;count.VerticalAlignment=Top;image.Children.Add(count);
        var label=Centered(item.Item.Name,13,Ink,true);label.MaxWidth=91;
        var b=ButtonOf(Stack(6,image,label),()=>select(item),flat:true);b.Padding=new(6);b.BorderBrush=Paint(Ink,24);b.BorderThickness=new(1);
        b.Tag=item;ToolTipService.SetToolTip(b,item.Item.Name);return b;
    }
    UIElement Collection(string kind){
        var items=Catalog.Summarize(archive.Rows,kind);
        var cards=Stack(16);var view=Scroll(cards);
        var right=new Border{Width=308,Visibility=Visibility.Collapsed};
        void Select(ItemSummary item){
            right.Visibility=Visibility.Visible;
            var rows=item.Records.Select(r=>Stack(5,Text($"{r.Time:yyyy-MM-dd HH:mm:ss}",13),Note(PoolCatalog.NameOf(r.PoolType)+"    "+r.Source),Rule(Line)));
            right.Child=Card(Rows("a a a *",9,Columns("* a",H2(item.Item.Name),ActionText("关闭",()=>{right.Child=null;right.Visibility=Visibility.Collapsed;})),
                Text($"记录内获取 × {item.Count}",14,Accent,true),Note("记录内获取次数包含重复获得。"),Scroll(Stack(12,rows.ToArray()))));
        }
        void Populate(){
            cards.Children.Clear();
            var found=items.Where(x=>x.Item.Name.Contains(search)).OrderByDescending(x=>sorting switch{1=>x.LastTime.Ticks,2=>x.FirstTime.Ticks,_=>x.Count});
            foreach(var g in found.GroupBy(x=>x.Item.Rank).OrderByDescending(g=>g.Key)){
                cards.Children.Add(Card(Stack(16,Columns("* a",H2($"{g.Key} 星{kind}"),Note("点击查看获取记录")),Wrap(g.Select(item => CollectionTile(item, Select)),103,12)),21));
            }
            if(cards.Children.Count==0)cards.Children.Add(Note("暂无匹配记录"));
            view.ChangeView(null,0,null,true);
        }
        var header=GridOf("a * 220 146",14,H1(kind+"图鉴"),Stack(3,Text($"{items.Count} 种{kind} · {items.Sum(i=>i.Count)} 次获取 · 只统计所选 UID 的祈愿记录",13),
            Note("记录内获取次数，不推算命座、精炼或当前持有数量。")),Field(search,"搜索角色或武器名称",s=>{search=s;Populate();}),
            Choose(["获取数量","最近获得","首次获得"],sorting,i=>{sorting=i;Populate();}));
        Populate();
        if (collectionTarget is { } id && items.FirstOrDefault(i => i.Item.Id == id && i.Item.Name == search) is { } target)
            Select(target);
        collectionTarget = null;
        return Rows("a *",16,header,GridOf("* a",12,view,right));
    }
    UIElement Cover(WishEvent e){
        var fallback = Box(Wrap(e.UpGold.Select(id=>Stack(4,Avatar(id,64),Centered(Catalog.Resolve(id).Name,12))),88),Raised,10,16);
        var frame = new Border { CornerRadius = new(10), Child = fallback };
        if (e.BannerFile is { } file)
            LoadArtwork(frame, fallback, "Banners", file, e.BannerUrl, e.BannerAlternate);
        return frame;
    }
    sealed class CountdownRows(Func<WishCountdown, UIElement> build) : IElementFactory
    {
        public UIElement GetElement(ElementFactoryGetArgs args) => build((WishCountdown)args.Data);
        public void RecycleElement(ElementFactoryRecycleArgs args) { }
    }

    UIElement Countdown(){
        var items=Catalog.BuildCountdown(DateTimeOffset.UtcNow);
        var content=new Border();
        void Open(WishCountdown row)=>Run(()=>Popup($"{row.Item.Name} · UP 历史共 {row.Histories.Count} 次",Scroll(Stack(14,row.Histories.Select(e=>Card(Stack(8,Columns("* a",H2(e.Name),Note(e.PeriodText)),Cover(e),Note($"{e.From:yyyy-MM-dd HH:mm} — {e.To:yyyy-MM-dd HH:mm}")))).ToArray()))));
        UIElement Group(string star,string type){
            UIElement Entry(WishCountdown row){
                var text=Stack(1,Text(row.Item.Name,14,Ink,true),Text(row.Histories[0].PeriodText,12,Sub));
                var b=Wide(ButtonOf(GridOf("41 * a",6,Avatar(row.Item.Id,40),text,Box(Text($"{(row.IsActive?"剩余 ":"")}{row.Days} 天",13),Raised,7,7)),()=>Open(row),flat:true));
                b.HorizontalContentAlignment=H.Stretch;b.Padding=new(2,5,6,5);return b;
            }
            var list = new ItemsRepeater
            {
                ItemsSource = items.Where(i => i.Item.Rank == star && i.Item.Kind == type && i.Item.Name.Contains(search)).ToArray(),
                Layout = new StackLayout { Spacing = 5 },
                VerticalCacheLength = 1,
                ItemTemplate = new CountdownRows(Entry)
            };
            return Card(Rows("a *",14,H2(star+" 星"+type),Scroll(list)),14);
        }
        void Show()=>content.Child=Equal(10,Group("5","角色"),Group("4","角色"),Group("5","武器"),Group("4","武器"));
        var heading=GridOf("a * 235",17,H1("复刻日历"),Stack(3,Text(Catalog.CoverageText,14,Ink,true),Note("按最近一次 UP 结束时间排序。排期截止后不再累加，点击物品查看往期卡池。")),Field(search,"搜索角色或武器",s=>{search=s;Show();}));
        Show();return Rows("a *",12,heading,content);
    }
    UIElement History(){
        var all=Catalog.BuildHistory(archive.Rows);var details=new Border();var left=Stack(8);var scroll=Scroll(left);
        var summary=Text("",12,Sub);var brands=new[]{"全部活动卡池","角色祈愿","武器祈愿","集录祈愿"};
        var versions=all.Select(x=>x.Event?.Version.Split('.')[0]).Where(x=>!string.IsNullOrEmpty(x)).Distinct().OrderDescending().Select(x=>x+".x").Prepend("全部大版本").ToArray();
        if(era>=versions.Length)era=0;
        Button? current=null;
        void Select(WishHistoryGroup x,Button b){
            if(current!=null){current.Background=Paint(Surface);current.BorderBrush=Paint(Line);}
            b.Background=Paint(Tint);b.BorderBrush=Paint(Accent);current=b;
            var s=Stack(11,H2(x.Name),Note($"{x.From:yyyy-MM-dd} — {x.To:yyyy-MM-dd}"));
            if(x.Event!=null)s.Children.Add(Cover(x.Event));
            var note=x.Records.Count==0?"无抽卡信息":$"本池共 {x.Records.Count} 抽";
            if(x.SharedPity.HasValue)note+=$"   ·   本期结束时双角色池已垫 {(x.PityIsLowerBound?"至少 ":"")}{x.SharedPity} 抽";
            s.Children.Add(Text(note,15,Accent,true,true));
            s.Children.Add(Note("角色活动祈愿与活动祈愿-2 分开统计本池抽数，保底进度共享。"));
            var extra=new Border();
            void Results(){
                extra.Child=raw?RecordTable(x.Records):Wrap(Catalog.Summarize(x.Records).OrderByDescending(i=>i.Item.Rank).Select(i=>Stack(5,Avatar(i.Item.Id,56),Centered(i.Item.Name,12),Centered("×"+i.Count,13,Accent))),92);
            }
            s.Children.Add(Row(8,ButtonOf("▦  物品汇总",()=>{raw=false;Results();}),ButtonOf("▤  原始记录",()=>{raw=true;Results();})));
            Results();details.Child=Scroll(Stack(12,Card(s),Card(extra)));
        }
        void Filter(){
            var found=all.Where(x=>(!footprints||x.Records.Count>0)&&(historyPool==0||x.Pool==brands[historyPool])&&(era==0||x.Event?.Version.StartsWith(versions[era].Split('.')[0]+".")==true)&&
                ($"{x.Name} {x.From:yyyy-MM-dd} {x.To:yyyy-MM-dd}".Contains(search)||x.Event?.UpGold.Any(id=>Catalog.Resolve(id).Name.Contains(search))==true)).ToArray();
            summary.Text=$"{found.Length} 个分组 · {found.Sum(x=>x.Records.Count):N0} 条记录";
            left.Children.Clear();details.Child=Note("没有匹配的祈愿记录");current=null;scroll.ChangeView(null,0,null,true);
            int offset=0;
            void Load(){
                foreach(var x in found.Skip(offset).Take(24)){
                    var buttons=Stack(6,Columns("* a",Text(x.Name,15,Ink,true),Text(x.Records.Count==0?"无抽卡信息":$"{x.Records.Count} 抽",13,Accent)),Note(x.Period));
                    var items=Catalog.Summarize(x.Records);
                    UIElement Tile(string id){
                        var tile=Stack(2,Avatar(id,33),Centered("×"+(items.FirstOrDefault(i=>i.Item.Id==id)?.Count??0),12,Ink,true));ToolTipService.SetToolTip(tile,Catalog.Resolve(id).Name);return tile;
                    }
                    if(x.Event is {} e)buttons.Children.Add(Columns("* a",Row(5,e.UpGold.Take(2).Select(Tile).ToArray()),Row(5,e.UpPurple.Take(compact?2:3).Select(Tile).ToArray())));
                    int up=x.Records.Count(r=>Catalog.IsCurrentUp(r)==true);
                    buttons.Children.Add(Text($"当期五星 UP {up}    四星 {items.Where(i=>i.Item.Rank=="4").Sum(i=>i.Count)}    非 UP 五星 {x.Records.Count(r=>Catalog.IsCurrentUp(r)==false)}",12,Sub));
                    buttons.Children.Add(Note($"{x.From:yyyy-MM-dd} — {x.To:yyyy-MM-dd}"));
                    Button? b=null;b=Wide(ButtonOf(buttons,()=>Select(x,b!)));b.HorizontalContentAlignment=H.Stretch;b.Padding=new(11);
                    left.Children.Add(b);if(current==null)Select(x,b);
                }
                offset+=24;
                if(offset<found.Length)left.Children.Add(ActionText("显示更多",()=>{left.Children.RemoveAt(left.Children.Count-1);Load();}));
            }
            Load();
        }
        var header=GridOf("a * 164 150 a",13,H1("祈愿历史"),Field(search,"搜索名称或日期",q=>{search=q;Filter();}),Choose(brands,historyPool,n=>{historyPool=n;Filter();}),Choose(versions,era,n=>{era=n;Filter();}),summary);
        var tabs=new Border();void Toggle(){tabs.Child=Tabs(["抽卡足迹","祈愿时间线"],footprints?0:1,i=>{footprints=i==0;Toggle();},true);Filter();}
        Toggle();return Rows("a *",14,header,GridOf(compact?"308 *":"366 *",15,Card(Rows("a *",8,tabs,scroll),10),details));
    }
}
