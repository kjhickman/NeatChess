using System.Globalization;
using ChessLite;

/// <summary>
/// What the thinking panel says about one engine's latest report. <see cref="Score"/> is from White's point of view whichever
/// side the engine plays, as the evaluation graph plots it: <c>+0.31</c>, <c>-1.20</c>, <c>#3</c> when White mates in three, and
/// <c>#-3</c> when Black does. A score the engine only bounds opens with <c>≥</c> or <c>≤</c>. <see cref="Line"/> is the principal
/// variation from the game's last position. Every part is empty when there is nothing to say.
/// </summary>
sealed record ThinkingText(string Score, string Depth, string Effort, string Line)
{
    public static readonly ThinkingText Nothing = new("", "", "", "");

    /// <param name="engine">The side the reporting engine plays.</param>
    /// <param name="line">The principal variation, already written out from the game's last position.</param>
    public static ThinkingText Of(Thinking report, PlayerColor engine, string line) =>
        new(ScoreText(report.Score.ForWhite(engine)), DepthText(report), EffortText(report), line);

    static string ScoreText(Score score)
    {
        var bound = score.Bound switch
        {
            ScoreBound.Lower => "≥ ",
            ScoreBound.Upper => "≤ ",
            _ => "",
        };
        return score.Kind == ScoreKind.Mate
            ? string.Create(CultureInfo.InvariantCulture, $"{bound}#{score.Value}")
            : string.Create(CultureInfo.InvariantCulture, $"{bound}{score.Value / 100.0:+0.00;-0.00;0.00}");
    }

    static string DepthText(Thinking report) => report.SelectiveDepth is { } selective
        ? string.Create(CultureInfo.InvariantCulture, $"Depth {report.Depth}/{selective}")
        : string.Create(CultureInfo.InvariantCulture, $"Depth {report.Depth}");

    static string EffortText(Thinking report)
    {
        var parts = new List<string>(3);
        if (report.Nodes is { } nodes)
        {
            parts.Add($"{Compact(nodes)} nodes");
            if (report.Time is { TotalSeconds: > 0 } spent)
            {
                parts.Add($"{Compact(nodes / spent.TotalSeconds)}/s");
            }
        }

        if (report.Time is { } time)
        {
            parts.Add(TimeText(time));
        }

        return string.Join(" · ", parts);
    }

    static string Compact(double count) => count switch
    {
        < 999.5 => string.Create(CultureInfo.InvariantCulture, $"{count:0}"),
        < 999.5e3 => $"{ThreeDigits(count / 1e3)}k",
        < 999.5e6 => $"{ThreeDigits(count / 1e6)}M",
        _ => $"{ThreeDigits(count / 1e9)}B",
    };

    static string ThreeDigits(double scaled) => scaled switch
    {
        < 9.995 => string.Create(CultureInfo.InvariantCulture, $"{scaled:0.##}"),
        < 99.95 => string.Create(CultureInfo.InvariantCulture, $"{scaled:0.#}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{scaled:0}"),
    };

    static string TimeText(TimeSpan time) => time.TotalSeconds switch
    {
        < 10 => string.Create(CultureInfo.InvariantCulture, $"{time.TotalSeconds:0.00}s"),
        < 60 => string.Create(CultureInfo.InvariantCulture, $"{time.TotalSeconds:0.0}s"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{(long)time.TotalMinutes}:{time.Seconds:00}"),
    };
}
