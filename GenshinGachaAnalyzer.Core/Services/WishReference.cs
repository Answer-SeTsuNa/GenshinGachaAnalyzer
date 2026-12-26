namespace GenshinGachaAnalyzer.Core.Services;

/// <summary>原图 @一棵平衡树 2024-12，5.0 后角色与专武联合分位。只查原表，不插值。</summary>
public sealed record WishReference(int Constellation, int Refinement, decimal Mean, IReadOnlyList<int> Pulls)
{
    public static IReadOnlyList<int> Levels { get; } = [10,25,50,75,90,95,99];
    public static IReadOnlyList<int> Refinements { get; } = [0,1,5];

    public static IReadOnlyList<WishReference> Rows { get; } =
    [
        new(0,0,  90.61m, [ 32, 74, 79,127,155,157,161]),
        new(1,0, 181.23m, [102,147,176,229,247,285,313]),
        new(2,0, 271.84m, [179,227,272,317,366,387,422]),
        new(3,0, 362.46m, [258,309,365,418,465,488,538]),
        new(4,0, 453.07m, [337,394,456,515,564,595,638]),
        new(5,0, 543.69m, [418,479,546,612,666,697,751]),
        new(6,0, 634.30m, [500,565,637,706,765,798,856]),

        new(0,1, 177.15m, [102,141,176,215,253,282,292]),
        new(1,1, 267.76m, [177,221,269,313,362,376,434]),
        new(2,1, 358.37m, [255,304,361,414,458,487,527]),
        new(3,1, 448.99m, [334,389,451,511,562,592,641]),
        new(4,1, 539.60m, [415,475,542,606,662,692,749]),
        new(5,1, 630.22m, [496,561,633,702,761,794,852]),
        new(6,1, 720.83m, [578,648,723,797,860,896,959]),

        new(0,5, 523.27m, [403,460,524,587,643,675,733]),
        new(1,5, 613.89m, [483,545,615,684,744,779,843]),
        new(2,5, 704.50m, [564,631,706,779,843,881,948]),
        new(3,5, 795.12m, [647,718,797,874,942,981,1032]),
        new(4,5, 885.73m, [729,805,887,969,1040,1081,1155]),
        new(5,5, 976.35m, [813,891,978,1063,1138,1181,1258]),
        new(6,5,1066.96m, [896,979,1069,1158,1235,1280,1361])
    ];

    public static WishReference Get(int constellation, int refinement) =>
        Rows.Single(r => r.Constellation == constellation && r.Refinement == refinement);

    public string Name => $"{Constellation}命{Refinement}精";

    // 只把自备预算折算成可抽次数，始终用原图的抽数查表。
    private const decimal RefundCost = 0.86m;
    public static int AvailablePulls(int selfFunded, bool refund)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selfFunded);
        return refund ? (int)Math.Floor(selfFunded / RefundCost) : selfFunded;
    }

    // 档位只给下界。预算恰好达到某档时，不能反推出达成概率恰好等于表头百分比。
    public (int Lower, int? Upper, int? NextPulls) Band(int budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        for (int i = 0; i < Pulls.Count; i++)
            if (budget < Pulls[i]) return (i == 0 ? 0 : Levels[i-1], Levels[i], Pulls[i]);
        return (Levels[^1], null, null);
    }
}
