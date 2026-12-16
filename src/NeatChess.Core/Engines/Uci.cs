using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

abstract record UciMessage
{
    UciMessage()
    {
    }

    public sealed record IdName(string Name) : UciMessage;

    public sealed record Option(EngineOption Declared) : UciMessage;

    public sealed record UciOk : UciMessage;

    public sealed record ReadyOk : UciMessage;

    /// <summary>
    /// An <c>info</c> line that carries a depth, a score, and a principal variation. Any other <c>info</c> line is <see cref="Other"/>.
    /// <see cref="MultiPv"/> ranks the line among those an engine reports side by side under MultiPV, 1 for the best, and is 1 when
    /// the line names no rank.
    /// </summary>
    public sealed record Info(Thinking Thinking, int MultiPv) : UciMessage;

    /// <summary><see cref="Move"/> is the engine's text, which may be <c>(none)</c> or <c>0000</c>.</summary>
    public sealed record BestMove(string Move, string? Ponder) : UciMessage;

    public sealed record Other(string Line) : UciMessage;
}

/// <summary>UCI text in both directions, as pure functions. <see cref="Parse"/> never throws.</summary>
static class Uci
{
    public const string Hello = "uci";
    public const string IsReady = "isready";
    public const string Stop = "stop";

    /// <summary>A search with no deadline, which only <see cref="Stop"/> ends, unless the engine ends it itself.</summary>
    public const string GoInfinite = "go infinite";
    public const string PonderHit = "ponderhit";
    public const string Quit = "quit";

    /// <summary>The check option that tells an engine it may be asked to ponder, so it can budget its time for it.</summary>
    public const string PonderOption = "Ponder";

    /// <summary>The spin option that says how many lines an engine reports side by side, best first.</summary>
    public const string MultiPvOption = "MultiPV";

    /// <summary>The check option that tells an engine it analyses a position instead of playing a game.</summary>
    public const string AnalyseModeOption = "UCI_AnalyseMode";

    /// <summary>The check option that tells an engine its castles are written as the king taking its own rook, as Chess960 needs.</summary>
    public const string Chess960Option = "UCI_Chess960";

    const string EmptyText = "<empty>";

    static readonly string StandardFen = Fen.Format(new Game());

    /// <summary><paramref name="value"/> has passed <see cref="EngineOption.TryAccept"/>.</summary>
    public static string SetOption(EngineOption option, string value) => $"setoption name {option.Name} value {(value is "" ? EmptyText : value)}";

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

    public static UciMessage Parse(string line)
    {
        var words = new Words(line);
        if (words.Next() is "info")
        {
            return TryParseInfo(words, out var info) ? info : new UciMessage.Other(line);
        }

        return line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) switch
        {
            ["id", "name", _, ..] tokens => new UciMessage.IdName(string.Join(' ', tokens.AsSpan(2))),
            ["option", ..] tokens when TryParseOption(tokens.AsSpan(1), out var declared) => new UciMessage.Option(declared),
            ["uciok"] => new UciMessage.UciOk(),
            ["readyok"] => new UciMessage.ReadyOk(),
            ["bestmove", var move, "ponder", var ponder, ..] => new UciMessage.BestMove(move, ponder),
            ["bestmove", var move, ..] => new UciMessage.BestMove(move, null),
            _ => new UciMessage.Other(line),
        };
    }

    static bool TryParseOption(ReadOnlySpan<string> tokens, [NotNullWhen(true)] out EngineOption? declared)
    {
        declared = null;
        var type = tokens.IndexOf("type");
        if (tokens is not ["name", ..] || type < 2 || type + 1 >= tokens.Length)
        {
            return false;
        }

        var name = string.Join(' ', tokens[1..type]);
        var kind = tokens[type + 1];
        var fields = tokens[(type + 2)..];
        string? defaultText = null;
        long? min = null;
        long? max = null;
        var choices = new List<string>();
        for (var at = 0; at < fields.Length;)
        {
            var end = at + 1;
            while (end < fields.Length && (kind == "string" || fields[end] is not ("default" or "min" or "max" or "var")))
            {
                end++;
            }

            var value = string.Join(' ', fields[(at + 1)..end]);
            switch (fields[at])
            {
                case "default":
                    defaultText = value;
                    break;
                case "min":
                    min = Number(value);
                    break;
                case "max":
                    max = Number(value);
                    break;
                case "var":
                    choices.Add(value);
                    break;
                default:
                    return false;
            }

            at = end;
        }

        declared = kind switch
        {
            "check" when bool.TryParse(defaultText, out var on) => new CheckOption(name, on),
            "spin" when Number(defaultText) is { } value && min is { } low && max is { } high => new SpinOption(name, value, low, high),
            "combo" when defaultText is not null && choices.Count > 0 => new ComboOption(name, defaultText, choices),
            "button" => new ButtonOption(name),
            "string" => new StringOption(name, defaultText is null or EmptyText ? "" : defaultText),
            _ => null,
        };
        return declared is not null;
    }

    static bool TryParseInfo(Words words, [NotNullWhen(true)] out UciMessage.Info? info)
    {
        int? depth = null;
        int? selectiveDepth = null;
        int? multiPv = null;
        int? centipawns = null;
        int? mate = null;
        long? nodes = null;
        long? milliseconds = null;
        int? hashFull = null;
        long? tablebaseHits = null;
        var bound = ScoreBound.Exact;
        string[]? pv = null;
        while (words.Next() is { IsEmpty: false } word)
        {
            switch (word)
            {
                case "depth":
                    depth = (int?)Number(words.Next());
                    break;
                case "seldepth":
                    selectiveDepth = (int?)Number(words.Next());
                    break;
                case "multipv":
                    multiPv = (int?)Number(words.Next());
                    break;
                case "cp":
                    centipawns = (int?)Number(words.Next());
                    break;
                case "mate":
                    mate = (int?)Number(words.Next());
                    break;
                case "lowerbound":
                    bound = ScoreBound.Lower;
                    break;
                case "upperbound":
                    bound = ScoreBound.Upper;
                    break;
                case "nodes":
                    nodes = Number(words.Next());
                    break;
                case "time":
                    milliseconds = Number(words.Next());
                    break;
                case "hashfull":
                    hashFull = (int?)Number(words.Next());
                    break;
                case "tbhits":
                    tablebaseHits = Number(words.Next());
                    break;
                case "pv":
                    pv = words.TakeRest();
                    break;
                case "string":
                    words = default;
                    break;
            }
        }

        Score? score = mate is { } moves ? new Score(ScoreKind.Mate, moves, bound)
            : centipawns is { } value ? new Score(ScoreKind.Centipawns, value, bound)
            : null;
        info = depth is { } plies && score is { } scored && pv is not null
            ? new UciMessage.Info(
                new Thinking(
                    plies,
                    scored,
                    pv,
                    milliseconds is { } time ? TimeSpan.FromMilliseconds(time) : null,
                    nodes,
                    selectiveDepth,
                    hashFull,
                    tablebaseHits),
                multiPv ?? 1)
            : null;
        return info is not null;
    }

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

    static long? Number(ReadOnlySpan<char> text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    ref struct Words(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> _rest = text;

        public ReadOnlySpan<char> Next()
        {
            _rest = _rest.TrimStart();
            var end = 0;
            while (end < _rest.Length && !char.IsWhiteSpace(_rest[end]))
            {
                end++;
            }

            var word = _rest[..end];
            _rest = _rest[end..];
            return word;
        }

        public string[] TakeRest()
        {
            var count = 0;
            for (var counting = this; !counting.Next().IsEmpty;)
            {
                count++;
            }

            var words = new string[count];
            for (var at = 0; at < count; at++)
            {
                words[at] = Next().ToString();
            }

            return words;
        }
    }
}
