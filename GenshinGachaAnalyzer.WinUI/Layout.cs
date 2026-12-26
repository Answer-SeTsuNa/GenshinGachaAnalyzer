namespace GenshinGachaAnalyzer.WinUI;
internal sealed partial class Shell
{
    void Clear()=>Run(async()=>{
        if(archive.Uid is not string uid)return;
        var confirm=new TextBox{PlaceholderText="输入完整 UID 以确认"};
        var dlg=new ContentDialog{Title="清空当前账号",
            Content=Stack(8,Text($"将移除账号 {Masked(uid)} 及其 {archive.Rows.Count:N0} 条祈愿记录。其他账号不受影响。",14,Ink,wrap:true),
                Text("删除前会自动创建完整数据库备份；备份失败则不会清空。同时退出此 UID 的本机登录。清空后可重新导入 UIGF。",13,Sub,wrap:true),confirm),
            PrimaryButtonText="备份并清空",CloseButtonText="取消",DefaultButton=ContentDialogButton.Close,IsPrimaryButtonEnabled=false,
            XamlRoot=root.XamlRoot,RequestedTheme=root.RequestedTheme};
        confirm.TextChanged+=(_,_)=>dlg.IsPrimaryButtonEnabled=confirm.Text.Trim()==uid;
        if(await dlg.ShowAsync()!=ContentDialogResult.Primary)return;
        var result=await Task.Run(()=>archive.Db.ClearAccount(uid,default,()=>grants.Forget(uid)));
        archive.Select(null);pool=0;Navigate(0);
        await Dialog("已清空账号",$"已清空 UID {Masked(uid)} 的 {result.Deleted:N0} 条记录，可重新导入。备份：{result.BackupPath}");
    });
    void Url()=>Run(async()=>{
        var box=new TextBox{PlaceholderText="粘贴国服官方祈愿历史链接（https://…）"};
        var dlg=new ContentDialog{Title="粘贴祈愿链接",
            Content=Stack(8,box,Text("凭据仅用于本次获取，不保存到档案、设置或日志。不支持国际服与云原神。",13,Sub,wrap:true)),
            PrimaryButtonText="获取",CloseButtonText="取消",DefaultButton=ContentDialogButton.Primary,
            XamlRoot=root.XamlRoot,RequestedTheme=root.RequestedTheme};
        if(await dlg.ShowAsync()!=ContentDialogResult.Primary)return;
        var credential=GachaLogService.TryParseCredential(box.Text.Trim());
        if(credential is null)throw new UserFacingException("链接无效：需要含 authkey 和国服 region 的官方 HTTPS 祈愿链接，不支持国际服与云原神。");
        await Fetch(credential,"国服链接");
    });
    void Backup()=>Run(async()=>{
        var path=await Task.Run(archive.Db.CreateBackup);
        await Dialog("备份完成",path);
    });
    double opacity=.93;
    string search="";
    string Identity=>archive.Uid==null?"演示档案":hide?"•••••••••":archive.Uid;
    Grid GridOf(string widths,int gap,params UIElement[] items){var g=Columns(widths,items);g.ColumnSpacing=gap;return g;}
    Grid Equal(int gap,params UIElement[] items)=>GridOf(string.Join(" ",items.Select(_=>"*")),gap,items);
    Grid Rows(string heights,int gap,params UIElement[] items){
        var g=new Grid{RowSpacing=gap};
        foreach(string v in heights.Split(' '))g.RowDefinitions.Add(new(){Height=v switch{"a"=>GridLength.Auto,"*"=>new(1,GridUnitType.Star),_=>new(int.Parse(v))}});
        for(int i=0;i<items.Length;i++){Grid.SetRow((FrameworkElement)items[i],i);g.Children.Add(items[i]);}
        return g;
    }
    TextBlock H1(string value)=>Text(value,24,Ink,true);
    TextBlock H2(string value)=>Text(value,18,Ink,true);
    TextBlock Note(string value)=>Text(value,12,Sub,wrap:true);
    TextBlock Centered(string value,int size=14,string? color=null,bool strong=false){
        var t=Text(value,size,color,strong);t.HorizontalAlignment=H.Center;return t;
    }
    static ScrollViewer Scroll(UIElement content)=>new(){Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    static T Wide<T>(T control) where T:Control{control.HorizontalAlignment=H.Stretch;return control;}
    Button ActionText(string label,Action click){var b=ButtonOf(Text(label,13,Accent,true),click,flat:true);b.Padding=new(6,4,6,4);return b;}
    ComboBox Choose(IEnumerable<object> options,int index,Action<int> change){
        var c=Wide(new ComboBox{ItemsSource=options.ToArray(),SelectedIndex=index,CornerRadius=new(8),MinWidth=0,MinHeight=36,Background=Paint(Raised),FontSize=14});
        c.SelectionChanged+=(_,_)=>{if(c.IsLoaded&&c.SelectedIndex>=0&&c.SelectedIndex!=index){index=c.SelectedIndex;change(index);}};return c;
    }
    TextBox Field(string value,string placeholder,Action<string> changed,bool digits=false){
        var t=new TextBox{Text=value,PlaceholderText=placeholder,MinHeight=36,MinWidth=0,CornerRadius=new(8),VerticalAlignment=V.Center,Background=Paint(Raised)};
        if(digits){t.MaxLength=5;t.BeforeTextChanging+=(_,e)=>e.Cancel=e.NewText.Any(c=>!char.IsAsciiDigit(c));}
        t.TextChanged+=(_,_)=>{if(t.IsLoaded&&t.Text!=value){value=t.Text;changed(value);}};return t;
    }
    Grid Tabs(string[] names,int selected,Action<int> change,bool line=false){
        var buttons=names.Select((name,i)=>{
            bool on=i==selected;
            var text=Centered(name,14,on?(line?Accent:Primary):Ink,on);
            var b=ButtonOf(line?Stack(5,text,new Border{Width=28,Height=3,Background=Paint(Accent,on?(byte)255:(byte)0),CornerRadius=new(2)}):text,()=>change(i),on&&!line,true);
            b.Padding=new(3,6,3,6);b.HorizontalContentAlignment=H.Center;return Wide(b);
        }).ToArray();
        var grid=Equal(3,buttons);if(!line){grid.Background=Paint(Raised);grid.Padding=new(4);grid.CornerRadius=new(9);}return grid;
    }
    string? collectionTarget;
    void Navigate(int next, ItemSummary? favorite = null)
    {
        if (!busy && pendingCatalog is { } fresh) ApplyCatalog(fresh);
        bool changed = page != next || detail;
        page=next;detail=false;search=favorite?.Item.Name ?? "";
        collectionTarget = favorite?.Item.Id;
        if (changed && !busy) SwitchPage();
        else Draw();
        if (page is 1 or 4) CheckCatalog();
    }
    void Appearance(int next,bool night){
        theme=next;dark=night;
        SetSettings(settings with{StyleKey=themes[theme].Key,Theme=dark?"Dark":"Light"});
        Draw();
    }
    void SetSettings(UserSettings next){
        if(next==settings)return;
        try{settingsService.Save(next);settings=next;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or UserFacingException){}
    }
    TextBlock? accountIdentityLabel;
    Button? privacyButton;
    Action? updatePagePrivacy;
    readonly List<(MenuFlyoutItem Option, string Uid)> accountOptions = [];
    void UpdateAccountLabels()
    {
        if (accountIdentityLabel is not null) accountIdentityLabel.Text = Identity;
        for (int i = 0; i < accountOptions.Count; i++)
        {
            var (option, uid) = accountOptions[i];
            option.Text = hide ? $"账号 {i + 1}" : uid;
        }
    }
    UIElement PrivacyButtonContent() => Row(5, Icon(hide ? "\uED1A" : "\uE7B3", Ink, 16), Text(hide ? "显示 UID" : "隐藏 UID", 12, Ink));
    void TogglePrivacy()
    {
        FinishPageEntrance();
        hide = !hide;
        SetSettings(settings with { HideUid = hide });
        UpdateAccountLabels();
        if (privacyButton is not null) privacyButton.Content = PrivacyButtonContent();
        updatePagePrivacy?.Invoke();
    }
    UIElement Seal(int size){
        if (Skin.Element is string element) return Photo(element + ".png", size);
        var g=new Grid{Height=size,Width=size};
        g.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse{Stroke=Paint(Accent),StrokeThickness=Math.Max(1,size*.01)});
        g.Children.Add(Icon("\uE713",Accent,(int)(size*.85)));return g;
    }
    readonly Dictionary<int, Border> navigationSlots = new();
    Button NavigationEntry(int i)
    {
        bool on = page == i;
        var content = Row(13, Icon(pages[i].glyph, on ? Primary : Ink, 18));
        if (!compact) content.Children.Add(Text(pages[i].title, 15, on ? Primary : Ink, on));
        var button = Wide(ButtonOf(content, () => { if (page != i || detail) Navigate(i); }, filled: on, flat: true));
        button.HorizontalContentAlignment = compact ? H.Center : Left;
        button.Padding = new(12, 0, 8, 0);
        button.Height = shortWindow ? 36 : 43;
        if (on) { button.BorderThickness = new(3, 0, 0, 0); button.BorderBrush = Paint(Skin.Trim); }
        ToolTipService.SetToolTip(button, pages[i].title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, pages[i].title);
        return button;
    }
    UIElement Sidebar(){
        var logo=Row(10,Photo("App.rounded.png",40));
        if(!compact)logo.Children.Add(Stack(0,Text("木偶",19,Ink,true),Note("祈愿分析")));
        logo.Margin=new(5,0,0,0);
        navigationSlots.Clear();
        Border Entry(int i) => navigationSlots[i] = new Border { Child = NavigationEntry(i) };
        var list=Stack(shortWindow?3:5);
        for(int i=0;i<8;i++){if(i==5){var line=Rule(Line);line.Margin=new(10,8,10,8);list.Children.Add(line);}list.Children.Add(Entry(i));}
        var bottom=Stack(10);
        if (!compact)
            bottom.Children.Add(shortWindow ? ThemePicker() : Box(Stack(8,Columns("* a",Text("主题",13,Sub),Seal(26)),ThemePicker()),Surface,12,10));
        if (!compact)
        {
            var toggle = Tool(dark ? "\uE706" : "\uE708", dark ? "切换到浅色" : "切换到深色", () => Appearance(theme, !dark));
            bottom.Children.Add(Columns("* a", Entry(8), toggle));
        }
        else bottom.Children.Add(Entry(8));
        bool portrait = !compact && File.Exists(Asset(Illustration));
        var rail=Rows("a * a",shortWindow?7:17,portrait ? ThemePortrait() : logo,Scroll(list),bottom);
        rail.Padding=new(10,portrait ? 0 : 16,10,12);
        rail.Background=Paint(RailColor);
        return new Border{Child=rail,BorderBrush=Paint(Ink,22),BorderThickness=new(0,0,1,0)};
    }
    ComboBox ThemePicker()
    {
        var items = themes.Select(t =>
        {
            var item = new ComboBoxItem { Content = Row(6, Photo(t.Portrait, 20), Text(t.Name)) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, t.Name);
            return item;
        });
        var picker = Choose(items, theme, i => Appearance(i, dark));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, "角色主题");
        return picker;
    }
    Button AccountMenu(IReadOnlyList<Account> records){
        accountIdentityLabel = Text(Identity);
        var b=ButtonOf(Columns("* a",accountIdentityLabel,Icon("\uE70D",Sub,13)),()=>{});
        b.HorizontalContentAlignment=H.Stretch;b.Width=compact?126:148;b.Background=Paint(Raised);
        var menu=new MenuFlyout();
        accountOptions.Clear();
        foreach (var id in records.Select(a => (string?)a.Uid).Prepend(null))
        {
            var option = new MenuFlyoutItem { Text = "演示档案" };
            if (id != null) accountOptions.Add((option, id));
            option.Click += (_, _) => {
                if (id == archive.Uid || busy) return;
                archive.Select(id);
                Navigate(page);
            };
            menu.Items.Add(option);
        }
        UpdateAccountLabels();
        b.Flyout=menu;return b;
    }
    UIElement Toolbar(){
        privacyButton = ButtonOf(PrivacyButtonContent(), TogglePrivacy, flat: true);
        privacyButton.Padding = new(8, 6, 8, 6);
        ToolTipService.SetToolTip(privacyButton, "仅显示或隐藏 UID，不刷新祈愿记录");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(privacyButton, "仅显示或隐藏 UID，不刷新祈愿记录");
        var records=archive.Db.GetAccounts();
        var accounts=Row(4,AccountMenu(records),privacyButton);
        var info=compact?null:Stack(2,Text($"{records.Count} 个账号 · 当前{(archive.Uid==null?"演示":"账号")} {archive.Rows.Count:N0} 条记录",12,Sub),
            Text(archive.Uid==null?"演示档案 · 仅内存，不写入本地档案":$"最近写入 {records.FirstOrDefault(a=>a.Uid==archive.Uid)?.LastUpdated:yyyy-MM-dd HH:mm}",12,Sub));
        var refresh=ButtonOf(Connected?"刷新当前账号":"登录米游社获取",Connected?()=>RefreshSaved():Login,true);
        Button ActionButton(string glyph,string label,Action action){
            if(compact)return Tool(glyph,label,action);
            var b=ButtonOf(Row(6,Icon(glyph,Ink,15),Text(label)),action,flat:true);b.Padding=new(7,7,7,7);return b;
        }
        var export=ActionButton("\uE898","导出 UIGF",Export);export.IsEnabled=archive.Uid!=null;
        var clear=Tool("\uE74D","清空账号，操作前备份并确认完整 UID",Clear);clear.IsEnabled=archive.Uid!=null;
        var actions=Row(4,refresh,ActionButton("\uE7FC","从游戏获取",Sync),ActionButton("\uE71B","URL",Url),
            new Border{Width=1,Height=20,Background=Paint(Line)},ActionButton("\uE896","导入 UIGF",Import),export,clear);
        return GridOf("a * a",10,accounts,(UIElement?)info??new Border(),actions);
    }
    Action? resizeViewport;
    Grid BuildPage()
    {
        resizeViewport?.Invoke();
        updatePagePrivacy = null;
        privacyButton = null;
        accountIdentityLabel = null;
        accountOptions.Clear();
        UIElement main=detail?Details():page switch{0=>Home(),1=>History(),2=>Collection("角色"),3=>Collection("武器"),4=>Countdown(),5=>Plan(),6=>Reference(),7=>Personal(),_=>Settings()};
        bool toolbar=!detail&&page!=1;
        var status=Text("本地数据已就绪 · 无遥测，无云端同步。",12,Sub);
        var content=toolbar && page==0 && shortWindow ? Rows("a *",6,Toolbar(),main)
            : toolbar?Rows("a * a",11,Toolbar(),main,status):Rows("* a",9,main,status);
        content.Padding=new(22,toolbar?16:10,12,9);
        return content;
    }

    void Draw(){
        CancelPageTransition();
        displayedPage = page;
        root.Children.Clear();
        root.RequestedTheme=dark?ElementTheme.Dark:ElementTheme.Light;
        AppWindow.TitleBar.ButtonForegroundColor=ColorOf(Ink);
        AppWindow.TitleBar.BackgroundColor=AppWindow.TitleBar.ButtonBackgroundColor=ColorOf(CanvasColor);
        AppWindow.TitleBar.ForegroundColor=ColorOf(Ink);
        root.Background=Paint(CanvasColor);
        if (profileError != null) { ShowProfileError(); return; }
        if (guideStep >= 0) { DrawGuide(); return; }
        var background=new Grid{Background=Paint(CanvasColor)};
        if (Skin.Key == "Gear") background.Background = TeaBackdrop();
        else
        {
            var glow=new Grid{Width=880,Height=880,Margin=new(0,-320,-290,0),HorizontalAlignment=Right,VerticalAlignment=Top,IsHitTestVisible=false};
            var halo=new RadialGradientBrush();
            halo.GradientStops.Add(new(){Color=ColorOf(Skin.Trim,22)});halo.GradientStops.Add(new(){Offset=1,Color=ColorOf(Skin.Trim,0)});
            glow.Background=halo;var ring=(FrameworkElement)Seal(218);ring.Opacity=.11;glow.Children.Add(ring);background.Children.Add(glow);
        }
        resizeViewport = null;
        pageHost = new Grid();
        pageHost.Children.Add(BuildPage());
        var layout=Columns(compact?"80 *":"176 *",Sidebar(),pageHost);
        background.Children.Add(layout);
        var container=new ScrollViewer{Content=background,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        void Size()
        {
            background.Width = Math.Max(page == 7 ? 820 : 1040, root.ActualWidth);
            background.Height = Math.Max(page == 7 ? 460 : 548, root.ActualHeight);
        }
        resizeViewport = Size;
        Size();
        container.SizeChanged += (_, _) => Size();
        root.Children.Add(container);
    }
}
