using System.Globalization;
using System.Text;
using ChessLite;
using ChessLite.State;

/// <summary>
/// What the thinking panel says about one engine's latest report. <see cref="Score"/> is from White's point of view whichever
/// side the engine plays, as the evaluation graph plots it: <c>+0.31</c>, <c>-1.20</c>, <c>#3</c> when White mates in three, and
/// <c>#-3</c> when Black does. A score the engine only bounds opens with <c>≥</c> or <c>≤</c>. <see cref="Line"/> is the principal
/// variation from the game's last position. <see cref="Effort"/> is the nodes, speed, and time, such as
/// <c>1.2M nodes · 850k/s · 1.41s</c>, and <see cref="Tables"/> is how full the hash table was and how many tablebase positions
/// the engine found, such as <c>50% hash · 12 TB hits</c>, each part only when the engine reported it. Every part is empty when
/// there is nothing to say.
/// </summary>
sealed record ThinkingText(string Score, string Depth, string Effort, string Tables, string Line)
{
    public static readonly ThinkingText Nothing = new("", "", "", "", "");

    /// <param name="engine">The side the reporting engine plays.</param>
    /// <param name="line">The principal variation, already written out from the game's last position.</param>
    public static ThinkingText Of(Thinking report, PlayerColor engine, string line) =>
        new(ScoreText(report.Score.ForWhite(engine)), DepthText(report), EffortText(report), TablesText(report), line);

    /// <summary>
    /// <paramref name="line"/> written out with move numbers from <paramref name="from"/>, the position its first move is played
    /// in: <c>24. Nf3 Nc6 25. Bb5</c>, or <c>24... Nc6 25. Bb5</c> when Black moves first.
    /// </summary>
    public static string Numbered(Position from, IReadOnlyList<LineMove> line)
    {
        var text = new StringBuilder();
        for (var ahead = 0; ahead < line.Count; ahead++)
        {
            var whiteFirst = from.SideToMove == PlayerColor.White;
            var number = from.FullmoveNumber + (ahead + (whiteFirst ? 0 : 1)) / 2;
            var whiteMoves = whiteFirst == (ahead % 2 == 0);
            if (whiteMoves)
            {
                text.Append(CultureInfo.InvariantCulture, $"{number}. ");
            }
            else if (ahead == 0)
            {
                text.Append(CultureInfo.InvariantCulture, $"{number}... ");
            }

            text.Append(line[ahead].San).Append(' ');
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>How fast the engine searched for <paramref name="report"/>, such as <c>850k/s</c>, or empty when it didn't say.</summary>
    public static string Speed(Thinking report) =>
        report is { Nodes: { } nodes, Time.TotalSeconds: > 0 and var seconds } ? $"{Compact(nodes / seconds)}/s" : "";

    static string TablesText(Thinking report) => (report.HashFull, report.TablebaseHits) switch
    {
        ({ } hash, { } hits) => $"{HashText(hash)} · {HitsText(hits)}",
        ({ } hash, null) => HashText(hash),
        (null, { } hits) => HitsText(hits),
        _ => "",
    };

    static string HashText(int permille) => string.Create(CultureInfo.InvariantCulture, $"{permille / 10.0:0.#}% hash");

    static string HitsText(long hits) => $"{Compact(hits)} TB hits";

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

    /// <summary>How deep the engine searched for <paramref name="report"/>, such as <c>Depth 24</c>, leaving out its selective depth.</summary>
    public static string SearchDepth(Thinking report) => string.Create(CultureInfo.InvariantCulture, $"Depth {report.Depth}");

    static string DepthText(Thinking report) => report.SelectiveDepth is { } selective
        ? string.Create(CultureInfo.InvariantCulture, $"{SearchDepth(report)}/{selective}")
        : SearchDepth(report);

    static string EffortText(Thinking report)
    {
        var parts = new List<string>(3);
        if (report.Nodes is { } nodes)
        {
            parts.Add($"{Compact(nodes)} nodes");
            if (Speed(report) is { Length: > 0 } speed)
            {
                parts.Add(speed);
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
