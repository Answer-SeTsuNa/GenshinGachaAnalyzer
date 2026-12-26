namespace GenshinGachaAnalyzer.WinUI;
internal sealed partial class Shell
{
    PlannerViewModel? planner;
    IReadOnlyList<GachaRecord>? planRecords;
    readonly ProbabilityViewModel probability=new();
    UIElement Tiles(IEnumerable<PlanTile> values)=>Equal(10,values.Select(t=>Box(Stack(5,Note(t.Label),Text(t.Value,23,Accent,true),Note(t.Caption)),Raised,10,12)).ToArray());
    Button HelpButton(string title, UIElement content)
    {
        var help = ButtonOf(new Border
        {
            Width = 15, Height = 15, CornerRadius = new(8),
            BorderBrush = Paint(Sub), BorderThickness = new(1),
            Child = Icon("\uE897", Sub, 10)
        }, () => { }, flat: true);
        help.Width = help.Height = 24;
        help.Padding = new(0);
        help.CornerRadius = new(12);
        help.VerticalAlignment = Top;
        ToolTipService.SetToolTip(help, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(help, title);
        help.Flyout = new Flyout { Content = content };
        return help;
    }

    Button RadianceHelp()
    {
        var ranges = new[] { (0, "0–5"), (6, "6"), (7, "7"), (8, "8"), (9, "9"), (10, "10–12") };
        var odds = Equal(2, ranges.Select(range =>
        {
            var chance = RadianceModel.Next(new(0, range.Item1, false))
                .Where(x => x.Kind == RadianceKind.Capture).Sum(x => x.Probability);
            return Stack(3, Centered(range.Item2, 12, Sub), Centered($"{chance * 100:F0}%", 13, Accent, true));
        }).ToArray());
        var details = Stack(9,
            H2("明光计数器怎么算？"),
            Note("这两个数由 GGanalysis 模型推算，祈愿记录里查不到。不确定填多少，选「按档案推算」即可。"),
            Text("A  ·  判断下次小保底是否必出明光", 14, Accent, true),
            Text("小保底歪了加 1，直接中 UP 减 1，最低为 0。A 达到 3，下次小保底必触发明光。", 14, wrap:true),
            Text("B  ·  估算提前触发明光的概率", 14, Accent, true),
            Text("小保底歪了加 3，直接中 UP 减 2，最低为 0。A 小于 3 时，按下面的 B 值看明光概率。", 14, wrap:true),
            Box(odds, Tint, 8, 7),
            Text("例如 A = 2、B = 8，下次小保底有 25% 的概率触发明光，算上直接中 UP，合计有 62.5% 的概率拿到当期角色。", 13, wrap:true),
            Note("大保底不改变 A、B。触发明光后，两项重置为 A = 1、B = 3。"));
        details.MaxWidth = 344;
        return HelpButton("明光计数器 A 和 B 是什么？", details);
    }

    UIElement Plan(){
        if(planner==null||planRecords!=archive.Rows){
            planRecords=archive.Rows;
            var host=new MainViewModel(Catalog,archive.Uid,()=>busy,_=>Run(()=>Dialog("未完成","无法读取本地档案，请重新检查数据。")) ){HideUid=hide};
            planner=new(host,archive.Db,archive.Uid,archive.Rows,archive.Db.GetAccounts());
        }
        var p=planner;
        var tabs = new Border();
        var heading = GridOf("a 340 *",18,H1("祈愿规划"),tabs,new Border());
        var view = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        int selected = -1;
        void RefreshTab()
        {
            int index = p.IsPlan ? 0 : p.IsReview ? 1 : 2;
            if (selected != index)
            {
                selected = index;
                tabs.Child = Tabs(p.Tabs.Select(t => t.Name).ToArray(), index, i =>
                {
                    if (i == selected) return;
                    p.ChangeTab.Execute(p.Tabs[i]);
                    RefreshTab();
                }, true);
                view.ChangeView(null, 0, null, true);
            }
            updatePagePrivacy = null;
            p.Shell.HideUid = hide;
            p.UpdatePrivacy();
            view.Content = p.IsPlan ? BudgetPage(p) : p.IsReview ? Review(p, RefreshTab) : Radiance(p, RefreshTab);
        }
        RefreshTab();
        return Rows("a *",14,heading,view);
    }
    UIElement BudgetPage(PlannerViewModel p){
        // Keep the input controls mounted, including while a ComboBox popup is closing.
        Action syncInputs = null!;
        var saved = Note(archive.Uid == null ? "演示档案可试算，选择已导入的 UID 后可保存计划。" : p.SavedText);
        var save = ButtonOf("保存计划", () => { p.Save.Execute(null); saved.Text = p.SavedText; }, true);
        var clear = ActionText("清除已存计划", () => { p.Forget.Execute(null); saved.Text = p.SavedText; });
        clear.IsEnabled = p.Forget.CanExecute(null);

        var context = H2("");
        var title = Text("",14,Accent,true,true);
        var chance = Text("",34,Accent,true);
        var next = Text("",15,Accent,true,true);
        var state = Note("");
        var thresholds = new Border();
        var final = new Border();
        var route = Note("");
        var result = Stack(15, context, Box(GridOf("2* 3*",12,Stack(4,title,chance),Stack(7,next,state)),Tint,11,14),
            thresholds, final, route);
        var error = Note("");
        var branches = new Border();
        var riskChange = Text("",22,Accent,true);
        var riskNote = Text("",14,Sub,wrap:true);
        var risk = Stack(8,riskChange,riskNote);
        void Calculate()
        {
            save.IsEnabled = p.Save.CanExecute(null);
            error.Text = p.Error;
            error.Visibility = p.HasResult ? Visibility.Collapsed : Visibility.Visible;
            result.Visibility = risk.Visibility = branches.Visibility = p.HasResult ? Visibility.Visible : Visibility.Collapsed;
            if (!p.HasResult) return;
            context.Text = p.PlanContext;
            title.Text = p.ResultTitle;
            chance.Text = p.Result;
            next.Text = p.NextText;
            state.Text = p.StateNote;
            thresholds.Child = Tiles(p.Thresholds);
            var endings = Stack(9, GridOf("* 90 90",5,Text("预算用完或达标时",14,Ink,true),Note("停在该命"),Note("至少该命")));
            foreach (var row in p.Endings)
                endings.Children.Add(GridOf("66 * 90 90",10,Text(row.Label),Meter(row.Probability,Accent,Line,9),Text(row.Value,14,Accent,true),Text(row.Other)));
            final.Child = endings;
            route.Text = p.RouteNote;
            var rows = Stack(9);
            foreach (var row in p.Branches)
            {
                var button = Wide(ButtonOf(GridOf("* a a",12,Text(row.Outcome),Note(row.Cost),Text(row.Chance,15,Accent,true)), () =>
                {
                    if (!row.Continue) return;
                    p.Follow.Execute(row);
                    syncInputs();
                }));
                button.HorizontalContentAlignment = H.Stretch;
                rows.Children.Add(button);
            }
            rows.Children.Add(Note(p.StepNote));
            branches.Child = rows;
            riskChange.Text = p.RiskChange;
            riskNote.Text = p.RiskNote;
        }

        UIElement Label(string label,UIElement input)=>Stack(6,Text(label,13,Sub),input);
        var portrait = new Border();
        var role = Choose(p.Targets.Select(r => r.Name), p.Targets.ToList().IndexOf(p.Target), i =>
        {
            p.Target = p.Targets[i];
            syncInputs();
        });
        var start = Choose(p.Starts,p.Start,i=>{ if (p.Start != i) { p.Start=i; Calculate(); } });
        var goal = Choose(p.Goals,p.Goal,i=>{ if (p.Goal != i) { p.Goal=i; Calculate(); } });
        var mode = Choose(p.Modes,p.Mode,i=>{ if (p.Mode != i) { p.Mode=i; syncInputs(); } });
        mode.Name = "PlanMode";
        var pity = Field(p.Pity,"0",s=>{ if (p.Pity != s) { p.Pity=s; Calculate(); } },true);
        var funds = Field(p.Budget,"0",s=>{ if (p.Budget != s) { p.Budget=s; Calculate(); } },true);
        pity.Name = "PlanPity";
        funds.Name = "PlanBudget";
        var counterA = Field(p.CounterA,"1",s=>{p.CounterA=s;Calculate();},true);
        var counterB = Field(p.CounterB,"3",s=>{p.CounterB=s;Calculate();},true);
        UIElement Counter(string name, TextBox field)
        {
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(field, name);
            var title = Columns("a a", Text(name, 13, Sub), RadianceHelp());
            title.Height = 30;
            title.HorizontalAlignment = Left;
            return Stack(2, title, field);
        }
        var counters = Equal(10, Counter("明光计数器 A", counterA), Counter("明光计数器 B", counterB));
        var presets = new[]{"180","205","230","250"}.Select(s=>Wide(ButtonOf(s,()=>funds.Text=s))).ToArray();
        var options = Stack(12, Label("角色活动祈愿", Columns("a *",portrait,role)),
            Equal(10,Label("现在",start),Label("目标",goal)),Label("起始状态",mode),counters,
            Equal(10,Label("已垫抽数",pity),Label("剩余预算（抽）",funds)),Equal(6,presets));
        var path = Note("");
        var undo = Stack(5,path,ButtonOf("撤销上一步",()=>{p.Undo.Execute(null);syncInputs();}));
        var body = Stack(12,Columns("* a",H2("我的目标"),ActionText("恢复档案进度",()=>{p.Reset.Execute(null);syncInputs();})),
            options,Note("预算从下一抽起算，包含下一金。只计算目标 UP，达到目标即停，不预支未来星辉。"),
            undo,Row(6,save,clear),saved);

        syncInputs = () =>
        {
            if (portrait.Tag as string != p.Target.Id)
            {
                portrait.Tag = p.Target.Id;
                portrait.Child = p.HasPortrait ? Avatar(p.Target.Id,40) : null;
                portrait.Margin = new(0,0,p.HasPortrait ? 8 : 0,0);
            }
            start.SelectedIndex = p.Start;
            goal.SelectedIndex = p.Goal;
            mode.SelectedIndex = p.Mode;
            if (pity.Text != p.Pity) pity.Text = p.Pity;
            if (funds.Text != p.Budget) funds.Text = p.Budget;
            counters.Visibility = p.ManualCounters ? Visibility.Visible : Visibility.Collapsed;
            counterA.IsEnabled = counterB.IsEnabled = p.CanEdit;
            role.IsEnabled = start.IsEnabled = goal.IsEnabled = mode.IsEnabled = pity.IsEnabled = funds.IsEnabled = p.CanEdit;
            foreach (var preset in presets) preset.IsEnabled = p.CanEdit;
            path.Text = p.PathText;
            undo.Visibility = p.ShowPath ? Visibility.Visible : Visibility.Collapsed;
            Calculate();
        };
        syncInputs();
        return Stack(15,GridOf(compact?"326 *":"380 *",16,Card(body,20),Card(Stack(0,error,result),20)),
            Equal(15,Card(Stack(12,H2("如果下一金……"),GridOf("a 84 *",8,Text("从现在起第"),Field(p.Step,"75",s=>{p.Step=s;Calculate();},true),Note("抽出金，之后还能达标吗？")),branches)),
            Card(Stack(12,H2("先垫别的池，影响有多大？"),GridOf("a 84 *",8,Text("从总预算拿出"),Field(p.Pre,"10",s=>{p.Pre=s;Calculate();},true),Note("抽，再回到目标池")),risk))),
            Note("计算依据  GGanalysis 明光双计数器模型，包含提前金和保底。明光计数和逐抽概率未由官方完整公布，结果仅供规划。"));
    }
    UIElement Review(PlannerViewModel p, Action refreshTab){
        if(p.Role==null)return Card(Note("当前档案中暂无可复盘的限定角色。"));
        Grid LineOf(string a,string b,string c,string d,string e,string f)=>GridOf("70 2* 4* 90 115 120",9,Text(a,14,Accent,true),Note(b),Text(c,13,Ink,wrap:true),Text(d),Note(e),Text(f,13,Accent,true));
        var head=GridOf("40 206 a 100 a 100 * a",10,Avatar(p.Role.Id,40),Choose(p.Roles.Select(x=>x.Name),p.Roles.ToList().IndexOf(p.Role),i=>{p.Role=p.Roles[i];refreshTab();}),
            Text("从获得"),Choose(p.Stages,p.First,i=>{p.First=i;refreshTab();}),Text("到"),Choose(p.Stages,p.Last,i=>{p.Last=i;refreshTab();}),Note("含两端"),ActionText("规划补命  →",()=>{p.PlanRole.Execute(null);refreshTab();}));
        var summary=Stack(12,head);if(p.Summary.Count>0)summary.Children.Add(Tiles(p.Summary));
        summary.Children.Add(Text(p.Insight,15,Accent,true,true));summary.Children.Add(Note(p.Grouping));
        var table=Stack(13,H2("每一命花在哪儿"),LineOf("命座","期次 / 日期","出金顺序与花费","本次","累计","累计分位"));
        foreach(var r in p.Rows){table.Children.Add(Rule(Line));table.Children.Add(LineOf(r.Stage,r.Period,r.Golds,r.Count,r.Total+"  "+r.Expected,r.Luck));}
        table.Children.Add(Note(p.ReviewNote));
        var compare=Stack(10,H2("换个角色比一比"));
        if(p.CompareAccounts.Count>0){
            var other=new Border();var info=Note(p.Comparison);
            void Update(){
                other.Child=Choose(p.CompareRoles.Select(a=>a.Name),p.CompareRoles.ToList().FindIndex(x=>x==p.CompareRole),n=>{p.CompareRole=p.CompareRoles[n];info.Text=p.Comparison;});
                info.Text=p.Comparison;
            }
            string[] Labels() => p.CompareAccounts.Select((x, i) => hide ? $"账号 {i + 1}" : x.Uid).ToArray();
            var accounts=Choose(Labels(),p.CompareAccounts.ToList().FindIndex(x=>x==p.CompareAccount),n=>p.CompareAccount=p.CompareAccounts[n]);
            updatePagePrivacy = () =>
            {
                p.Shell.HideUid = hide;
                p.UpdatePrivacy();
                int index = accounts.SelectedIndex;
                accounts.ItemsSource = Labels();
                accounts.SelectedIndex = index;
            };
            compare.Children.Add(Equal(8,accounts,other));compare.Children.Add(info);Update();
            System.ComponentModel.PropertyChangedEventHandler handler=(_,e)=>{if(e.PropertyName=="CompareRoles")Update();if(e.PropertyName=="Comparison")info.Text=p.Comparison;};
            compare.Loaded+=(_,_)=>{p.PropertyChanged+=handler;Update();};compare.Unloaded+=(_,_)=>p.PropertyChanged-=handler;
        }else compare.Children.Add(Note("导入个人档案后可比较不同角色的花费。"));
        return Stack(16,Card(summary),Card(table),Equal(16,Card(Stack(10,H2("星辉返还"),Note(p.Rewards))),Card(compare)));
    }
    UIElement Radiance(PlannerViewModel p, Action refreshTab){
        Grid Fields(params UIElement[] children)=>GridOf("3* 90 2* 120 2* 148",10,children);
        var rows=Stack(10,H2("我记得哪一金有明光？"),Note("5.0 后角色池五星 · "+p.HistoryNote),Note(p.MarkNote),
            Fields(Note("五星 / 日期 / 卡池"),Note("出金"),Note("结果"),Note("明光概率"),Note("抽后状态"),Note("我的动画记忆")));
        if(p.HasConflict)rows.Children.Add(Text(p.ConflictNotice,14,Gold,wrap:true));
        foreach(var r in p.Animations){
            var choice=Choose(r.Options,r.Selected,i=>{r.Selected=i;refreshTab();});choice.IsEnabled=r.Editable&&archive.Uid!=null;
            var s=Fields(GridOf("42 *",8,Avatar(r.Id),Stack(2,Text(r.Name,14,Ink,true),Note(r.Date))),Text(r.Interval),Text(r.Outcome),Text(r.Capture),Note(r.State),choice);
            ToolTipService.SetToolTip(s,r.Transition);rows.Children.Add(s);rows.Children.Add(Rule(Line));
        }
        return Stack(14,Equal(16,Card(Stack(10,H2("按官方公开规则"),Text(p.Official,16,Accent,true,true),Note("大保底必出当期 UP，不占小保底次数。"))),
            Card(Stack(10,Row(3, H2("明光计数器推算"), RadianceHelp()),Text(p.Model,16,Accent,true,true),Note("隐藏计数来自拟合模型，无法由祈愿记录直接确认动画。")))),Card(rows));
    }
    UIElement Reference()
    {
        var content = new Border();
        void Show() => content.Child = ReferenceContent(Show);
        Show();
        return content;
    }
    UIElement ReferenceContent(Action show){
        var p=probability;
        Border input=new(),output=new(),choices=new(),table=new();
        var total = Note(p.Total);
        var converted = Text("", 16, Accent, true);
        var estimate = Box(Row(9, Icon("\uE72A", Accent, 14), converted), Tint, 8);
        estimate.Padding = new(10, 4, 10, 4);
        var summary = GridOf("* a", 8, total, estimate);
        summary.MinHeight = 32;
        var question = Text("", 17, Ink, true, true);
        var band = Text("", 33, Accent, true);
        var explanation = Note("");
        var gap = Text("", 21, Accent, true);
        var calculation = Note("");
        var chances = new Border();
        var tableGuide = Text("", 17, Ink, true);
        var rowBands = new List<TextBlock>();
        TextBox budget=null!;
        var head=GridOf("a * a",15,H1("概率速查"),Note("从零开始估算。选好目标、填入预算就能看到结果。"),ButtonOf(p.SourceLabel,()=>{p.ToggleSource.Execute(null);show();}));
        if(p.ShowSource)return Rows("a *",12,head,new ScrollViewer{Content=new Image{Source=new BitmapImage(new Uri(Asset("WishReference.png"))),Stretch=Microsoft.UI.Xaml.Media.Stretch.Uniform},ZoomMode=ZoomMode.Enabled,MinZoomFactor=.4f,MaxZoomFactor=4});
        var tableLabel = Text(p.TableLabel);
        budget=Field(p.Fates,p.FateHint,x=>{p.Fates=x;RefreshBudget();},true);
        budget.Name = "ProbabilityBudget";
        var toggle = ThemedSwitch(p.Refund);
        toggle.VerticalAlignment = V.Center;
        var help = HelpButton("八六折如何估算？", new TextBlock{MaxWidth=330,TextWrapping=TextWrapping.Wrap,Text="四星角色全满命，且星辉全部换成纠缠之缘继续抽时，按自备抽数 ÷ 0.86 估算，舍去不足一抽的部分。比如自备 86 抽，第一轮约返 12 抽，继续回抽后合计约 100 抽。实际返还会波动，抽专武时偏差可能更大。表中所需抽数不变。"});
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, "按八六折估算");
        var discount = Columns("a a", Text("按八六折估算",13), help);
        discount.Height = 38;
        UIElement Select(IReadOnlyList<ProbabilityChoice> list,GenshinGachaAnalyzer.WinUI.Infrastructure.ICommand command)=>Tabs(list.Select(c=>c.Name).ToArray(),list.ToList().FindIndex(c=>c.IsSelected),i=>{command.Execute(list[i]);Refresh();});
        var tableToggle = ButtonOf(tableLabel, () => { p.ToggleTable.Execute(null); RefreshTable(); });
        output.Child = Stack(9, question, band, explanation, Rule(Line),
            Row(12, H2("想有多大把握？"), Note("选一个概率，看还差多少抽")), chances,
            Box(Stack(3, gap, calculation), Tint, 10, 12));
        void RefreshBudget()
        {
            budget.PlaceholderText = p.FateHint;
            total.Text = p.Total;
            converted.Text = p.Converted;
            estimate.Visibility = p.Converted.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            question.Text = p.Question;
            band.Text = p.Band;
            explanation.Text = p.Explanation;
            gap.Text = p.Gap;
            calculation.Text = p.Calculation;
            tableGuide.Text = p.TableGuide;
            for (int i = 0; i < rowBands.Count; i++) rowBands[i].Text = p.Rows[i].Band;
        }
        void Refresh(){
            RefreshBudget();
            input.Child=Stack(9,Row(9,Chip("1"),H2("想抽到几命？")),Select(p.Constellations,p.ChangeConstellation),Select(p.Tabs,p.ChangeTab),Note(p.Pieces));
            chances.Child = Select(p.Chances, p.ChangeChance);
            choices.Child=Stack(9,Columns("* a",H2(p.CompareLabel),Note("点击方案切换目标")),Equal(9,p.Options.Select(o=>Wide(ButtonOf(Row(7,Text(o.Name,13,o.IsSelected?Primary:Ink),Text(o.Amount,16,o.IsSelected?Primary:Ink,true),Text(o.Difference,12,o.IsSelected?Primary:Sub)),()=>{p.Select.Execute(o);Refresh();},o.IsSelected))).ToArray()));
            RefreshTable();
        }
        void RefreshTable(){
            tableLabel.Text = p.TableLabel;
            rowBands.Clear();
            table.Child = null;
            if (!p.ShowTable) return;
            tableGuide = Text(p.TableGuide, 17, Ink, true);
            Grid RowOf(UIElement first,IEnumerable<string> cells,TextBlock last,bool active=false){
                var row=GridOf("123 * * * * * * * 110 128",4,new[]{first}.Concat(cells.Select(v=>Centered(v,14,active?Accent:Ink,active))).Append(last).ToArray());
                row.Height=41;row.CornerRadius=new(7);row.Background=Paint(active?Tint:Surface);return row;
            }
            var rows=Stack(3,Columns("* a",tableGuide,Note("点最左列切换命座，预算和目标概率不变")),RowOf(Centered("选择目标"),p.Chances.Select(c=>c.Name).Append("平均抽数"),Centered("当前概率")));
            foreach(var r in p.Rows){
                var btn=Wide(ButtonOf((r.Target.IsSelected?"✓  ":"")+r.Target.Name,()=>{p.ChangeConstellation.Execute(r.Target);Refresh();},r.Target.IsSelected));
                btn.Padding = new(4);
                var current = Centered(r.Band, 14, r.Target.IsSelected ? Accent : Ink, r.Target.IsSelected);
                rowBands.Add(current);
                rows.Children.Add(RowOf(btn, r.Values.Select(v => v.Pulls.ToString()).Append(r.Mean), current, r.Target.IsSelected));
            }
            table.Child=Card(rows);
        }
        toggle.Toggled+=(_,_)=>{p.Refund=toggle.IsOn;RefreshBudget();};
        var left=Card(Stack(10,input,Rule(Line),Columns("* a",Row(9,Chip("2"),H2("你有多少抽？")),ActionText("清空",()=>{p.Reset.Execute(null);budget.Text="";RefreshBudget();})),
            GridOf("* a a a",7,budget,Text("抽"),discount,toggle),summary));
        Refresh();
        return Rows("a *",14,head,Scroll(Stack(13,GridOf("9* 11*",14,left,Card(output)),Card(choices),
            GridOf("a *",13,tableToggle,Note("原图 @一棵平衡树 · 2024-12。按原表估算，不计已有命座和垫抽。想按个人保底算角色概率，请用「祈愿规划」。")),table)));
    }
}
