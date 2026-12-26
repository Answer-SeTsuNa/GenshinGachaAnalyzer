namespace GenshinGachaAnalyzer.WinUI;
internal sealed partial class Shell
{
    readonly bool[] folded=new bool[4], tiles=new bool[4];
    readonly int[] metric=new int[4];
    bool cycle;
    PoolViewModel Pool(int i){
        var a=archive.Pools[i];
        return new(a,archive.Rows,archive.Catalog,ArchiveHealth.Inspect(archive.Rows,a.Pool,archive.Catalog,null).Warning){IsUpCycle=i==0&&cycle};
    }
    static Grid Meter(double ratio,string color,string track,int size=4){
        ratio=Math.Clamp(ratio,0,1);
        var line=new Grid{Height=size,VerticalAlignment=V.Center,CornerRadius=new(size/2),Background=Paint(track)};
        line.ColumnDefinitions.Add(new(){Width=new(ratio,GridUnitType.Star)});
        line.ColumnDefinitions.Add(new(){Width=new(1-ratio,GridUnitType.Star)});
        var bar = new Border { Background=Paint(color), CornerRadius=new(size/2) };
        line.Children.Add(bar);
        return line;
    }
    // Leave the unfilled part transparent so the button's hover covers the entire row.
    Grid RecordBar(double ratio, string color)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        var track = new Grid { Height = 40 };
        track.ColumnDefinitions.Add(new() { Width = new(ratio, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new() { Width = new(1 - ratio, GridUnitType.Star) });
        if (ratio == 0) return track;
        var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        fill.GradientStops.Add(new() { Color = ColorOf(color, 12) });
        fill.GradientStops.Add(new() { Offset = 1, Color = ColorOf(color, dark ? (byte)49 : (byte)36) });
        track.Children.Add(new Border
        {
            Background = fill, BorderBrush = Paint(color, 86), BorderThickness = new(0, 0, 2, 0),
            CornerRadius = new(20, 2, 2, 20)
        });
        return track;
    }
    Border RecordAvatar(string id)
    {
        var frame = Avatar(id, 40);
        frame.CornerRadius = new(20);
        frame.BorderThickness = new(1);
        frame.BorderBrush = Paint(Accent, 110);
        return frame;
    }
    Grid Wrap(IEnumerable<UIElement> items,int width,int gap=9){
        var g=new Grid{ColumnSpacing=gap,RowSpacing=gap};var cells=items.Cast<FrameworkElement>().ToArray();
        foreach(var c in cells)g.Children.Add(c);
        int last=0;
        void Arrange(double w){
            int n=Math.Max(1,(int)((w+gap)/(width+gap)));if(n==last)return;last=n;
            g.ColumnDefinitions.Clear();g.RowDefinitions.Clear();
            for(int i=0;i<n;i++)g.ColumnDefinitions.Add(new(){Width=new(width)});
            for(int i=0;i<cells.Length;i++){if(i%n==0)g.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetRow(cells[i],i/n);Grid.SetColumn(cells[i],i%n);}
        }
        Arrange(450);g.SizeChanged+=(_,e)=>Arrange(e.NewSize.Width);return g;
    }
    UIElement Home(){
        var title=GridOf("a * a",14,H1("祈愿总览"),Note("按卡池查看保底进度与出金记录"),ButtonOf("五星占比",Ratios));
        var cards=Equal(11,Enumerable.Range(0,4).Select(PanelFor).ToArray());
        if (shortWindow) return Rows("a *",6,title,cards);
        return Rows("a * a",12,title,cards,Note("数据来源："+(archive.Uid==null?"演示档案":"本地档案")+$"  {archive.Rows.Count:N0} 条 · 个人均值从档案首条起算。UP 不明的记录不计入 UP 均值。"));
    }
    void Ratios()=>Run(async()=>{await Popup("五星占比",Stack(18,archive.Pools.Select(a=>Stack(6,Columns("* a",H2(a.Pool.Name),Text(a.Total>0&&a.FiveStarCount.HasValue?$"{a.FiveStarCount} / {a.Total}   {a.FiveStarCount.Value/(double)a.Total:P2}":"暂无数据")),Meter((a.FiveStarCount??0)*1d/Math.Max(1,a.Total),Accent,Line,8))).ToArray()));});
    UIElement PanelFor(int i){
        var slot = new Border();
        void Refresh() => slot.Child = PoolCard(i, Refresh);
        Refresh();
        return slot;
    }
    UIElement PoolCard(int i, Action refresh){
        var p=Pool(i);
        var arrow=ButtonOf(Row(8,Icon(folded[i]?"\uE76C":"\uE70D",Accent,12),Text(p.Name,15,Ink,true)),()=>{folded[i]=!folded[i];refresh();},flat:true);
        arrow.Padding=new(2,5,2,5);
        var tools=Row(2);
        var caption=Note(p.GoldCaption);
        var cycleButton=Tool("\uE8AB",cycle?"查看每次出金":"合并计算 UP 周期",()=>{cycle=!cycle;refresh();});
        if(i==0){if(cycle)cycleButton.Background=Paint(Tint);tools.Children.Add(cycleButton);}
        var list=new ScrollViewer{Tag=i,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new(0,0,13,0)};
        var anchors=new Dictionary<string,FrameworkElement>();
        void Show(){
            anchors.Clear();
            var entries=p.GoldItems.Select(item=>{
                string color=item.Count is null?Sub:item.Count>item.Maximum*.75?(dark?"F8A6A0":"98403C"):item.Count<=item.Maximum*.5?(dark?"9ADAC7":"286F59"):Ink;
                string number=item.Count?.ToString()??"?";
                UIElement cell;
                if(tiles[i])cell=Stack(3,RecordAvatar(item.Id),Centered(number,13,color,true));
                else{
                    var fill=RecordBar((item.Count??0)/(double)item.Maximum, color);
                    var label=Text(item.Name,13,Ink,true);label.Margin=new(7,0,0,0);
                    var track=new Grid();track.Children.Add(fill);track.Children.Add(GridOf("40 *",0,RecordAvatar(item.Id),label));
                    cell=GridOf("* 32",3,track,Centered(number,15,color,true));
                }
                var b=Wide(ButtonOf(cell,()=>ShowGold(item.Entry),flat:true));b.Padding=new(0);b.HorizontalContentAlignment=H.Stretch;
                b.Resources["ButtonBackgroundPointerOver"] = Paint(Ink, dark ? (byte)24 : (byte)17);
                b.Resources["ButtonBackgroundPressed"] = Paint(Accent, 45);
                ToolTipService.SetToolTip(b,item.Entry.TimeText+"  "+item.Entry.UpStatus);anchors[item.Entry.Record.Id]=b;return b;
            }).ToArray();
            list.Content=entries.Length==0?Note("暂无五星记录"):tiles[i]?Wrap(entries,43,10):Stack(4,entries);
        }
        tools.Children.Add(Tool(tiles[i]?"\uE8FD":"\uE80A","切换列表 / 网格",()=>{tiles[i]=!tiles[i];refresh();}));
        var head=Columns("* a",arrow,tools);
        if(folded[i]){var c=Card(head,12);c.VerticalAlignment=Top;return c;}
        var summary = Stack(shortWindow ? 3 : 7, head);
        if (shortWindow && !compact && p.TotalText.Length <= 6)
        {
            foreach (var tool in tools.Children.OfType<Button>()) tool.Padding = new(6,9,6,9);
            var pulls = Row(3, Text(p.TotalText, 19, Ink, true), Text("抽",13,Sub));
            head.ColumnDefinitions.Insert(1, new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(tools, 2);
            Grid.SetColumn(pulls, 1);
            head.Children.Add(pulls);
        }
        else summary.Children.Add(Row(9,Text(p.TotalText,shortWindow?25:36,Ink,true),Text("抽",13,Sub)));
        summary.Children.Add(Equal(12,
            Stack(4,Text("五星进度",12,Gold,true),Text(p.PityText),Meter((double)p.PityValue/p.HardPity,Gold,Line)),
            Stack(4,Text("四星进度",12,Purple,true),Text(p.FourStarText),Meter(p.FourStarPity/10,Purple,Line))));
        var state = Note(p.Guarantee.Length>0?p.Guarantee:p.Type=="200"?"常驻祈愿 · 无 UP":"不推导定轨选择");
        if (shortWindow)
        {
            ToolTipService.SetToolTip(state, p.DateRange + "\n" + p.SampleNote);
            summary.Children.Add(state);
        }
        else summary.Children.Add(Stack(4,state,Note(p.DateRange),Note(p.SampleNote)));
        if(p.Warning.Length>0)summary.Children.Add(Text(p.Warning,12,dark?"FF9C9C":"B84D4D",wrap:true));
        var result=new ContentControl{HorizontalContentAlignment=H.Stretch};
        void Go(string which){
            if (p.IsUpCycle)
            {
                cycle = p.IsUpCycle = false;
                cycleButton.Background = Paint(Surface, 0);
                ToolTipService.SetToolTip(cycleButton, "合并计算 UP 周期");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(cycleButton, "合并计算 UP 周期");
                caption.Text = p.GoldCaption;
                Show();
            }
            p.AnchorCommand.Execute(which);
            if(p.AnchorTarget is {} a&&anchors.TryGetValue(a.Entry.Record.Id,out var b))
                b.DispatcherQueue.TryEnqueue(() => b.StartBringIntoView());
        }
        void Stats(){
            p.MetricCommand.Execute(p.MetricTabs[metric[i]]);
            UIElement Info(string label,string value,string hint)=>Box(Stack(1,Centered(label,12,Sub),Centered(value,19,Ink,true),Centered(hint,11,Sub)),Raised,8,5);
            var left = Info(p.LeftLabel,p.LeftMetric,p.ShowExpectations?p.GoldExpectation:"");
            var numbers = Stack(6);
            if (p.ShowRightMetric)
                numbers.Children.Add(Equal(6, left, Info(p.RightLabel,p.RightMetric,p.ShowExpectations?p.UpExpectation:"")));
            else numbers.Children.Add(left);
            numbers.Children.Add(Equal(5,Wide(ButtonOf("最欧 "+p.LuckiestText,()=>Go("min"))),Wide(ButtonOf("最非 "+p.MostUnluckyText,()=>Go("max")))));
            result.Content=Stack(6,Tabs(["平均","数量","区间"],metric[i],j=>{metric[i]=j;Stats();},true),numbers);
        }
        Stats();Show();summary.Children.Add(result);
        void OpenDetails() { pool=i; detail=true; SwitchPage(); }
        if (shortWindow)
        {
            summary.Children.Add(Columns("* a", caption, Link("详细", OpenDetails)));
            return Card(Rows("a *",4,summary,list), 8);
        }
        summary.Children.Add(caption);
        var footer=Stack(6,Rule(Line),ActionText("查看详细   ⟶", OpenDetails));
        return Card(Rows("a * a",9,summary,list,footer),compact?11:15);
    }
    void ShowGold(FiveStarEntry e)=>Run(()=>Dialog(e.Name+"   ·   "+e.PullText,$"{e.TimeText}\n{e.UpStatus}\n{e.PercentileText}\n来源   {e.SourceText}"));
    UIElement Chart(IEnumerable<(string title,int value)> data,Action<int>? pick=null){
        var series=data.ToArray();var max=series.Select(d=>d.value).DefaultIfEmpty().Max();
        var chart=new Grid{Height=211,ColumnSpacing=4};
        for(int k=0;k<5;k++){var rule=Rule(Line);rule.VerticalAlignment=Top;rule.Margin=new(0,26+38*k,0,0);chart.Children.Add(rule);Grid.SetColumnSpan(rule,Math.Max(1,series.Length));}
        for(int k=0;k<series.Length;k++){
            int index=k;var d=series[k];chart.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
            var bar=new Border{Height=143d*d.value/Math.Max(1,max),MaxWidth=42,Background=Paint(pick==null?Accent:archive.Pools[pool].Pool.Accent[1..]),CornerRadius=new(4)};
            var col=Stack(5,Centered(d.value.ToString(),12,Sub),bar,Centered(d.title,11,Sub));
            var b=Wide(ButtonOf(col,()=>pick?.Invoke(index),flat:true));b.Padding=new(0);b.HorizontalContentAlignment=H.Stretch;b.VerticalAlignment=Bottom;
            ToolTipService.SetToolTip(b,$"{d.title}  ·  {d.value}");Grid.SetColumn(b,k);chart.Children.Add(b);
        }
        return chart;
    }
    UIElement Details(){
        var p=Pool(pool);var a=p.Analysis;
        var list=new ScrollViewer{Height=370};
        void Filter(int index){
            var records=index<0?a.Golds:a.Histogram[index].Entries;
            list.Content=records.Count==0?Note("暂无记录"):Stack(14,records.Select(g=>Stack(8,GridOf("80 *",10,Text(g.PullText,16,Accent,true),Stack(3,Text(g.Name,15,Ink,true),Note(g.UpStatus),Note(g.TimeText),Note(g.PercentileText))),Rule(Line))).ToArray());
        }
        Filter(-1);
        Border Info(string label,string value,string help="")=>Card(Stack(8,Note(label),Text(value,26),Note(help)));
        var title=Columns("* a",Stack(6,Text("POOL ANALYSIS",12,Accent,true),H1(p.Name)),Text(Identity,13,Sub));
        var head=GridOf("a *",16,ActionText("←  返回总览",()=>Navigate(0)),Tabs(archive.Pools.Select(x=>x.Pool.Name).ToArray(),pool,n=>{pool=n;Draw();}));
        var chart=Card(Stack(9,H2("出金抽数分布"),Note("点击柱子查看区间记录"),Chart(a.Histogram.Select(b=>(b.Label,b.Count)),Filter)));
        var time=Card(Stack(9,Columns("* a",H2("出金时间线"),ActionText("全部记录",()=>Filter(-1))),Note("按时间倒序排列"),list));
        var body=Stack(16,title,Equal(14,Info("总抽数",p.TotalText),Info("五星数量",p.GoldText),Info("平均出金抽数",p.AverageText,p.GoldExpectation),Info("欧非指数 · 最近一次",p.LuckText,"基于您的历史记录，越低所用抽数越少")),
            Card(GridOf("260 *",24,Stack(8,Note("已保存抽数 / 硬保底"),Text(p.PityText,21,Purple),Meter((double)p.PityValue/p.HardPity,Purple,Line,6)),Stack(5,Text(p.Guarantee),Note(p.Note),Note(p.IntegrityNote)))),
            GridOf("11* 10*",16,time,chart),Card(Stack(10,H2("原始祈愿记录"),RecordTable(archive.Rows.Where(x=>x.PoolType==p.Type)))));
        return Rows("a *",14,head,Scroll(body));
    }
}
