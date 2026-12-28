using System.Globalization;
using System.Text;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;

/// <summary>UCI text to an engine, as pure functions.</summary>
static class Uci
{
    public const string Hello = "uci";
    public const string IsReady = "isready";
    public const string Stop = "stop";

    /// <summary>A search with no deadline, which only <see cref="Stop"/> ends, unless the engine ends it itself.</summary>
    public const string GoInfinite = "go infinite";
    public const string PonderHit = "ponderhit";
    public const string Quit = "quit";

    const string EmptyText = "<empty>";

    static readonly string StandardFen = Fen.Format(new Game());

    /// <summary><paramref name="value"/> has passed <see cref="UciOption.TryAccept"/>.</summary>
    public static string SetOption(UciOption option, string value) => $"setoption name {option.Name} value {(value is "" ? EmptyText : value)}";

    /// <summary>The line from <paramref name="start"/>, with each castle written as the king taking its own rook when <paramref name="chess960"/> is set.</summary>
    public static string Position(Position start, Move[] moves, bool chess960)
    {
        var fen = Fen.Format(start);
        var position = fen == StandardFen ? "startpos" : $"fen {fen}";
        return moves.Length == 0
            ? $"position {position}"
            : $"position {position} moves {string.Join(' ', moves.Select(move => ChessLite.Parsing.Uci.Format(move, chess960)))}";
    }

    /// <summary>
    /// A search under <paramref name="limit"/> by <paramref name="side"/>, which puts the searching side's clock in <c>wtime</c> or
    /// <c>btime</c>.
    /// </summary>
    /// <remarks>
    /// A <see cref="TimeControl.PerMove"/> control sends <c>movetime</c>, rounded up to whole milliseconds. Any other control sends
    /// each clock's time, floored to whole milliseconds and never below 1, then each increment above zero, then <c>movestogo</c>.
    /// An opponent without a clock sends neither. <c>depth</c> and <c>nodes</c> follow every control.
    /// </remarks>
    /// <example>
    /// <code>
    /// go movetime 1000
    /// go wtime 58000 btime 60000 winc 1000 binc 1000
    /// go wtime 290000 btime 300000 movestogo 12
    /// go btime 60000
    /// go wtime 1 btime 42000 depth 8 nodes 100000
    /// </code>
    /// </example>
    public static string Go(SearchLimit limit, PlayerColor side) => $"go{Fields(limit, side)}";

    /// <summary>
    /// Thinks on the position it was sent, with no deadline, until <see cref="PonderHit"/> turns it into a search under
    /// <paramref name="limit"/> or <see cref="Stop"/> ends it. <see cref="PonderHit"/> carries no clock, so
    /// <paramref name="limit"/> holds the clocks the search will run on. The fields are those of <see cref="Go"/>.
    /// </summary>
    public static string GoPonder(SearchLimit limit, PlayerColor side) => $"go ponder{Fields(limit, side)}";

    static string Fields(SearchLimit limit, PlayerColor side)
    {
        var text = new StringBuilder();
        switch (limit.Control)
        {
            case TimeControl.PerMove:
                text.Append(CultureInfo.InvariantCulture, $" movetime {Math.Max(1, (long)Math.Ceiling(limit.Own.Left.TotalMilliseconds))}");
                break;
            case TimeControl.Periods or TimeControl.Hourglass:
                ClockTime? white = side == PlayerColor.White ? limit.Own : limit.Opponent;
                ClockTime? black = side == PlayerColor.White ? limit.Opponent : limit.Own;
                AppendTime(text, "wtime", white);
                AppendTime(text, "btime", black);
                AppendIncrement(text, "winc", white);
                AppendIncrement(text, "binc", black);
                if (limit.MovesToGo is { } movesToGo)
                {
                    text.Append(CultureInfo.InvariantCulture, $" movestogo {movesToGo}");
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(limit), limit.Control, null);
        }

        if (limit.Depth is { } depth)
        {
            text.Append(CultureInfo.InvariantCulture, $" depth {depth}");
        }

        if (limit.Nodes is { } nodes)
        {
            text.Append(CultureInfo.InvariantCulture, $" nodes {nodes}");
        }

        return text.ToString();
    }

    static void AppendTime(StringBuilder text, string name, ClockTime? clock)
    {
        if (clock is { } shown)
        {
            text.Append(CultureInfo.InvariantCulture, $" {name} {Math.Max(1, (long)Math.Floor(shown.Left.TotalMilliseconds))}");
        }
    }

    static void AppendIncrement(StringBuilder text, string name, ClockTime? clock)
    {
        var milliseconds = (long)Math.Floor(clock?.Increment.TotalMilliseconds ?? 0);
        if (milliseconds > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $" {name} {milliseconds}");
        }
    }
}
