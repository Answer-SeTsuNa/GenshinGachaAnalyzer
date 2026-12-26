using Microsoft.UI.Xaml.Media.Animation;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    UIElement Personal()
    {
        var report = new PersonalAnalysisService(archive.Catalog).Analyze(archive.Rows, DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);
        string Number(int? value, string suffix = "") => value is { } n ? n.ToString("N0") + suffix : "暂无数据";
        string Average(double? value) => value is { } n ? n.ToString("F1") + " 抽" : "暂无数据";
        var metrics = new[]
        {
            ("\uE734", "档案总抽数", report.Total.ToString("N0"), "当前档案中保存的全部记录"),
            ("\uE735", "五星相遇", report.Gold.ToString("N0"), "包含五星角色和武器"),
            ("\uE77B", "UP 角色平均抽数", Average(report.CharacterUpAverage), "包含中间的非 UP"),
            ("\uE7FC", "UP 武器平均抽数", Average(report.WeaponUpAverage), "不代表定轨结果"),
            ("\uE945", "已知小保底最多连歪", Number(report.ConsecutiveLosses, " 次"), "角色池大保底不打断连歪"),
            ("\uE917", "记录内最长空档", Number(report.LongestGap, " 天"), "两次活动祈愿之间的空白天数"),
            ("\uE823", "距最后活动祈愿", Number(report.CurrentGap, " 天"), "从上次活动祈愿算到今天"),
            ("\uE787", "留下足迹的日子", Number(report.ActiveDays, " 天"), "有活动祈愿记录的天数")
        };
        var cards = metrics.Select(m => Card(Stack(6, Row(8, Icon(m.Item1, Accent, 16), Text(m.Item2, 13, Sub)), Text(m.Item3, 25, Ink, true), Note(m.Item4)), 14)).ToArray();
        var metricGrid = new Grid { RowSpacing = 10, ColumnSpacing = 10 };
        foreach (var card in cards) metricGrid.Children.Add(card);
        void ArrangeMetrics(double width)
        {
            int columns = width < 860 ? 2 : 4;
            if (metricGrid.ColumnDefinitions.Count == columns) return;
            metricGrid.ColumnDefinitions.Clear();
            metricGrid.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) metricGrid.ColumnDefinitions.Add(new());
            for (int i = 0; i < cards.Length; i++)
            {
                if (i % columns == 0) metricGrid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Grid.SetColumn(cards[i], i % columns);
                Grid.SetRow(cards[i], i / columns);
            }
        }
        ArrangeMetrics(pageHost.ActualWidth - 34);
        metricGrid.SizeChanged += (_, e) => ArrangeMetrics(e.NewSize.Width);
        var identity = Text(Identity, 18, Accent, true);
        updatePagePrivacy = () => identity.Text = Identity;
        var range = report.First is { } first
            ? $"{first:yyyy-MM-dd} — {report.Last:yyyy-MM-dd}   ·   仅统计当前档案中保存的记录"
            : "还没有祈愿记录";
        var emblem = Seal(shortWindow ? 74 : 120);
        emblem.Opacity = .65;
        var header = Card(Columns("3* *",
            Stack(7, H1("我的星轨"), identity, Text(range, 14, Sub, wrap: true)), emblem), shortWindow ? 14 : 24);
        var pools = PoolCatalog.MainPools.Select(pool =>
        {
            int count = archive.Rows.Count(r => r.PoolType == pool.Type);
            return Card(Stack(6, Text(pool.Name, 14, Sub), Text($"{count:N0} 抽", 22, Ink, true)));
        }).ToArray();

        return Scroll(Stack(16, header, metricGrid, MonthlyFootprints(report.Months), Equal(10, pools), Favorites()));
    }

    UIElement Favorites()
    {
        var favorites = Catalog.Summarize(archive.Rows.Where(r => Catalog.Resolve(r).Rank == "5")).Take(12).ToArray();
        void Open(ItemSummary item)
        {
            if (item.Item.Kind is "角色" or "武器")
                Navigate(item.Item.Kind == "角色" ? 2 : 3, item);
            else
                Run(() => Popup(item.Item.Name, RecordTable(item.Records)));
        }
        var export = ButtonOf("导出备份", Export);
        export.IsEnabled = archive.Uid != null;
        ToolTipService.SetToolTip(export, "导出当前账号的 UIGF 祈愿记录");
        return Card(Stack(14, Columns("* a", H2("相遇最多的五星"), Note("点击查看获取记录")),
            favorites.Length == 0 ? Note("还没有五星记录") : Wrap(favorites.Select(f => CollectionTile(f, Open)), 103, 12),
            Note("仅统计已保存的记录。没有记录的月份可能缺少数据，无法确定当时是否抽过卡。"),
            Row(12, ButtonOf("数据目录", OpenDataFolder), export, ButtonOf("外观与设置", () => Navigate(8)))), 20);
    }

    bool excludeStandard = true;
    UIElement MonthlyFootprints(IReadOnlyList<MonthlyDraws> activity)
    {
        var filter = ThemedSwitch(excludeStandard);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(filter, "过滤常驻");
        var chart = new Border();
        var summary = Note("");
        var scope = Note("");
        var readout = Text("", 14, Accent, true);
        void Refresh()
        {
            readout.Text = "";
            excludeStandard = filter.IsOn;
            var months = excludeStandard ? activity : PersonalAnalysisService.ByMonth(archive.Rows, true);
            chart.Child = months.Count == 0
                ? Centered(excludeStandard ? "暂无活动祈愿记录，可关闭「过滤常驻」查看常驻记录" : "暂无祈愿记录", 14, Sub)
                : MonthChart(months, readout);
            scope.Text = excludeStandard ? "仅统计角色、武器与集录祈愿" : "统计角色、武器、集录与常驻祈愿";
            summary.Text = months.MaxBy(m => m.Count) is { } peak
                ? $"共 {months.Sum(m => m.Count):N0} 抽    ·    单月最高 {peak.Month}  /  {peak.Count:N0} 抽" : "";
        }
        filter.Toggled += (_, _) => Refresh();
        Refresh();
        return Card(Stack(12,
            GridOf("a * a", 18, Row(9, Icon("\uE787", Accent, 19), H2("每月祈愿足迹")), readout,
                Row(8, Icon("\uE71C", Sub, 14), Text("过滤常驻", 13), filter)),
            chart, Columns("* a", scope, summary)), 18);
    }

    sealed record MonthColumn(MonthlyDraws Data, Border Highlight, Border Bar, TextBlock Value,
        TextBlock Month, TextBlock Readout, string Summary)
    {
        public Storyboard? Motion { get; set; }
    }

    void HighlightMonth(MonthColumn item, bool active)
    {
        if (active) item.Readout.Text = item.Summary;
        else if (item.Readout.Text == item.Summary) item.Readout.Text = "";
        item.Value.Foreground = Paint(active ? Accent : Ink);
        item.Month.Foreground = Paint(active ? Accent : Sub);

        // 柱高对应纵轴刻度，悬停时只调整宽度。
        var scale = (ScaleTransform)item.Bar.RenderTransform;
        var lift = (TranslateTransform)item.Value.RenderTransform;
        double opacity = item.Highlight.Opacity, width = scale.ScaleX, y = lift.Y;
        item.Motion?.Stop();
        item.Highlight.Opacity = active ? 1 : 0;
        scale.ScaleX = active ? 1.18 : 1;
        lift.Y = active ? -3 : 0;
        if (!systemUi.AnimationsEnabled) return;
        int duration = active ? 150 : 190;
        var motion = item.Motion = new Storyboard { FillBehavior = FillBehavior.Stop };
        Animate(motion, item.Highlight, "Opacity", opacity, item.Highlight.Opacity, duration);
        Animate(motion, scale, "ScaleX", width, scale.ScaleX, duration);
        Animate(motion, lift, "Y", y, lift.Y, duration);
        motion.Begin();
    }

    UIElement MonthChart(IReadOnlyList<MonthlyDraws> months, TextBlock readout)
    {
        const int plotHeight = 170, baseline = 195;
        var peak = months.Max(m => m.Count);
        var total = months.Sum(m => m.Count);
        int step = (int)Math.Ceiling(peak / 5d);
        int ticks = (int)Math.Ceiling((double)peak / step);
        var axis = new Canvas();
        var plot = new Canvas { Height = baseline + 32 };
        var lines = new List<Border>();
        for (int i = 0; i <= ticks; i++)
        {
            double y = baseline - plotHeight * (double)i / ticks;
            var label = Text($"{step * i:N0}", 12, Sub);
            label.Width = 56;
            label.TextAlignment = TextAlignment.Right;
            Canvas.SetTop(label, y - 9);
            axis.Children.Add(label);
            var line = Rule(Line);
            Canvas.SetTop(line, y);
            lines.Add(line);
            plot.Children.Add(line);
        }
        var bars = months.Select(m =>
        {
            var height = Math.Max(2, plotHeight * (double)m.Count / (ticks * step));
            var bar = new Border
            {
                Height = height, Background = Paint(Accent), CornerRadius = new(4, 4, 0, 0),
                VerticalAlignment = Bottom, Margin = new(0, 0, 0, plot.Height - baseline),
                RenderTransform = new ScaleTransform(), RenderTransformOrigin = new(.5, 1)
            };
            var value = Centered($"{m.Count:N0}", 12, Ink);
            value.RenderTransform = new TranslateTransform();
            var month = Centered(m.Month, 11, Sub);
            var highlight = new Border { Background = Paint(Accent, 32), CornerRadius = new(7), Opacity = 0 };
            var share = 100d * m.Count / total;
            var fraction = share < .05 ? "<0.1%" : $"{share:F1}%";
            var summary = $"{m.Month}   ·   {m.Count:N0} 抽   ·   占图中总抽数 {fraction}";
            var item = new MonthColumn(m, highlight, bar, value, month, readout, summary);
            var column = new Grid { Height = plot.Height, Background = Paint(Surface, 0), Tag = item };
            column.Children.Add(highlight);
            column.Children.Add(bar);
            column.PointerEntered += (_, _) => HighlightMonth(item, true);
            column.PointerExited += (_, _) => HighlightMonth(item, false);
            column.PointerCanceled += (_, _) => HighlightMonth(item, false);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(column, summary);
            plot.Children.Add(column);
            foreach (var text in new[] { value, month })
            {
                text.Width = 56;
                text.TextAlignment = TextAlignment.Center;
                text.IsHitTestVisible = false;
                plot.Children.Add(text);
            }
            Canvas.SetTop(month, baseline + 7);
            Canvas.SetTop(value, baseline - height - 22);
            return (column, bar, value, month);
        }).ToArray();
        // Keep every bar visible across multiple years. Thin out labels, never the data.
        plot.SizeChanged += (_, e) =>
        {
            double width = e.NewSize.Width;
            if (width <= 0) return;
            foreach (var line in lines) line.Width = width;
            double cell = width / bars.Length;
            int every = Math.Max(1, (int)Math.Ceiling(58 / cell));
            for (int i = 0; i < bars.Length; i++)
            {
                var (column, bar, value, month) = bars[i];
                column.Width = cell;
                bar.Width = Math.Min(32, cell * .68);
                Canvas.SetLeft(column, cell * i);
                double left = cell * (i + .5) - 28;
                Canvas.SetLeft(value, left);
                Canvas.SetLeft(month, Math.Clamp(left, 0, Math.Max(0, width - 56)));
                value.Visibility = cell >= 40 ? Visibility.Visible : Visibility.Collapsed;
                month.Visibility = (bars.Length - 1 - i) % every == 0 && (left >= 0 || i == bars.Length - 1)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        };
        return GridOf("56 *", 12, axis, plot);
    }
}
