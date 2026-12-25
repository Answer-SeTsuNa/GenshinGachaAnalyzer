using System.Windows.Input;
using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WPF.Infrastructure;

namespace GenshinGachaAnalyzer.WPF.ViewModels;

public sealed record PlannerTarget(string Id, string Name, int Copies)
{
    public override string ToString() => Name;
}

public sealed record ChanceBar(string Label, double Probability, string Value, string Other);
public sealed record ChoiceRow(ForecastStep Step, string Outcome, string Cost, string Chance)
{
    public bool Continue => Step.Required > 0;
}
public sealed record PlanTile(string Label, string Value, string Caption);

public sealed partial class PlannerViewModel : ObservableObject
{
    private readonly DatabaseService _db;
    private readonly string? _uid;
    private readonly IReadOnlyList<GachaRecord> _records;
    private readonly string _latest;
    private readonly IReadOnlyList<CharacterCycle> _cycles;
    private RadianceReport _report;
    private Dictionary<string, bool> _marks;
    private int _start, _goal, _mode;
    private string _budget = "230", _pity = "0", _step = "75", _pre = "10", _savedText = "";
    private string _tab = "预算推演";
    private string _a = "1", _b = "3";
    public bool ManualCounters => Mode == 5;
    public string CounterA { get => _a; set { if (Set(ref _a,value)) Recalculate(); } }
    public string CounterB { get => _b; set { if (Set(ref _b,value)) Recalculate(); } }
    private PlannerTarget _target;
    private readonly Stack<(string Budget, int Start, string Pity, ForecastStep Step)> _path = new();

    public MainViewModel Shell { get; }
    public IReadOnlyList<SectionTab> Tabs => new[] { "预算推演", "命座复盘", "明光记录" }.Select(s => new SectionTab(s, s == _tab)).ToArray();
    public bool IsPlan => _tab == "预算推演";
    public bool IsReview => _tab == "命座复盘";
    public bool IsHistory => _tab == "明光记录";
    public ICommand ChangeTab { get; }
    public ICommand Follow { get; }
    public ICommand Undo { get; }
    public ICommand Reset { get; }
    public ICommand Save { get; }
    public ICommand Forget { get; }
    public ICommand UseBudget { get; }
    public ICommand PlanRole { get; }
    public IReadOnlyList<PlannerTarget> Targets { get; }
    public IReadOnlyList<string> Starts { get; } = ["未持有", "0 命", "1 命", "2 命", "3 命", "4 命", "5 命", "6 命"];
    public IReadOnlyList<string> Goals { get; } = ["0 命", "1 命", "2 命", "3 命", "4 命", "5 命", "6 命"];
    public IReadOnlyList<string> Modes { get; } = ["按档案推算", "假设初始小保底", "假设下金大保底", "假设下金必明光", "刚出明光，重新起算", "指定小保底 A / B"];
    public PlannerTarget Target
    {
        get => _target;
        set
        {
            if (value is null || !Set(ref _target, value)) return;
            _start = Math.Min(7, value.Copies);
            _goal = Math.Min(6, Math.Max(_goal, _start));
            Raise(nameof(Start)); Raise(nameof(Goal)); Raise(nameof(Portrait)); Raise(nameof(HasPortrait));
            Recalculate();
        }
    }
    public ItemDisplayViewModel? Portrait => Target.Id == "" ? null : new(Shell.Catalog.Resolve(Target.Id));
    public int Start { get => _start; set { if (value >= 0 && Set(ref _start,value)) Recalculate(); } }
    public int Goal { get => _goal; set { if (value >= 0 && Set(ref _goal,value)) Recalculate(); } }
    public int Mode
    {
        get => _mode;
        set
        {
            if (value < 0 || !Set(ref _mode,value)) return;
            Raise(nameof(ManualCounters));
            if (value is 0 or 4) { _pity = value == 4 ? "0" : _report.Pity.ToString(); Raise(nameof(Pity)); }
            Recalculate();
        }
    }
    public string Budget { get => _budget; set { if (Set(ref _budget,value)) Recalculate(); } }
    public string Pity { get => _pity; set { if (Set(ref _pity,value)) Recalculate(); } }
    public string Step { get => _step; set { if (Set(ref _step,value)) Recalculate(); } }
    public string Pre { get => _pre; set { if (Set(ref _pre,value)) Recalculate(); } }
    public bool CanEdit => _path.Count == 0;
    public bool ShowPath => IsPlan && !CanEdit;
    public string SavedText { get => _savedText; private set => Set(ref _savedText,value); }
    public string Error { get; private set; } = "";
    public string PathText => string.Join("  →  ", _path.Reverse().Select(s => $"第 {int.Parse(s.Budget) - s.Step.Left} 抽{s.Step.Label}"));
    public bool HasPortrait => Target.Id.Length > 0;
    public string PlanContext => $"{Target.Name}  ·  {Starts[Start]} → {Goals[Goal]}  ·  还需 {Math.Max(0, Goal+1-Start)} 个 UP";
    public string StateNote => CanEdit ? Mode switch
    {
        0 => _report.Note + (Pity == _report.Pity.ToString() ? "" : " 垫抽已手动调整。"),
        2 => "仅假设大保底，沿用档案的明光计数分布。大保底兑现后不改变计数。",
        3 => "情景假设。下一金按明光计，随后从 A=1、B=3 继续。",
        5 => $"手动假设 A={CounterA}、B={CounterB}，只用于本次小保底试算。",
        _ => "情景假设。从 A=1、B=3 开始，不使用档案的保底和明光进度。"
    } : "正在沿假设分支推演，未改动档案。";
    public bool HasResult => Outlook is not null;
    public WishOutlook? Outlook { get; private set; }
    public string Result { get; private set; } = "";
    public string ResultTitle { get; private set; } = "";
    public string NextText { get; private set; } = "";
    public string RouteNote { get; private set; } = "";
    public string RiskNote { get; private set; } = "";
    public string RiskChange { get; private set; } = "";
    public string StepNote { get; private set; } = "";
    public IReadOnlyList<PlanTile> Thresholds { get; private set; } = [];
    public IReadOnlyList<ChanceBar> Endings { get; private set; } = [];
    public IReadOnlyList<ChoiceRow> Branches { get; private set; } = [];

    public PlannerViewModel(MainViewModel shell, DatabaseService db, string? uid, IReadOnlyList<GachaRecord> records, IReadOnlyList<Account> accounts)
    {
        Shell = shell;
        _db = db; _uid = uid; _records = records;
        _latest = records.LastOrDefault(r => r.PoolType == "301")?.Id ?? "";
        _marks = uid == null ? [] : db.AnimationNotes(uid);
        _report = RadianceHistory.Analyze(records, shell.Catalog, _marks);
        _cycles = CharacterJourney.Build(records, shell.Catalog);
        var collected = _cycles.Reverse().GroupBy(c => c.ItemId)
            .Select(g => new PlannerTarget(g.Key, g.First().Name, g.Count())).ToArray();
        Targets = new PlannerTarget[] { new("", "任选当期 UP", 0) }.Concat(collected)
            .Concat(shell.Catalog.Events.Where(e => e.Type is "301" or "400").Reverse().SelectMany(e => e.UpGold)
            .Select(id => new PlannerTarget(id, shell.Catalog.Resolve(id).Name, 0))).DistinctBy(t => t.Id).ToArray();
        var saved = uid == null ? null : db.LoadPlan(uid);
        _target = Targets.FirstOrDefault(t => t.Id == saved?.ItemId) ?? collected.FirstOrDefault(t => t.Copies < 7) ?? Targets[0];
        _goal = saved?.Goal ?? 6;
        _budget = saved?.Budget.ToString() ?? "230";
        _savedText = saved == null ? "预算初始值为示例，请按实际余量调整。" :
            saved.LastRecord == _latest ? "已载入本机计划，请核对剩余预算。" : "存档有新抽卡，已沿用旧预算，请重新核对。";
        _pity = _report.Pity.ToString();
        _start = Math.Min(7, _target.Copies);
        ChangeTab = new RelayCommand(p => Show(p is SectionTab s ? s.Name : p?.ToString() ?? "预算推演"));
        UseBudget = new RelayCommand(p => Budget = p!.ToString()!);
        Follow = new RelayCommand(p =>
        {
            if (p is not ChoiceRow row || !Branches.Contains(row) || row.Step.Required == 0) return;
            _path.Push((Budget, Start, Pity, row.Step));
            _budget = row.Step.Left.ToString(); _start = Goal + 1 - row.Step.Required; _pity = "0";
            UpdateInputs();
        });
        Undo = new RelayCommand(_ => { if (_path.TryPop(out var old)) { (_budget,_start,_pity) = (old.Budget, old.Start, old.Pity); UpdateInputs(); } });
        Reset = new RelayCommand(_ => ResetInputs());
        Save = new RelayCommand(_ => SavePlan(false), () => _uid != null && CanEdit && HasResult && !Shell.IsBusy);
        Forget = new RelayCommand(_ => SavePlan(true), () => _uid != null && !Shell.IsBusy);
        PlanRole = new RelayCommand(_ =>
        {
            if (Role == null) return;
            ResetInputs();
            Goal = 6;
            Target = Targets.First(t => t.Id == Role.Id);
            Show("预算推演");
        });
        InitializeReview(accounts, collected);
        RefreshHistory();
        Recalculate();
    }

    internal void Show(string tab)
    {
        _tab = tab;
        Raise(nameof(ShowPath)); Raise(nameof(Tabs)); Raise(nameof(IsPlan)); Raise(nameof(IsReview)); Raise(nameof(IsHistory));
    }
    private void ResetInputs()
    {
        if (_path.Count > 0) _budget = _path.Last().Budget;
        _path.Clear();
        _mode = 0; _pity = _report.Pity.ToString(); _start = Math.Min(7,Target.Copies);
        UpdateInputs();
    }
    private void UpdateInputs()
    {
        Raise(nameof(ManualCounters)); Raise(nameof(Mode)); Raise(nameof(Pity)); Raise(nameof(Budget)); Raise(nameof(Start));
        Raise(nameof(ShowPath)); Raise(nameof(CanEdit)); Raise(nameof(PathText));
        Recalculate();
    }
    private void SavePlan(bool clear)
    {
        if (_uid == null) return;
        try
        {
            _db.SavePlan(_uid, clear ? null : new(Target.Id, Goal, int.Parse(Budget), _latest));
            SavedText = clear ? "已移除本机计划。" : "已保存角色、目标命座和预算。重开时从档案重算进度。";
        }
        catch (Exception error) { Shell.ReportError(error); }
    }

    internal static string Percent(double value) => value switch
    {
        <= 0 => "0%", >= 1 => "100%", < .00005 => "<0.01%", > .99995 => ">99.99%", _ => $"{value*100:F2}%"
    };
    internal static string Describe(IReadOnlyDictionary<RadianceState,double> states) =>
        string.Join("  /  ", states.OrderByDescending(s => s.Value).Take(3).Select(s =>
            $"A{s.Key.A} B{s.Key.B}" + (s.Key.Guaranteed ? " 大保底" : "") + (states.Count > 1 ? " " + Percent(s.Value) : ""))) +
        (states.Count > 3 ? $"  等 {states.Count} 种" : "");

    private void Recalculate()
    {
        bool validA = int.TryParse(CounterA,out int a) && a is >=0 and <=3;
        bool validB = int.TryParse(CounterB,out int b) && b is >=0 and <=12;
        var states = !CanEdit ? _path.Peek().Step.States : Mode switch
        {
            1 or 4 => new Dictionary<RadianceState,double> { [RadianceState.Initial] = 1 },
            2 => _report.States.GroupBy(s => s.Key with { Guaranteed = true }).ToDictionary(g => g.Key, g => g.Sum(s => s.Value)),
            3 => new Dictionary<RadianceState,double> { [new(3,10,false)] = 1 },
            5 => new Dictionary<RadianceState,double> { [new(a,b,false)] = 1 },
            _ => _report.States
        };
        int need = Goal + 1 - Start;
        Error = "";
        Outlook = null;
        if (!int.TryParse(Budget, out int budget) || budget is < 0 or > 9999) Error = "请输入 0 至 9999 的剩余抽数。";
        else if (!int.TryParse(Pity, out int pity) || pity is < 0 or > 89) Error = "垫抽只能是 0 至 89 的整数。";
        else if (ManualCounters && (!validA || !validB)) Error = "A 请输入 0 至 3，B 请输入 0 至 12。";
        else if (need <= 0) Error = "已达到目标。可调整起始命座或选择另一位角色。";
        else
        {
            int.TryParse(Step, out int step);
            int.TryParse(Pre, out int pre);
            var f = Outlook = WishOutlook.Evaluate(states,pity,need,budget,Math.Max(1,step),Math.Clamp(pre,0,90));
            Result = Percent(f.Success);
            ResultTitle = $"模型估算 · {budget} 抽内达到 {Goal} 命";
            NextText = $"下一金 UP  {Percent(f.NextUp)}    ·    明光  {Percent(f.NextCapture)}    ·    最多 {90-pity} 抽出金"
                + (f.NextGuarantee > .999999 ? "（大保底）" : "");
            Thresholds = new[]{50,80,90,95}.Select(q =>
            {
                int n = f.Quantile(q/100d);
                return new PlanTile($"{q}% 把握", $"{n} 抽", n <= budget ? "预算已覆盖" : $"还差 {n-budget} 抽");
            }).ToArray();
            Endings = f.Final.Select((chance, i) => new ChanceBar(Starts[Start+i],chance,
                Percent(chance),Percent(i == 0 ? 1 : f.Final.Skip(i).Sum()))).ToArray();
            RouteNote = $"平均需 {f.Mean:F1} 抽。" + (f.Success > 0 ? "各路径对达标概率的贡献  ·  " : "当前预算不足以达成目标。") + string.Join("    ", f.ByLosses
                .Select((p,i) => (p,i)).Where(x => x.p > 0).Select(x => (x.i == 0 ? "没歪" : $"歪 {x.i} 次") + " " + Percent(x.p)));
            bool valid = int.TryParse(Pre,out pre) && pre is >= 0 and <= 90 && pre <= budget;
            RiskNote = valid ? $"先垫期间至少一次出金 {Percent(f.EarlyGold)}。\n直接抽目标  {Result}    →    先垫再抽  {Percent(f.AfterPrePulls)}" :
                $"请输入 0 至 {Math.Min(90,budget)} 抽。";
            double change = (f.AfterPrePulls-f.Success)*100;
            RiskChange = valid ? $"{(Math.Abs(change)<.005 ? 0 : change):+0.00;-0.00;0.00} 个百分点" : "";
            Branches = step <= 0 ? [] : f.Steps.Select(s => new ChoiceRow(s,$"{s.Label} · {Percent(s.Weight)}",
                $"剩 {s.Left} 抽 · 差 {s.Required} UP", Percent(s.Success))).ToArray();
            StepNote = Branches.Count > 0 ? "左侧是该金的结果占比，右侧是发生后达标的概率。点击一行继续推演。" :
                budget == 0 ? "预算已用完。" : $"下一金最多等 {Math.Min(budget,90-pity)} 抽，请调整抽数。";
        }
        Raise(nameof(PlanContext)); Raise(nameof(StateNote)); Raise(nameof(Error)); Raise(nameof(HasResult));
        Raise(nameof(Result)); Raise(nameof(ResultTitle)); Raise(nameof(NextText)); Raise(nameof(Thresholds)); Raise(nameof(Endings));
        Raise(nameof(RouteNote)); Raise(nameof(RiskNote)); Raise(nameof(RiskChange)); Raise(nameof(Branches)); Raise(nameof(StepNote));
    }
}
