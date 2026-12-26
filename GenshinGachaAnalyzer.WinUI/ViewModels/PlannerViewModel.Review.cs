using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WinUI.Infrastructure;

namespace GenshinGachaAnalyzer.WinUI.ViewModels;

public sealed record JourneyRow(string Stage, string Period, string Golds, string Count, string Total,
    string Luck, string Note, string Expected);

public sealed class AnimationRow(RadianceGold gold, WishItem item, int mark, Action<string,int> update)
    : ItemDisplayViewModel(item)
{
    public string Date => $"{gold.Record.Time:yyyy-MM-dd} · {gold.Record.GachaType}";
    public string Interval => (gold.PullsKnown ? "" : "已见 ") + gold.Pulls + " 抽";
    public string Outcome => gold.IsUp switch
    {
        false => "歪了", null => "归属未知", _ when gold.GuaranteeProbability >= 1 - 1e-12 => "大保底",
        _ when gold.GuaranteeProbability > 0 => "UP · 保底不明", _ => "小保底 UP"
    };
    public bool Editable => gold.IsUp == true || mark != 0;
    public string Capture => gold.IsUp == true && gold.CaptureProbability is double p ? PlannerViewModel.Percent(p) : "—";
    public string State => PlannerViewModel.Describe(gold.After);
    public string Transition => $"抽前  {PlannerViewModel.Describe(gold.Before)}\n抽后  {State}";
    public string[] Options { get; } = ["不记得", "看到明光", "没有明光"];
    public int Selected
    {
        get => mark;
        set { if (value >= 0 && value != mark) update(gold.Record.Id,value); }
    }
}

public sealed partial class PlannerViewModel
{
    private PlannerTarget? _role, _compare;
    private AccountOption? _compareAccount;
    private int _first, _last, _compareRevision;
    private IReadOnlyList<CharacterCycle> _compareCycles = [];
    private RadianceReport? _compareReport;
    public IReadOnlyList<PlannerTarget> Roles { get; private set; } = [];
    public bool HasRoles => Roles.Count > 0;
    public PlannerTarget? Role
    {
        get => _role;
        set
        {
            if (value == null || !Set(ref _role, value)) return;
            _first = 0; _last = Math.Min(value.Copies,7)-1;
            Raise(nameof(Stages)); Raise(nameof(First)); Raise(nameof(Last)); Raise(nameof(ReviewIcon));
            Review();
        }
    }
    public ItemDisplayViewModel? ReviewIcon => Role == null ? null : new(Shell.Catalog.Resolve(Role.Id));
    public string[] Stages => Goals.Take(Math.Min(Role?.Copies ?? 0,7)).ToArray();
    public int First { get => _first; set { if (value >= 0 && Set(ref _first,value)) { if (_last < value) Last = value; else Review(); } } }
    public int Last { get => _last; set { if (value >= 0 && Set(ref _last,value)) { if (_first > value) First = value; else Review(); } } }
    public IReadOnlyList<AccountOption> CompareAccounts { get; private set; } = [];
    public AccountOption? CompareAccount
    {
        get => _compareAccount;
        set { if (value?.Uid != null && Set(ref _compareAccount,value)) ComparisonReady = ChangeComparisonAsync(value.Uid); }
    }
    internal Task ComparisonReady { get; private set; } = Task.CompletedTask;
    public IReadOnlyList<PlannerTarget> CompareRoles { get; private set; } = [];
    public PlannerTarget? CompareRole { get => _compare; set { if (value != null && Set(ref _compare,value)) Compare(); } }
    public string Comparison { get; private set; } = "";
    public string ReviewNote { get; private set; } = "";
    public string Insight { get; private set; } = "";
    public string Rewards { get; private set; } = "";
    public string Grouping { get; private set; } = "";
    public IReadOnlyList<JourneyRow> Rows { get; private set; } = [];
    public IReadOnlyList<PlanTile> Summary { get; private set; } = [];
    public JourneyReview? ReviewResult { get; private set; }
    public string Official { get; private set; } = "";
    public string Model { get; private set; } = "";
    public string HistoryNote => _report.Note;
    public bool HasConflict => _report.HasConflict;
    public string ConflictNotice => "有动画标记和历史或模型不相容。该段暂按未标注推演，可改回“不记得”重新核对。";
    public string MarkNote { get; private set; } = "";
    public IReadOnlyList<AnimationRow> Animations { get; private set; } = [];
    public bool HasAnimations => Animations.Count > 0;

    private void InitializeReview(IReadOnlyList<Account> accounts, IReadOnlyList<PlannerTarget> roles)
    {
        Roles = roles;
        _role = roles.FirstOrDefault();
        _last = Math.Max(0, Stages.Length-1);
        CompareAccounts = accounts.Select(a => new AccountOption(a.Uid, Shell.HideUid)).ToArray();
        _compareAccount = CompareAccounts.FirstOrDefault(a => a.Uid == _uid);
        _compareCycles = _cycles;
        _compareReport = _report;
        CompareRoles = roles;
        _compare = roles.FirstOrDefault(t => t.Id != _role?.Id && t.Copies == _role?.Copies) ?? roles.Skip(1).FirstOrDefault() ?? _role;
        Review();
    }
    public void UpdatePrivacy()
    {
        foreach (var account in CompareAccounts) account.HideUid = Shell.HideUid;
        Raise(nameof(CompareAccount));
    }
    private async Task ChangeComparisonAsync(string uid)
    {
        int revision = ++_compareRevision;
        _compare = null;
        CompareRoles = [];
        Raise(nameof(CompareRoles)); Raise(nameof(CompareRole));
        Comparison = "正在读取对比账号的角色祈愿…"; Raise(nameof(Comparison));
        try
        {
            var data = uid == _uid ? (_cycles,_report) : await Task.Run(() =>
            {
                var records = _db.GetRecords(uid);
                return (CharacterJourney.Build(records,Shell.Catalog), RadianceHistory.Analyze(records,Shell.Catalog,_db.AnimationNotes(uid)));
            });
            if (revision != _compareRevision) return;
            (_compareCycles,_compareReport) = data;
            CompareRoles = _compareCycles.Reverse().GroupBy(c => c.ItemId).Select(g => new PlannerTarget(g.Key,g.First().Name,g.Count())).ToArray();
            _compare = CompareRoles.FirstOrDefault(t => t.Id == Role?.Id) ?? CompareRoles.FirstOrDefault(t => t.Copies >= Last + 1) ?? CompareRoles.FirstOrDefault();
            Raise(nameof(CompareRoles)); Raise(nameof(CompareRole)); Compare();
        }
        catch (Exception e) { if (revision == _compareRevision) { Comparison = "对比档案读取失败。"; Raise(nameof(Comparison)); Shell.ReportError(e); } }
    }
    private static string RankText(JourneyPoint p) => p.AtMost is not double a || p.AtLeast is not double b ?
        "暂不计算" : (a <= b ? "前 " + Percent(a) : "后 " + Percent(b)) + (p.AssumedStart ? "*" : "");

    private void Review()
    {
        if (Role == null || First > Last || Last >= Stages.Length) return;
        var review = ReviewResult = JourneyReview.Build(_cycles,_report,Role.Id,First,Last-First+1);
        var last = review.Points[^1];
        var cycles = review.Points.Select(p => p.Cycle).ToArray();
        var mark = review.Reliable ? "" : "已见 ";
        Summary = [
            new("含垫抽总成本", $"{mark}{review.Pulls} 抽", $"其中跨池或跨期 {review.Carry} 抽"),
            new("出金速度", $"{(double)review.Pulls/review.Golds:F1} 抽", $"{review.Golds} 个五星 · 歪 {review.Lost} 次"),
            new("模型分位", RankText(last), last.Expected.HasValue ? $"同起点平均 {last.Expected:F1} 抽" : "缺少可比起点"),
            new("折算净消耗", $"{review.Net:F1} 抽", $"估算返还 {review.Glitter} 星辉 · {review.Discount:F2} 折")
        ];
        Rows = review.Points.Select(p => new JourneyRow($"{p.Copy} 命", p.Cycle.Period + $" · {p.Cycle.Up.Time:yyyy.MM.dd}",
            p.Cycle.Sequence, $"{p.Cycle.Pulls} 抽", $"{p.Cumulative} 抽", RankText(p),
            p.Cycle.Reliable ? $"本期本池 {p.Cycle.InBanner}  ·  垫抽 {p.Cycle.Carry}  ·  估计 {p.Cycle.Glitter} 星辉" : p.Cycle.Warning,
            p.Expected.HasValue ? $"平均 {p.Expected:F1} 抽" : "—")).ToArray();
        double meanGold = RadianceModel.Distribution(new Dictionary<RadianceState,double> { [new(1,3,true)] = 1 },0,1)
            .Select((x,i) => x*i).Sum();
        double tempo = review.Pulls - review.Golds*meanGold;
        string Change(double x) => Math.Abs(x) < .05 ? "基本持平" : $"{(x < 0 ? "省" : "多花")} {Math.Abs(x):F1} 抽";
        Insight = last.Expected is double expected
            ? $"比模型均值{Change(review.Pulls-expected)}。按每金平均 {meanGold:F1} 抽拆分，出金早晚让你{Change(tempo)}，歪的次数让你{Change(review.Golds*meanGold-expected)}。"
            : "此段缺少可验证的起点、存在异常或跨过 5.0 之前的规则。保留已知消耗，不计算分位。";
        Grouping = string.Join("    /    ",cycles.GroupBy(c => c.Period).Select(g => $"{g.Key}   {g.Sum(c=>c.Pulls)} 抽"));
        Rewards = $"五星角色 {cycles.Sum(c=>c.GlitterGold)}  +  四星角色 {cycles.Sum(c=>c.GlitterPurple)}  +  武器 {cycles.Sum(c=>c.GlitterWeapon)}  =  {review.Glitter} 星辉，折合 {review.Glitter/5d:F1} 抽。按 5 星辉换 1 抽，整抽可换 {review.Glitter/5} 次，余 {review.Glitter%5}。\n按全档案已见副本估算，不含赠送和自选。无法识别奖励的记录有 {cycles.Sum(c=>c.UnknownRewards)} 条。";
        ReviewNote = $"按档案中前七次角色 UP 标记命座，赠送、其他池或缺失记录可能造成偏差。每段从前一位 UP 后算起，含垫抽和歪金，不计其他 UP 自己的成本。"
            + (last.AssumedStart ? "  * 起始状态含假设。" : "")
            + " 分位对比相同起点和穿插抽取安排，包含同抽数，不是全服排名。";
        Raise(nameof(Summary)); Raise(nameof(Rows)); Raise(nameof(Insight)); Raise(nameof(Rewards)); Raise(nameof(Grouping)); Raise(nameof(ReviewNote));
        Compare();
    }
    private void Compare()
    {
        if (CompareRole == null || _compareReport == null) Comparison = "该账号没有可对比的角色 UP。";
        else if (CompareRole.Copies <= Last) Comparison = $"该账号的 {CompareRole.Name} 只记录到 {CompareRole.Copies-1} 命。请缩短上方复盘区间。";
        else if (Role?.Id == CompareRole.Id && _uid == CompareAccount?.Uid) Comparison = "选另一个角色或账号，对比相同命座区间的消耗。";
        else if (ReviewResult is { } a)
        {
            var b = JourneyReview.Build(_compareCycles,_compareReport,CompareRole.Id,First,Last-First+1);
            int aUp = a.Pulls-a.LossPulls, bUp = b.Pulls-b.LossPulls;
            Comparison = $"{First} 至 {Last} 命（含两端）   ·   {Role!.Name} {a.Pulls} 抽，歪 {a.Lost} 次    /    {CompareRole.Name} {b.Pulls} 抽，歪 {b.Lost} 次，模型分位{RankText(b.Points[^1])}。\n" +
                $"前者减后者   {a.Pulls-b.Pulls:+0;-0;0} 抽    =    歪金消耗 {a.LossPulls-b.LossPulls:+0;-0;0} 抽    +    目标出金消耗 {aUp-bUp:+0;-0;0} 抽。"
                + (a.Reliable && b.Reliable ? "" : "  区间有缺口，仅对比已见记录。");
        }
        Raise(nameof(Comparison));
    }

    private void RefreshHistory()
    {
        Official = _report.OfficialCapture ? "档案满足连续三轮第二金才获 UP 的公开条件，下一金触发明光。"
            : _report.States.Keys.All(s => s.Guaranteed) ? "上一金歪了，下一金是大保底 UP。" : "档案未证实下一金满足官方必出明光条件。";
        var outcomes = _report.States.SelectMany(s => RadianceModel.Next(s.Key).Select(b => (b.Kind,P:b.Probability*s.Value))).ToArray();
        Model = $"下一金 UP  {Percent(1-outcomes.Where(x=>x.Kind==RadianceKind.Loss).Sum(x=>x.P))}     ·     明光  {Percent(outcomes.Where(x=>x.Kind==RadianceKind.Capture).Sum(x=>x.P))}\n{Describe(_report.States)}";
        Animations = _report.Golds.Reverse().Select(g => new AnimationRow(g,Shell.Catalog.Resolve(g.Record),
            _marks.TryGetValue(g.Record.Id,out bool seen) ? (seen ? 1 : 2) : 0, Mark)).ToArray();
        MarkNote = $"5.0 后 {Animations.Count} 个五星  ·  已标记 {_marks.Count} 次。标记仅存于本机当前 UID，不修改原始记录。";
        Raise(nameof(HasConflict)); Raise(nameof(Official)); Raise(nameof(Model)); Raise(nameof(Animations)); Raise(nameof(HasAnimations)); Raise(nameof(MarkNote)); Raise(nameof(HistoryNote));
    }
    private void Mark(string id, int value)
    {
        if (_uid == null || Shell.IsBusy || Shell.SelectedAccount?.Uid != _uid) return;
        try
        {
            bool? marked = value == 0 ? null : value == 1;
            var changed = new Dictionary<string,bool>(_marks);
            if (marked.HasValue) changed[id] = marked.Value; else changed.Remove(id);
            var updated = RadianceHistory.Analyze(_records,Shell.Catalog,changed);
            _db.NoteAnimation(_uid,id,marked);
            _marks = changed;
            _report = updated;
            if (_uid == CompareAccount?.Uid) _compareReport = updated;
            if (!CanEdit) ResetInputs();
            Review(); Recalculate();
        }
        catch (Exception ex) { Shell.ReportError(ex); }
        RefreshHistory();
    }
}
