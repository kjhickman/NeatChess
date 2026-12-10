using System.Globalization;
using ChessLite.Parsing;
using ChessLite.State;

abstract record XboardMessage
{
    XboardMessage()
    {
    }

    public sealed record Features(IReadOnlyList<XboardFeature> Pairs) : XboardMessage;

    public sealed record Pong(int Number) : XboardMessage;

    /// <summary>
    /// The engine's move: <c>move MOVE</c>, or the older <c>NUMBER ... MOVE</c> that GNU Chess still sends. <c>NUMBER. MOVE</c>
    /// without the dots is GNU Chess echoing the opponent's move, and <c>My move is : MOVE</c> repeats the numbered form. Both are
    /// <see cref="Other"/>, so no move counts twice.
    /// </summary>
    public sealed record Move(string Text) : XboardMessage;

    /// <summary>A line of <c>ply score time nodes pv</c>. The principal variation stops at a move in parentheses, which is a ponder guess.</summary>
    public sealed record ThinkingLine(Thinking Thinking) : XboardMessage;

    public sealed record Resign : XboardMessage;

    /// <summary><c>Illegal move</c> or <c>Error</c>: the engine refused something it was sent. <see cref="Line"/> is all it wrote.</summary>
    public sealed record Refused(string Line) : XboardMessage;

    public sealed record Result(string Score, string Comment) : XboardMessage;

    public sealed record Other(string Line) : XboardMessage;
}

readonly record struct XboardFeature(string Key, string Value);

/// <summary>
/// What an engine offered in its <c>feature</c> lines, with the protocol's defaults for anything it left out. <see cref="Done"/> is
/// null until the engine mentions it, false after <c>done=0</c>, and true after <c>done=1</c>.
/// </summary>
sealed record XboardFeatures(string? MyName, bool Ping, bool SetBoard, bool UserMove, IReadOnlyList<EngineOption> Options, bool? Done)
{
    public static readonly XboardFeatures Defaults = new(null, Ping: false, SetBoard: false, UserMove: false, Options: [], Done: null);

    /// <summary>
    /// Applies one pair and says whether to answer <c>accepted</c> or <c>rejected</c>. A feature these properties don't hold is
    /// rejected, and so is <c>san=1</c>.
    /// </summary>
    public (XboardFeatures Features, bool Accepted) With(XboardFeature pair) => pair.Key switch
    {
        "myname" => (this with { MyName = pair.Value }, true),
        "ping" when Flag(pair.Value) is { } on => (this with { Ping = on }, true),
        "setboard" when Flag(pair.Value) is { } on => (this with { SetBoard = on }, true),
        "usermove" when Flag(pair.Value) is { } on => (this with { UserMove = on }, true),
        "done" when Flag(pair.Value) is { } on => (this with { Done = on }, true),
        "option" when Xboard.ParseOption(pair.Value) is { } option => (this with { Options = [.. Options, option] }, true),
        "san" => (this, pair.Value == "0"),
        _ => (this, false),
    };

    static bool? Flag(string value) => value switch
    {
        "1" => true,
        "0" => false,
        _ => null,
    };
}

/// <summary>Chess Engine Communication Protocol version 2 text in both directions, as pure functions. <see cref="Parse"/> never throws.</summary>
static class Xboard
{
    public const string Mode = "xboard";
    public const string Version = "protover 2";
    public const string New = "new";
    public const string Force = "force";
    public const string Go = "go";
    public const string MoveNow = "?";
    public const string Post = "post";
    public const string Pondering = "hard";
    public const string NoPondering = "easy";
    public const string Quit = "quit";

    const string ChoiceSeparator = "///";
    const int MateScore = 100000;

    public static string Accepted(string key) => $"accepted {key}";

    public static string Rejected(string key) => $"rejected {key}";

    public static string Ping(int number) => string.Create(CultureInfo.InvariantCulture, $"ping {number}");

    public static string SetBoard(Position position) => $"setboard {Fen.Format(position)}";

    /// <summary><c>usermove MOVE</c> for an engine that asked for <c>usermove=1</c>, otherwise the bare move.</summary>
    public static string UserMove(ChessLite.Movement.Move move, bool prefixed) => prefixed ? $"usermove {move}" : move.ToString();

    /// <summary><paramref name="value"/> has passed <see cref="EngineOption.TryAccept"/>, or is null to press a button.</summary>
    public static string Option(EngineOption option, string? value) => (option, value) switch
    {
        (_, null) => $"option {option.Name}",
        (CheckOption, "true") => $"option {option.Name}=1",
        (CheckOption, _) => $"option {option.Name}=0",
        _ => $"option {option.Name}={value}",
    };

    /// <summary><c>st</c> takes whole seconds, so the move time rounds up.</summary>
    public static string Limit(SearchLimit limit) =>
        string.Create(CultureInfo.InvariantCulture, $"st {(long)Math.Ceiling(limit.Own.Left.TotalSeconds)}");

    public static XboardMessage Parse(string line)
    {
        var text = line.Trim();
        if (text.StartsWith("Illegal move", StringComparison.Ordinal) || text.StartsWith("Error (", StringComparison.Ordinal))
        {
            return new XboardMessage.Refused(text);
        }

        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) switch
        {
            ["feature", ..] => new XboardMessage.Features(ParsePairs(text.AsSpan("feature".Length))),
            ["pong", var number] when Number(number) is { } pong => new XboardMessage.Pong((int)pong),
            ["move", var move] => new XboardMessage.Move(move),
            [var number, "...", var move] when IsMoveNumber(number) => new XboardMessage.Move(move),
            ["resign"] => new XboardMessage.Resign(),
            ["1-0" or "0-1" or "1/2-1/2", ..] tokens => new XboardMessage.Result(tokens[0], Comment(text)),
            [var ply, var score, var time, var nodes, .. var pv]
                when Number(ply) is { } depth && Number(score) is { } value && Number(time) is { } centiseconds && Number(nodes) is { } searched =>
                new XboardMessage.ThinkingLine(new Thinking(
                    (int)depth,
                    ReadScore((int)value),
                    [.. pv.TakeWhile(move => !move.StartsWith('('))],
                    TimeSpan.FromMilliseconds(centiseconds * 10),
                    searched,
                    SelectiveDepth: null)),
            _ => new XboardMessage.Other(line),
        };
    }

    /// <summary>Parses the value of <c>feature option="NAME -KIND …"</c>, or returns null when it isn't a declaration.</summary>
    public static EngineOption? ParseOption(string value)
    {
        var mark = value.IndexOf(" -", StringComparison.Ordinal);
        if (mark <= 0)
        {
            return null;
        }

        var name = value[..mark];
        var kind = value[(mark + 2)..];
        var argument = "";
        if (kind.IndexOf(' ') is >= 0 and var space)
        {
            argument = kind[(space + 1)..].Trim();
            kind = kind[..space];
        }

        return kind switch
        {
            "check" when argument is "0" or "1" => new CheckOption(name, argument == "1"),
            "spin" or "slider" when Numbers(argument) is [var number, var min, var max] => new SpinOption(name, number, min, max),
            "combo" when argument.Length > 0 => Combo(name, argument),
            "button" or "save" or "reset" => new ButtonOption(name),
            "string" => new TextOption(name, argument, TextKind.Plain),
            "file" => new TextOption(name, argument, TextKind.File),
            "path" => new TextOption(name, argument, TextKind.Folder),
            _ => null,
        };
    }

    static ComboOption Combo(string name, string argument)
    {
        var marked = argument.Split(ChoiceSeparator, StringSplitOptions.TrimEntries);
        string[] choices = [.. marked.Select(choice => choice.TrimStart('*'))];
        var chosen = Array.FindIndex(marked, choice => choice.StartsWith('*'));
        return new ComboOption(name, choices[Math.Max(chosen, 0)], choices);
    }

    static List<XboardFeature> ParsePairs(ReadOnlySpan<char> text)
    {
        var pairs = new List<XboardFeature>();
        while (true)
        {
            text = text.TrimStart();
            var equals = text.IndexOf('=');
            if (equals <= 0)
            {
                return pairs;
            }

            var key = text[..equals];
            text = text[(equals + 1)..];
            var quoted = text is ['"', ..];
            var end = quoted ? text[1..].IndexOf('"') : text.IndexOfAny(' ', '\t');
            if (quoted && end < 0)
            {
                return pairs;
            }

            var value = quoted ? text.Slice(1, end) : end < 0 ? text : text[..end];
            pairs.Add(new XboardFeature(key.ToString(), value.ToString()));
            text = text[(quoted ? end + 2 : value.Length)..];
        }
    }

    static string Comment(string text)
    {
        var open = text.IndexOf('{');
        var close = text.LastIndexOf('}');
        return open >= 0 && close > open ? text[(open + 1)..close] : "";
    }

    static Score ReadScore(int value) => value switch
    {
        > MateScore => Score.MateIn(value - MateScore),
        < -MateScore => Score.MateIn(value + MateScore),
        _ => Score.Centipawns(value),
    };

    static bool IsMoveNumber(string token) =>
        token is [.. var digits, '.'] && digits.Length > 0 && digits.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0;

    static long[] Numbers(string text)
    {
        var numbers = new List<long>();
        foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Number(token) is not { } number)
            {
                return [];
            }

            numbers.Add(number);
        }

        return [.. numbers];
    }

    static long? Number(string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
}
