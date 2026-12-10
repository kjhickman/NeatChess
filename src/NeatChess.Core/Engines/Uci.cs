using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

abstract record UciMessage
{
    UciMessage()
    {
    }

    public sealed record IdName(string Name) : UciMessage;

    public sealed record IdAuthor(string Author) : UciMessage;

    public sealed record Option(EngineOption Declared) : UciMessage;

    public sealed record UciOk : UciMessage;

    public sealed record ReadyOk : UciMessage;

    /// <summary>An <c>info</c> line that carries a depth, a score, and a principal variation. Any other <c>info</c> line is <see cref="Other"/>.</summary>
    public sealed record Info(Thinking Thinking) : UciMessage;

    /// <summary><see cref="Move"/> is the engine's text, which may be <c>(none)</c> or <c>0000</c>.</summary>
    public sealed record BestMove(string Move, string? Ponder) : UciMessage;

    public sealed record Other(string Line) : UciMessage;
}

/// <summary>UCI text in both directions, as pure functions. <see cref="Parse"/> never throws.</summary>
static class Uci
{
    public const string Hello = "uci";
    public const string IsReady = "isready";
    public const string NewGame = "ucinewgame";
    public const string Stop = "stop";
    public const string PonderHit = "ponderhit";
    public const string Quit = "quit";

    /// <summary>The check option that tells an engine it may be asked to ponder, so it can budget its time for it.</summary>
    public const string PonderOption = "Ponder";

    const string EmptyText = "<empty>";

    /// <summary><paramref name="value"/> has passed <see cref="EngineOption.TryAccept"/>, or is null to press a button.</summary>
    public static string SetOption(EngineOption option, string? value) => value switch
    {
        null => $"setoption name {option.Name}",
        "" => $"setoption name {option.Name} value {EmptyText}",
        _ => $"setoption name {option.Name} value {value}",
    };

    public static string Position(Position start, ReadOnlySpan<Move> moves)
    {
        var text = new StringBuilder("position ");
        text.Append(EngineNotation.IsStandardStart(start) ? "startpos" : $"fen {Fen.Format(start)}");
        if (!moves.IsEmpty)
        {
            text.Append(" moves");
            foreach (var move in moves)
            {
                text.Append(' ').Append(move.ToString());
            }
        }

        return text.ToString();
    }

    public static string Go(SearchLimit limit) => $"go {MoveTime(limit)}";

    /// <summary>
    /// Thinks on the position it was sent, with no deadline, until <see cref="PonderHit"/> turns it into a search under
    /// <paramref name="limit"/> or <see cref="Stop"/> ends it.
    /// </summary>
    public static string GoPonder(SearchLimit limit) => $"go ponder {MoveTime(limit)}";

    public static UciMessage Parse(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) switch
    {
        ["id", "name", _, ..] tokens => new UciMessage.IdName(string.Join(' ', tokens.AsSpan(2))),
        ["id", "author", _, ..] tokens => new UciMessage.IdAuthor(string.Join(' ', tokens.AsSpan(2))),
        ["option", ..] tokens when TryParseOption(tokens.AsSpan(1), out var declared) => new UciMessage.Option(declared),
        ["uciok"] => new UciMessage.UciOk(),
        ["readyok"] => new UciMessage.ReadyOk(),
        ["info", ..] tokens when TryParseInfo(tokens.AsSpan(1), out var thinking) => new UciMessage.Info(thinking),
        ["bestmove", var move, "ponder", var ponder, ..] => new UciMessage.BestMove(move, ponder),
        ["bestmove", var move, ..] => new UciMessage.BestMove(move, null),
        _ => new UciMessage.Other(line),
    };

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
            "string" => new TextOption(name, defaultText is null or EmptyText ? "" : defaultText, TextKind.Plain),
            _ => null,
        };
        return declared is not null;
    }

    static bool TryParseInfo(ReadOnlySpan<string> tokens, [NotNullWhen(true)] out Thinking? thinking)
    {
        int? depth = null;
        int? selectiveDepth = null;
        int? centipawns = null;
        int? mate = null;
        long? nodes = null;
        long? milliseconds = null;
        var bound = ScoreBound.Exact;
        string[]? pv = null;
        for (var at = 0; at < tokens.Length; at++)
        {
            switch (tokens[at])
            {
                case "depth":
                    depth = (int?)Number(tokens, ++at);
                    break;
                case "seldepth":
                    selectiveDepth = (int?)Number(tokens, ++at);
                    break;
                case "cp":
                    centipawns = (int?)Number(tokens, ++at);
                    break;
                case "mate":
                    mate = (int?)Number(tokens, ++at);
                    break;
                case "lowerbound":
                    bound = ScoreBound.Lower;
                    break;
                case "upperbound":
                    bound = ScoreBound.Upper;
                    break;
                case "nodes":
                    nodes = Number(tokens, ++at);
                    break;
                case "time":
                    milliseconds = Number(tokens, ++at);
                    break;
                case "pv":
                    pv = tokens[(at + 1)..].ToArray();
                    at = tokens.Length;
                    break;
                case "string":
                    at = tokens.Length;
                    break;
            }
        }

        Score? score = mate is { } moves ? new Score(ScoreKind.Mate, moves, bound)
            : centipawns is { } value ? new Score(ScoreKind.Centipawns, value, bound)
            : null;
        thinking = depth is { } plies && score is { } scored && pv is not null
            ? new Thinking(plies, scored, pv, milliseconds is { } time ? TimeSpan.FromMilliseconds(time) : null, nodes, selectiveDepth)
            : null;
        return thinking is not null;
    }

    static string MoveTime(SearchLimit limit) =>
        string.Create(CultureInfo.InvariantCulture, $"movetime {(long)Math.Ceiling(limit.Own.Left.TotalMilliseconds)}");

    static long? Number(ReadOnlySpan<string> tokens, int at) => at < tokens.Length ? Number(tokens[at]) : null;

    static long? Number(string? text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
}
