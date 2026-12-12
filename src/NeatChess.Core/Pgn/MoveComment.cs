using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>
/// The comment a PGN carries after each move, read and written both ways. An engine's move with its thinking is
/// <c>{+0.35/18 1.2s}</c>: the score from the mover's point of view in pawns, or <c>+M5</c> and <c>-M3</c> for a mate, the depth,
/// and the seconds the move took. A move from the book is <c>{book}</c>. Any other comment comes back as written.
/// </summary>
static partial class MoveComment
{
    const string Book = "book";

    /// <summary>
    /// The comment for a move that came in as <paramref name="origin"/> and took <paramref name="spent"/>, or null for none. An
    /// engine's move gives its seconds as <paramref name="spent"/>, or as its thinking's time when no clock measured it, and leaves
    /// them out when neither is known. A pasted comment that holds <c>}</c> can't be written, so it gives null.
    /// </summary>
    public static string? Write(MoveOrigin origin, TimeSpan? spent) => origin switch
    {
        MoveOrigin.ByEngine { Thinking: { } thinking } => Evaluation(thinking, spent ?? thinking.Time),
        MoveOrigin.ByEngine or MoveOrigin.ByPerson => null,
        MoveOrigin.FromBook => Book,
        MoveOrigin.Pasted { Comment: var comment } => comment?.Contains('}') == true ? null : comment,
        _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null),
    };

    /// <summary>
    /// How a move that came with <paramref name="comment"/> came into the game: <see cref="MoveOrigin.FromBook"/> for
    /// <c>book</c>, <see cref="MoveOrigin.ByEngine"/> with the score, depth, and time of an evaluation, and
    /// <see cref="MoveOrigin.Pasted"/> keeping the comment for anything else, null included.
    /// </summary>
    public static MoveOrigin Read(string? comment) => comment switch
    {
        Book => new MoveOrigin.FromBook(),
        not null when EvaluationPattern().Match(comment) is { Success: true } evaluation => new MoveOrigin.ByEngine(ReadThinking(evaluation)),
        _ => new MoveOrigin.Pasted(comment),
    };

    static string Evaluation(Thinking thinking, TimeSpan? time)
    {
        var score = thinking.Score switch
        {
            { Kind: ScoreKind.Mate, Value: < 0 } mated => string.Create(CultureInfo.InvariantCulture, $"-M{-mated.Value}"),
            { Kind: ScoreKind.Mate } mating => string.Create(CultureInfo.InvariantCulture, $"+M{mating.Value}"),
            var centipawns => (centipawns.Value / 100m).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture),
        };
        var seconds = time is { } took ? $" {took.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)}s" : "";
        return string.Create(CultureInfo.InvariantCulture, $"{score}/{thinking.Depth}{seconds}");
    }

    static Thinking ReadThinking(Match evaluation)
    {
        var (mate, pawns, seconds) = (evaluation.Groups["mate"], evaluation.Groups["pawns"], evaluation.Groups["seconds"]);
        var score = mate.Success
            ? Score.MateIn(int.Parse(mate.ValueSpan, CultureInfo.InvariantCulture) * (evaluation.Groups["sign"].Value == "-" ? -1 : 1))
            : Score.Centipawns((int)(decimal.Parse(pawns.ValueSpan, NumberStyles.Number, CultureInfo.InvariantCulture) * 100));
        TimeSpan? time = seconds.Success
            ? TimeSpan.FromMilliseconds((long)(decimal.Parse(seconds.ValueSpan, NumberStyles.Number, CultureInfo.InvariantCulture) * 1000))
            : null;
        var depth = int.Parse(evaluation.Groups["depth"].ValueSpan, CultureInfo.InvariantCulture);
        return new Thinking(depth, score, [], time, Nodes: null, SelectiveDepth: null);
    }

    [GeneratedRegex(
        @"\A(?:(?<sign>[+-])M(?<mate>[0-9]{1,9})|(?<pawns>[+-]?[0-9]{1,7}\.[0-9]{2}))/(?<depth>[0-9]{1,9})(?: (?<seconds>[0-9]{1,9}(?:\.[0-9]{1,3})?)s)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex EvaluationPattern();
}
