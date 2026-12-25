using System.Globalization;
using System.Windows.Input;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WPF.Infrastructure;

namespace GenshinGachaAnalyzer.WPF.ViewModels;

public sealed record ProbabilityChoice(int Index, string Name, bool IsSelected);
public sealed record ProbabilityValue(int Pulls, string Hint);
public sealed record ProbabilityRow(ProbabilityChoice Target, IReadOnlyList<ProbabilityValue> Values, string Mean, string Band);
public sealed record ProbabilityOption(WishReference Target, string Name, string Amount, string Difference, bool IsSelected);

public sealed class ProbabilityViewModel : ObservableObject
{
    private string _fates = "";
    private bool _refund;
    private WishReference _target = WishReference.Get(0, 1);
    private int _column = 4;
    private bool _example = true, _showSource, _showTable = true;
    private static readonly string[] Weapons = ["不抽专武", "精 1 专武", "精 5 专武"];

    public string Fates { get => _fates; set { if (Set(ref _fates, value)) BudgetChanged(); } }
    public bool Refund { get => _refund; set { if (Set(ref _refund, value)) Choose(_target, _column); } }
    private WishReference _estimate = WishReference.Get(0, 1);
    public string FateHint => _example ? "示例 180" : "0";
    public bool ShowSource
    {
        get => _showSource;
        private set { if (Set(ref _showSource, value)) Raise(nameof(SourceLabel)); }
    }
    public bool ShowTable
    {
        get => _showTable;
        private set { if (Set(ref _showTable, value)) Raise(nameof(TableLabel)); }
    }
    public string SourceLabel => ShowSource ? "返回速查" : "查看原图";
    public string TableLabel => ShowTable ? "收起完整表" : "查看完整表";
    public int Refinement => _target.Refinement;
    public int Required => _estimate.Pulls[_column];
    private int Chance => WishReference.Levels[_column];
    public string TargetLabel => $"{_target.Constellation} 命角色" + (Refinement == 0 ? "" : $" + 精 {Refinement} 专武");
    public string Pieces => $"从零开始，需要抽到这个角色 {_target.Constellation+1} 次" +
        (Refinement == 0 ? "，不抽专武。" : $"、专武 {Refinement} 把。");
    public string Total { get; private set; } = "";
    public string Question { get; private set; } = "";
    public string Gap { get; private set; } = "";
    public string Band { get; private set; } = "";
    public string Explanation { get; private set; } = "";
    public string Calculation { get; private set; } = "";
    public string TableGuide { get; private set; } = "";
    public string CompareLabel => $"同样想有 {Chance}% 把握，换个目标要几抽？";
    public IReadOnlyList<ProbabilityChoice> Constellations => Enumerable.Range(0,7)
        .Select(c => new ProbabilityChoice(c, $"{c} 命", c == _target.Constellation)).ToArray();
    public IReadOnlyList<ProbabilityChoice> Tabs => WishReference.Refinements
        .Select((r,i) => new ProbabilityChoice(i, Weapons[i], Refinement == r)).ToArray();
    public IReadOnlyList<ProbabilityChoice> Chances => WishReference.Levels
        .Select((p,i) => new ProbabilityChoice(i, $"{p}%", i == _column)).ToArray();
    public IReadOnlyList<ProbabilityRow> Rows { get; private set; } = [];
    public IReadOnlyList<ProbabilityOption> Options { get; private set; } = [];
    public ICommand ChangeTab { get; }
    public ICommand ChangeConstellation { get; }
    public ICommand ChangeChance { get; }
    public ICommand Select { get; }
    public ICommand ToggleSource { get; }
    public ICommand ToggleTable { get; }
    public ICommand Reset { get; }

    public ProbabilityViewModel()
    {
        ToggleSource = new RelayCommand(_ => ShowSource = !ShowSource);
        ToggleTable = new RelayCommand(_ => ShowTable = !ShowTable);
        Reset = new RelayCommand(_ =>
        {
            _fates = "";
            Raise(nameof(Fates)); BudgetChanged();
        });
        ChangeTab = new RelayCommand(p =>
        {
            if (p is ProbabilityChoice tab)
                Choose(WishReference.Get(_target.Constellation, WishReference.Refinements[tab.Index]), _column);
        });
        ChangeConstellation = new RelayCommand(p =>
        {
            if (p is ProbabilityChoice choice) Choose(WishReference.Get(choice.Index, Refinement), _column);
        });
        ChangeChance = new RelayCommand(p =>
        {
            if (p is ProbabilityChoice choice) Choose(_target, choice.Index);
        });
        Select = new RelayCommand(p =>
        {
            if (p is ProbabilityOption option) Choose(option.Target, _column);
        });
        Choose(_target, _column);
    }

    private void Choose(WishReference target, int column)
    {
        _target = target;
        _estimate = target.BudgetTable(Refund);
        _column = column;
        Raise(nameof(Tabs)); Raise(nameof(Constellations)); Raise(nameof(Chances));
        Raise(nameof(TargetLabel)); Raise(nameof(Pieces)); Raise(nameof(CompareLabel)); Raise(nameof(Required));
        int c = target.Constellation;
        var targets = WishReference.Refinements.Select(r => WishReference.Get(c, r))
            .Append(WishReference.Get(c == 6 ? c - 1 : c + 1, Refinement));
        Options = targets.Select(t =>
        {
            int cost = t.BudgetTable(Refund).Pulls[_column];
            int d = cost - Required;
            string difference = t == _target ? "✓ 当前目标" : d == 0 ? "相同" : d > 0 ? $"多 {d} 抽" : $"少 {-d} 抽";
            return new ProbabilityOption(t, t.Refinement == 0 ? $"{t.Constellation}命无专武" : t.Name, $"{cost} 抽", difference, t == _target);
        }).ToArray();
        Raise(nameof(Options));
        Refresh();
    }

    private void BudgetChanged()
    {
        _example = false;
        Raise(nameof(FateHint));
        Refresh();
    }

    private static bool Parse(string text, out int number) =>
        int.TryParse(string.IsNullOrWhiteSpace(text) ? "0" : text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static string Range(WishReference row, int pulls)
    {
        if (pulls < row.Constellation + 1 + row.Refinement) return "0%";
        var (lo, hi, _) = row.Band(pulls);
        if (hi == null) return $"≥ {lo}%";
        return lo == 0 ? $"< {hi}%" : $"{lo}%～{hi}%";
    }

    private string Explain(int pulls)
    {
        if (Band == "0%") return $"即使每抽都出目标，也至少需要 {_target.Constellation + 1 + Refinement} 抽。";
        var (lo, hi, next) = _estimate.Band(pulls);
        if (hi == null) return $"已达到表中最高的 99% 档（{_estimate.Pulls[^1]} 抽）。仍有可能没抽到。";
        if (lo == 0) return $"表格从 10% 开始，至少要 {next} 抽才到这一档。";
        int lower = _estimate.Pulls.Last(n => n <= pulls);
        return $"{lower} 抽对应 {lo}%，{next} 抽对应 {hi}%。" + (pulls == lower ? $"刚好达到 {lo}% 这一档。" : $"{pulls:N0} 抽落在两者之间。");
    }

    private void Refresh()
    {
        int? budget = _example ? 180 : Parse(Fates, out int f) && f <= 99999 ? f : null;
        if (budget is { } b)
        {
            Total = (_example ? "示例 " : "自备 ") + $"{b:N0} 抽" + (Refund
                ? $"，算上星辉回抽，预计可抽 {Math.Floor(b / WishReference.RefundCost):N0} 次。"
                : "，未计入星辉回抽。");
            Question = (_example ? "示例  ·  " : "") + $"{b:N0} 抽拿到 {TargetLabel} 的概率" + (Refund ? "（八六折估算）" : "");
            Band = Range(_estimate, b);
            Explanation = Explain(b);
            int gap = Required - b;
            Gap = gap > 0 ? $"还差 {gap:N0} 抽" : gap == 0 ? "刚好够" : $"已够，多出 {-gap:N0} 抽";
            Calculation = Refund ? $"{Chance}% 原需 {_target.Pulls[_column]} 抽，按八六折估算需自备 {Required} 抽。"
                : $"{Chance}% 需要 {Required:N0} 抽，你有 {b:N0} 抽。";
        }
        else
        {
            Total = "请输入非负整数"; Gap = "请检查预算"; Band = "—";
            Question = TargetLabel; Explanation = "请输入 0 到 99999 之间的整数。";
            Calculation = $"{Chance}% 需要 {Required:N0} 抽。";
        }
        TableGuide = (Refund ? "八六折估算  ·  " : "") + $"{_target.Name}  ·  {Chance}% 需要 {Required} 抽  ·  {Gap}";
        Raise(nameof(Total)); Raise(nameof(Question)); Raise(nameof(Gap)); Raise(nameof(Band));
        Raise(nameof(Explanation)); Raise(nameof(Calculation)); Raise(nameof(TableGuide));
        Rows = WishReference.Rows.Where(r => r.Refinement == Refinement).Select(r => r.BudgetTable(Refund)).Select(row => new ProbabilityRow(
            new ProbabilityChoice(row.Constellation, row.Constellation == _target.Constellation ? $"✓ {row.Name}" : row.Name, row.Constellation == _target.Constellation),
            row.Pulls.Select((n, i) => new ProbabilityValue(n, $"{row.Name} 有 {WishReference.Levels[i]}% 把握需自备 {n} 抽")).ToArray(),
            $"{row.Mean:F2}", budget is { } current ? Range(row, current) : "—")).ToArray();
        Raise(nameof(Rows));
    }
}
