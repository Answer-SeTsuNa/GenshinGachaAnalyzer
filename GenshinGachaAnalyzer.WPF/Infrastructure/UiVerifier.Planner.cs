using System.Net.Http;
using System.Windows.Controls;
using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WPF.ViewModels;
using GenshinGachaAnalyzer.WPF.Views;

namespace GenshinGachaAnalyzer.WPF.Infrastructure;

internal static partial class UiVerifier
{
    private static async Task VerifyPlannerAsync(MainWindow window, MainViewModel original, string output)
    {
        var root = Path.Combine(output,"planner");
        var db = new DatabaseService(Path.Combine(root,"gacha.db"));
        db.Initialize();
        using var client = new HttpClient(new SyntheticFetchHandler(() => throw new InvalidOperationException("离线规划不应联网")));
        var vm = new MainViewModel(db,new(),new(new CatalogBannerProvider()),new(client),new(Path.Combine(root,"settings.json")),
            new SyntheticFetchDialogs(),null);
        const string uid = "100000001", other = "200000002";
        var rows = new List<GachaRecord>();
        void Add(string account, string pool, string item, int count)
        {
            for (int i=1;i<=count;i++)
            {
                int n = rows.Count+1;
                string id = i == count ? item : i % 10 == 0 ? "10000032" : "11301";
                var resolved = vm.Catalog.Resolve(id);
                rows.Add(new() { Uid=account, Id=n.ToString(), Time=new DateTime(2026,9,25).AddSeconds(n), GachaType=pool,
                    ItemId=id, Name=resolved.Name, RankType=resolved.Rank, ItemType=resolved.Kind, Source="UIGF导入", Count="1" });
            }
        }
        foreach (var a in new[]{uid, other})
        {
            Add(a,"301","10000143",38);
            Add(a,"301","11301",5);
            Add(a,"400","10000140",a==uid?51:20);
            for (int i=0;i<3;i++)
            {
                Add(a,"400","10000016",73-i);
                Add(a,"400","10000140",a==uid ? 74-i : 50-i);
            }
            Add(a,"400","11301",3);
        }
        db.Insert(rows);
        double width = window.Width, height = window.Height;
        try
        {
            window.Width = 1450; window.Height = 1000;
            window.DataContext = vm;
            vm.ShowSection("概率速查"); await vm.NavigationReady;
            if (vm.CurrentPage is not ProbabilityViewModel table || table.Rows.Count != 7 || table.Rows.Any(r => r.Values.Count != 7))
                throw new InvalidOperationException("速查表依赖账号。");
            await vm.InitializeAsync();
            vm.ShowSection("概率速查"); await vm.NavigationReady;
            if (vm.CurrentPage != table || table.Required != 253 || table.Band != "50%～75%")
                throw new InvalidOperationException("0命1精默认档位错误。");
            await RenderAsync(window, Path.Combine(output, "19-probability.png"));
            var view = Descendants<ProbabilityView>(window).First(v => v.IsVisible);
            if (!view.FullTable.IsVisible) throw new InvalidOperationException("完整表应默认展开。");
            void Pick(System.Windows.DependencyObject picker, int index)
            {
                window.UpdateLayout();
                var button = Descendants<Button>(picker).Single(b => b.DataContext is ProbabilityChoice item && item.Index == index);
                button.Command.Execute(button.CommandParameter);
            }
            view.FateInput.Text = "400";
            if (view.RefundSwitch.IsChecked == true || view.RefundNote.IsVisible || Descendants<TextBox>(view).Count() != 1)
                throw new InvalidOperationException("预算应只填写抽数，八六折默认关闭。");
            Pick(view.ConstellationPicker, 2);
            Pick(view.ChancePicker, 2);
            if (table.Required != 361 || table.Band != "50%～75%" || !table.Gap.Contains("39 抽"))
                throw new InvalidOperationException("预算或命座联动错误。");
            Pick(view.ChancePicker, 4);
            if (table.Required != 458 || table.Band != "50%～75%" || !table.Gap.Contains("58 抽") || !table.Total.Contains("自备 400 抽"))
                throw new InvalidOperationException("切换概率应只更新目标，不得改变当前预算和概率。");
            await RenderAsync(window, Path.Combine(output, "19-budget.png"));
            void CheckSwitch(bool enabled)
            {
                var toggle = view.RefundSwitch;
                var track = (Border)toggle.Template.FindName("Track", toggle);
                var thumb = (System.Windows.Shapes.Ellipse)toggle.Template.FindName("Thumb", toggle);
                var left = thumb.TranslatePoint(new System.Windows.Point(), track).X;
                var right = track.ActualWidth - left - thumb.ActualWidth;
                var edge = track.TranslatePoint(new System.Windows.Point(), toggle).X + track.ActualWidth;
                if (track.ActualWidth < 37 || Math.Min(left, right) < 2 || edge > toggle.ActualWidth + .5 ||
                    enabled != (left > right))
                    throw new InvalidOperationException($"八六折开关位置错误 {left:F1}/{right:F1}, {edge:F1}/{toggle.ActualWidth:F1}");
            }
            CheckSwitch(false);
            view.RefundSwitch.IsChecked = true;
            view.RefundHelp.IsChecked = true;
            await Task.Delay(200);
            CheckSwitch(true);
            await RenderAsync(window, Path.Combine(output, "19-refund.png"));
            if (!table.Refund || table.Fates != "400" || table.Required != 394 || !table.Gap.Contains("6 抽") ||
                table.Band != "90%～95%" || table.Rows.Single(r => r.Target.IsSelected).Values[4].Pulls != 394 ||
                table.Options.Single(o => o.IsSelected).Amount != "394 抽" || !view.RefundNote.IsVisible)
                throw new InvalidOperationException("八六折、说明或表格联动错误。");
            view.RefundHelp.IsChecked = false;
            view.RefundSwitch.IsChecked = false;
            if (table.Required != 458 || table.Band != "50%～75%" || view.RefundNote.IsVisible)
                throw new InvalidOperationException("关闭八六折后未还原。");
            view.MainScroll.ScrollToBottom();
            await RenderAsync(window, Path.Combine(output, "19-table.png"));
            var buttons = Descendants<Button>(view.FullTable).ToArray();
            if (buttons.Length != 7 || buttons.Any(b => b.Command != table.ChangeConstellation || Grid.GetColumn(b) != 0) ||
                !buttons.Select(b => b.CommandParameter).SequenceEqual(table.Rows.Select(r => r.Target)) ||
                table.Rows.Single(r => r.Target.IsSelected).Target.Index != 2)
                throw new InvalidOperationException("表格只能通过最左列的七个目标切换命座。");
            Pick(view.FullTable, 6);
            if (table.Required != 860 || table.Refinement != 1 || !table.Total.Contains("自备 400 抽") ||
                table.Band != "< 10%" || !table.TableGuide.Contains("还差 460 抽") || !table.Chances[4].IsSelected)
                throw new InvalidOperationException("选行后应保留专武、预算和目标概率，并更新缺口。");
            table.ToggleTable.Execute(null);
            if (view.FullTable.IsVisible) throw new InvalidOperationException("收起完整表失败。");
            table.ToggleTable.Execute(null);
            view.MainScroll.ScrollToTop();
            Pick(view.WeaponPicker, 0);
            Pick(view.ChancePicker, 2);
            table.Fates = "636";
            if (table.Required != 637 || table.Gap != "还差 1 抽" || table.Band != "25%～50%")
                throw new InvalidOperationException("缺口错误。");
            table.Fates = "637";
            if (table.Band != "50%～75%" || !table.Gap.Contains("刚好")) throw new InvalidOperationException("边界错误。");
            await RenderAsync(window, Path.Combine(output, "19-character.png"));
            table.Select.Execute(table.Options.Single(o => o.Target.Refinement == 5));
            if (table.Required != 1069 || table.Band != "< 10%") throw new InvalidOperationException("满命满精对比错误。");
            Pick(view.ChancePicker, 6);
            table.Fates = "1360";
            if (table.Band != "95%～99%" || table.Gap != "还差 1 抽") throw new InvalidOperationException("最高档下界错误。");
            table.Fates = "1361";
            if (table.Required != 1361 || table.Band != "≥ 99%") throw new InvalidOperationException("最高档错误。");
            await RenderAsync(window, Path.Combine(output, "19-full.png"));
            table.ToggleSource.Execute(null);
            await RenderAsync(window, Path.Combine(output, "19-original.png"));
            if (view.Poster.Source is not System.Windows.Media.Imaging.BitmapSource { PixelWidth: 3870, PixelHeight: 5587 })
                throw new InvalidOperationException("原图未载入。");
            if (view.Original.VerticalOffset < view.Poster.ActualHeight * .5)
                throw new InvalidOperationException("精 5 对照未定位到原图下半部。");
            view.Zoom.Value = 1.5;
            if (view.Poster.Width <= view.Original.ActualWidth) throw new InvalidOperationException("缩放无效。");
            table.ToggleSource.Execute(null);
            if (table.Required != 1361 || view.Poster.Source != null) throw new InvalidOperationException("返回速查表失败。");
            table.Fates = "-1";
            if (table.Band != "—") throw new InvalidOperationException("无效预算仍显示概率。");
            table.Reset.Execute(null);
            if (table.Band != "0%") throw new InvalidOperationException("清空预算无效。");
            table.Fates = "900";
            window.Width = 1120; window.Height = 620;
            await RenderAsync(window, Path.Combine(output, "19-probability-small.png"));
            view.MainScroll.ScrollToBottom();
            await RenderAsync(window, Path.Combine(output, "19-table-small.png"));
            window.Width = 1450; window.Height = 1000;
            vm.ShowSection("祈愿规划"); await vm.NavigationReady;
            if (vm.CurrentPage is not PlannerViewModel planner) throw new InvalidOperationException("规划未能载入。" + vm.Status);
            if (planner.Target.Id != "10000140" || planner.Start != 4 || planner.Pity != "3" || planner.Result != "40.06%" ||
                !planner.Official.Contains("下一金触发明光") || !planner.RiskNote.Contains("37.39%"))
                throw new InvalidOperationException("规划初始状态有误：" + planner.PlanContext + planner.Pity + planner.Result + planner.Official);
            await RenderAsync(window, Path.Combine(output, "18-budget.png"));
            planner.Save.Execute(null);
            if (db.LoadPlan(uid)?.Budget != 230) throw new InvalidOperationException("未保存计划。");
            planner.Start = 5; planner.Pity = "0"; planner.Mode = 4; planner.Budget = "180";
            var viewer = Descendants<PlannerView>(window).First(v => v.IsVisible).Scroller;
            viewer.ScrollToVerticalOffset(420);
            await RenderAsync(window, Path.Combine(output, "18-branch.png"));
            var loss = planner.Branches.Single(b => b.Outcome.Contains("歪"));
            if (loss.Chance != "17.77%") throw new InvalidOperationException("歪后分支概率异常。");
            var button = Descendants<Button>(window).Single(b => ReferenceEquals(b.DataContext, loss) && b.IsVisible);
            if (!button.IsEnabled || button.Command == null) throw new InvalidOperationException("模拟按钮不可点击。");
            button.Command.Execute(button.CommandParameter);
            if (planner.CanEdit || planner.Budget != "105" || planner.Result != "17.77%" || planner.Branches.Single().Chance != "9.04%")
                throw new InvalidOperationException("推演未正确扣减预算。");
            planner.Undo.Execute(null);
            if (planner.Budget != "180" || !planner.CanEdit) throw new InvalidOperationException("未退回原状态。");
            planner.Reset.Execute(null);
            planner.Budget = "230";
            viewer.ScrollToTop();
            planner.Show("命座复盘");
            planner.CompareAccount = planner.CompareAccounts.Single(a => a.Uid == other);
            await planner.ComparisonReady;
            if (planner.ReviewResult?.Carry != 5 || planner.ReviewResult.Pulls != 491 || !planner.Comparison.Contains("前者减后者"))
                throw new InvalidOperationException("命座复盘未包含跨池垫抽或无法跨 UID 对比。" + planner.ReviewResult?.Pulls + planner.Comparison);
            await RenderAsync(window, Path.Combine(output, "18-review.png"));
            viewer.ScrollToBottom();
            await RenderAsync(window, Path.Combine(output, "18-compare.png"));
            viewer.ScrollToTop();
            planner.First = 1;
            if (planner.ReviewResult.Pulls != 435) throw new InvalidOperationException("复盘区间错误。");
            planner.Show("明光记录");
            await RenderAsync(window, Path.Combine(output, "18-radiance.png"));
            var mark = Descendants<ComboBox>(window).First(box => box.DataContext is AnimationRow && box.IsVisible && box.IsEnabled);
            mark.SelectedIndex = 2;
            await Task.Delay(100);
            if (db.AnimationNotes(uid).Count != 1 || db.AnimationNotes(other).Count != 0) throw new InvalidOperationException("未能保存个人动画标记。");
            planner.Animations.First(a => a.Selected == 2).Selected = 0;
            if (db.AnimationNotes(uid).Count != 0 || !db.GetRecords(uid).SequenceEqual(rows.Where(r=>r.Uid==uid)))
                throw new InvalidOperationException("标注影响了原始档案。");
            planner.Show("预算推演");
            window.Width = 1120; window.Height = 650;
            await RenderAsync(window, Path.Combine(output, "18-narrow.png"));
            planner.Target = planner.Targets[0];
            await RenderAsync(window, Path.Combine(output, "18-start.png"));
            planner.Budget = "";
            if (planner.HasResult || planner.Save.CanExecute(null)) throw new InvalidOperationException("空预算仍有结果。");
            planner.Budget = "0";
            if (planner.Result != "0%") throw new InvalidOperationException("零预算错误。");
            planner.Mode = 5; planner.CounterA = "2"; planner.CounterB = "8"; planner.Budget = "230";
            if (planner.Outlook?.NextUp != .625 || planner.Outlook.NextCapture != .25) throw new InvalidOperationException("手动计数试算错误。");
            planner.CounterA = "5";
            if (planner.HasResult) throw new InvalidOperationException("不合法的模型参数仍可计算。");
            planner.Reset.Execute(null);
            vm.ShowSection("角色"); await vm.NavigationReady;
            var collection = (CollectionViewModel)vm.CurrentPage!;
            var selected = collection.Sections.SelectMany(s => s.Items).First(i => i.Id == "10000143");
            collection.SelectItemCommand.Execute(selected);
            collection.ReviewRoleCommand.Execute(null); await vm.NavigationReady;
            if (vm.CurrentPage != planner || !planner.IsReview || planner.Role?.Id != "10000143")
                throw new InvalidOperationException("角色页未跳转到对应的命座复盘。");
            File.WriteAllText(Path.Combine(output,"planner-verification.txt"),
                "合成账号验证通过。3命垫3抽、模型明光、230抽到6命 40.06%，前10抽改投其他池后 37.39%。预算分支、撤回、跨UID对比、垫抽、按命座区间与动画标记通过。");
        }
        finally { window.DataContext = original; window.Width = width; window.Height = height; }
    }
}
