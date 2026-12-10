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

    /// <summary>
    /// A line of <c>ply score time nodes pv</c>. A move in parentheses is a ponder guess, and it is never part of the principal
    /// variation. When the line opens with one, the line is thinking on the opponent's time: <see cref="Guess"/> is the text after
    /// the opening parenthesis, up to the closing one or the end of the line, without a move number, and the principal variation
    /// is the moves after the closing parenthesis. Otherwise <see cref="Guess"/> is null, and the principal variation stops at a
    /// move in parentheses. Move numbers such as <c>12.</c> and <c>12...</c> are left out of the variation.
    /// </summary>
    public sealed record ThinkingLine(Thinking Thinking, string? Guess) : XboardMessage;

    public sealed record Resign : XboardMessage;

    /// <summary><c>Illegal move</c> or <c>Error</c>: the engine refused something it was sent. <see cref="Line"/> is all it wrote.</summary>
    public sealed record Refused(string Line) : XboardMessage;

    public sealed record Result(string Score, string Comment) : XboardMessage;

    public sealed record Other(string Line) : XboardMessage;
}

readonly record struct XboardFeature(string Key, string Value);

/// <summary>
/// What an engine offered in its <c>feature</c> lines, with the protocol's defaults for anything it left out. <see cref="Done"/> is
/// null until the engine mentions it, false after <c>done=0</c>, and true after <c>done=1</c>. <see cref="Time"/> says whether the
/// engine wants <c>time</c> and <c>otim</c> before it moves, which CECP turns on until the engine sends <c>time=0</c>.
/// </summary>
sealed record XboardFeatures(string? MyName, bool Ping, bool SetBoard, bool UserMove, bool Time, IReadOnlyList<EngineOption> Options, bool? Done)
{
    public static readonly XboardFeatures Defaults = new(null, Ping: false, SetBoard: false, UserMove: false, Time: true, Options: [], Done: null);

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
        "time" when Flag(pair.Value) is { } on => (this with { Time = on }, true),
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

    /// <summary>
    /// The standing control an engine keeps until <see cref="New"/>: <c>level</c> or <c>st</c>, then <c>sd</c> when the limit has a
    /// depth.
    /// </summary>
    /// <remarks>
    /// <c>level</c> takes the moves per period, or 0 for the whole game, then the base time in minutes, or minutes and seconds
    /// rounded up when it isn't whole minutes, then the increment in seconds. An hourglass has no form of its own, so it goes as a
    /// whole-game <c>level</c> and <see cref="Times"/> carries the time that moves between the clocks. <c>st</c> takes whole
    /// seconds, so the move time rounds up.
    /// </remarks>
    /// <example>
    /// <code>
    /// level 0 5 3
    /// level 40 90 30
    /// level 0 0:30 0
    /// level 0 1 0.5
    /// st 2
    /// sd 12
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">The limit has a node count, which CECP can't send.</exception>
    public static string[] Controls(SearchLimit limit)
    {
        if (limit.Nodes is not null)
        {
            throw new ArgumentException("CECP has no node limit.", nameof(limit));
        }

        var control = limit.Control switch
        {
            TimeControl.Periods periods => Level(periods.Moves ?? 0, periods.Time, periods.Increment),
            TimeControl.Hourglass hourglass => Level(0, hourglass.Time, TimeSpan.Zero),
            TimeControl.PerMove => string.Create(CultureInfo.InvariantCulture, $"st {Math.Max(1, (long)Math.Ceiling(limit.Own.Left.TotalSeconds))}"),
            var other => throw new ArgumentOutOfRangeException(nameof(limit), other, null),
        };
        return limit.Depth is { } depth ? [control, string.Create(CultureInfo.InvariantCulture, $"sd {depth}")] : [control];
    }

    /// <summary>
    /// The clocks an engine is told right before it moves: <c>time</c> for its own and <c>otim</c> for its opponent's, in
    /// centiseconds, floored and never below 1. No <c>otim</c> for an opponent without a clock, and no lines at all for a
    /// <see cref="TimeControl.PerMove"/> control, which <c>st</c> already gives.
    /// </summary>
    /// <example><c>["time 6100", "otim 5700"]</c></example>
    public static string[] Times(SearchLimit limit) => limit.Control switch
    {
        TimeControl.PerMove => [],
        TimeControl.Periods or TimeControl.Hourglass => limit.Opponent is { } opponent
            ? [Centiseconds("time", limit.Own), Centiseconds("otim", opponent)]
            : [Centiseconds("time", limit.Own)],
        var other => throw new ArgumentOutOfRangeException(nameof(limit), other, null),
    };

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
            [var ply, var score, var time, var nodes, .. var rest]
                when Number(ply) is { } depth && Number(score) is { } value && Number(time) is { } centiseconds && Number(nodes) is { } searched =>
                ThinkingLine((int)depth, ReadScore((int)value), TimeSpan.FromMilliseconds(centiseconds * 10), searched, rest),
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

    static string Level(int moves, TimeSpan time, TimeSpan increment)
    {
        var seconds = (long)Math.Ceiling(time.TotalSeconds);
        var basis = seconds % 60 == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
        return string.Create(CultureInfo.InvariantCulture, $"level {moves} {basis} {increment.TotalSeconds:0.###}");
    }

    static string Centiseconds(string name, ClockTime clock) =>
        string.Create(CultureInfo.InvariantCulture, $"{name} {Math.Max(1, (long)Math.Floor(clock.Left.TotalMilliseconds / 10))}");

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

    static XboardMessage.ThinkingLine ThinkingLine(int depth, Score score, TimeSpan time, long nodes, string[] variation)
    {
        if (variation is not [['(', ..], ..])
        {
            return new(new Thinking(depth, score, Moves(variation), time, nodes, SelectiveDepth: null), Guess: null);
        }

        var opened = string.Join(' ', variation)[1..];
        var close = opened.IndexOf(')');
        var (guess, afterTheGuess) = close < 0 ? (opened, "") : (opened[..close], opened[(close + 1)..]);
        var pv = Moves(afterTheGuess.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return new(new Thinking(depth, score, pv, time, nodes, SelectiveDepth: null), WithoutMoveNumber(guess));
    }

    static string[] Moves(string[] tokens) =>
        [.. tokens.TakeWhile(token => !token.StartsWith('(')).Select(WithoutMoveNumber).Where(move => move.Length > 0)];

    static string WithoutMoveNumber(string text)
    {
        var move = text.AsSpan().Trim();
        var digits = move.IndexOfAnyExceptInRange('0', '9');
        return (digits > 0 && move[digits] == '.' ? move[digits..].TrimStart('.').TrimStart() : move).ToString();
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
