using System.Collections.Concurrent;
using ChessLite;
using ChessLite.Parsing;

/// <summary>
/// A chess engine for tests. It plays the first legal move ChessLite generates, so its moves are legal and the same on every run.
/// </summary>
/// <remarks>
/// It speaks UCI. Its flags script misbehavior:
/// <c>--mute</c> never answers the handshake,
/// <c>--exit-on-go CODE</c> writes <c>exiting with code CODE</c> to standard error and exits with CODE when asked to search,
/// <c>--think MS</c> waits that long before moving unless told to stop,
/// <c>--budget N</c> thinks for 1/N of its own time left instead, read from <c>wtime</c> or <c>btime</c> for the side it moves for,
/// or for the whole <c>movetime</c> when one is sent, and as <c>--think</c> says when it is told no time,
/// <c>--ignore-stop</c> keeps thinking when told to stop,
/// <c>--ignore-quit</c> keeps running after <c>quit</c>,
/// <c>--move TEXT</c> answers every search with TEXT,
/// <c>--before-move TEXT</c> writes TEXT right before each <c>bestmove</c>,
/// <c>--log PATH</c> writes its process id to PATH and then every line it receives,
/// <c>--log-dir DIR</c> writes the same to DIR/PID.log, where PID is its process id, so every process started with one DIR keeps
/// its own journal,
/// <c>--banner TEXT</c> writes TEXT as soon as it starts, before it reads anything,
/// <c>--stderr TEXT</c> writes TEXT to standard error as soon as it starts, before it reads anything,
/// <c>--quiet-after N</c> reports its thinking for its first N moves only,
/// <c>--reports N</c> reports N lines of thinking on each move instead of one,
/// <c>--report-at-start</c> reports its thinking as soon as it starts to think, and none when it moves,
/// <c>--variation N</c> gives each line of thinking a variation of N moves: MOVE, then the first legal reply, and so on,
/// <c>--hold PATH</c> makes <c>--report-at-start</c> report only its first line at once, and the others when the file PATH
/// exists. It goes on answering while it waits for the file,
/// <c>--multipv N</c> marks each line of thinking <c>multipv 1</c> and follows it with
/// <c>info depth DEPTH multipv RANK score cp -50 nodes 1 time 1 pv OTHER</c> for each RANK from 2 to N, where OTHER is the RANKth
/// legal move, or MOVE when there is none, with its variation under <c>--variation</c>,
/// <c>--analysis-options MAX</c> also declares MultiPV (spin, from 1 to MAX) and UCI_AnalyseMode (check), and reports as many lines
/// as <c>setoption name MultiPV</c> says, at most MAX and at most one for each legal move, in place of <c>--multipv</c>,
/// <c>--end-infinite</c> answers <c>go infinite</c> with <c>bestmove</c> right after its report, as an engine that finds a mate may,
/// <c>--mate N</c> scores its best line <c>mate N</c> instead of in centipawns,
/// <c>--worst-first</c> writes the lines of each depth from the last rank up to the best, as an engine that ranks out of order may,
/// <c>--nodes N</c> reports <c>nodes N</c> in place of <c>nodes 1</c> on each line of thinking, a speed of N thousand nodes a second,
/// <c>--hashfull N</c> adds <c>hashfull N</c> to each line of thinking,
/// <c>--tbhits N</c> adds <c>tbhits N</c> to each line of thinking.
/// Before each move it reports its thinking on that move: for each DEPTH from 1 to N, <c>info depth DEPTH score cp SCORE nodes 1
/// time 1 pv MOVE</c>, where SCORE is 10 for each depth past 1.
/// <c>go infinite</c> reports that thinking as soon as it starts, under <c>--hold</c> as <c>--report-at-start</c> does, and then
/// thinks with no deadline: it answers <c>bestmove</c> only when told <c>stop</c>, and reports nothing more then.
/// It declares Hash (spin), Ponder (check), Style (combo), Clear Hash (button), Book (string), and UCI_Chess960 (check).
/// Told <c>setoption name UCI_Chess960 value true</c>, it reads and writes each castle as the king taking its own rook.
/// Told <c>setoption name Ponder value true</c>, it answers <c>bestmove MOVE ponder GUESS</c>, where GUESS is the first legal move
/// after MOVE, unless <c>--move</c> is set or no move follows MOVE. <c>go ponder</c> makes it ponder with no deadline, so it never
/// moves on its own, and it reports <c>info depth 2 score cp 7 nodes 1 time 1 pv REPLY</c>, where REPLY is the first legal move in
/// the pondered position, even under <c>--quiet-after</c>. <c>ponderhit</c> turns pondering into a search timed as that
/// <c>go ponder</c> says, and <c>stop</c> while pondering answers <c>bestmove</c> for the pondered position.
/// </remarks>
public static class ScriptedEngine
{
    const int UnplayablePosition = 4;

    static readonly TimeSpan HoldCheck = TimeSpan.FromMilliseconds(5);

    public static int Main(string[] args) => new Conversation(Script.Parse(args)).Run();

    sealed record Script
    {
        public bool Mute { get; init; }

        public int? ExitOnGo { get; init; }

        public TimeSpan Think { get; init; }

        public int? Budget { get; init; }

        public bool IgnoreStop { get; init; }

        public bool IgnoreQuit { get; init; }

        public string? Move { get; init; }

        public string? BeforeMove { get; init; }

        public string? Log { get; init; }

        public string? Banner { get; init; }

        public string? Stderr { get; init; }

        public int? QuietAfter { get; init; }

        public int Reports { get; init; } = 1;

        public bool ReportAtStart { get; init; }

        public int Variation { get; init; } = 1;

        public string? Hold { get; init; }

        public int? MultiPv { get; init; }

        public int? AnalysisOptions { get; init; }

        public bool EndInfinite { get; init; }

        public int? Mate { get; init; }

        public bool WorstFirst { get; init; }

        public long Nodes { get; init; } = 1;

        public int? HashFull { get; init; }

        public long? TablebaseHits { get; init; }

        public static Script Parse(string[] args)
        {
            var script = new Script();
            for (var at = 0; at < args.Length; at++)
            {
                script = args[at] switch
                {
                    "--mute" => script with { Mute = true },
                    "--exit-on-go" => script with { ExitOnGo = int.Parse(args[++at]) },
                    "--think" => script with { Think = TimeSpan.FromMilliseconds(int.Parse(args[++at])) },
                    "--budget" => script with { Budget = int.Parse(args[++at]) },
                    "--ignore-stop" => script with { IgnoreStop = true },
                    "--ignore-quit" => script with { IgnoreQuit = true },
                    "--move" => script with { Move = args[++at] },
                    "--before-move" => script with { BeforeMove = args[++at] },
                    "--log" => script with { Log = args[++at] },
                    "--log-dir" => script with { Log = Path.Combine(args[++at], $"{Environment.ProcessId}.log") },
                    "--banner" => script with { Banner = args[++at] },
                    "--stderr" => script with { Stderr = args[++at] },
                    "--quiet-after" => script with { QuietAfter = int.Parse(args[++at]) },
                    "--reports" => script with { Reports = int.Parse(args[++at]) },
                    "--report-at-start" => script with { ReportAtStart = true },
                    "--variation" => script with { Variation = int.Parse(args[++at]) },
                    "--hold" => script with { Hold = args[++at] },
                    "--multipv" => script with { MultiPv = int.Parse(args[++at]) },
                    "--analysis-options" => script with { AnalysisOptions = int.Parse(args[++at]) },
                    "--end-infinite" => script with { EndInfinite = true },
                    "--mate" => script with { Mate = int.Parse(args[++at]) },
                    "--worst-first" => script with { WorstFirst = true },
                    "--nodes" => script with { Nodes = long.Parse(args[++at]) },
                    "--hashfull" => script with { HashFull = int.Parse(args[++at]) },
                    "--tbhits" => script with { TablebaseHits = long.Parse(args[++at]) },
                    var flag => throw new ArgumentException($"Unknown flag {flag}."),
                };
            }

            return script;
        }
    }

    sealed class Conversation(Script script)
    {
        readonly BlockingCollection<string> _heard = [];
        readonly StreamWriter? _log = script.Log is { } path
            ? new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true }
            : null;
        Search? _search;
        string? _heldMove;
        int _moves;
        bool _ponder;
        bool _chess960;
        int? _multiPv;
        TimeSpan _ponderhitThinks;

        Game Game { get; set; } = new();

        bool IsPondering => _search is { Due: null, Infinite: false };

        bool IsQuiet => script.QuietAfter is { } quiet && _moves >= quiet;

        public int Run()
        {
            _log?.WriteLine(Environment.ProcessId);
            if (script.Banner is { } banner)
            {
                Say(banner);
            }

            if (script.Stderr is { } complaint)
            {
                Console.Error.WriteLine(complaint);
            }

            new Thread(Listen) { IsBackground = true }.Start();
            while (!_heard.IsCompleted)
            {
                var untilDue = _search?.Due is { } due ? Max(due - DateTime.UtcNow, TimeSpan.Zero) : Timeout.InfiniteTimeSpan;
                var patience = _heldMove is null || untilDue == TimeSpan.Zero ? untilDue : HoldCheck;
                if (_heard.TryTake(out var line, patience))
                {
                    if (Hear(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)) is { } exitCode)
                    {
                        return exitCode;
                    }
                }
                else if (_heldMove is { } held && untilDue != TimeSpan.Zero)
                {
                    if (File.Exists(script.Hold))
                    {
                        _heldMove = null;
                        ReportThinking(held, first: 2, last: script.Reports);
                    }
                }
                else if (!_heard.IsCompleted)
                {
                    MoveNow();
                }
            }

            return 0;
        }

        static void Say(string line) => Console.Out.WriteLine(line);

        void StartThinking(TimeSpan think)
        {
            _search = new Search(DateTime.UtcNow + think);
            if (script.ReportAtStart)
            {
                ReportAtStart();
            }

            if (think == TimeSpan.Zero)
            {
                MoveNow();
            }
        }

        void StartAnalysing()
        {
            _search = new Search(Due: null, Infinite: true);
            ReportAtStart();
            if (script.EndInfinite)
            {
                MoveNow();
            }
        }

        void ReportAtStart()
        {
            var held = script.Hold is not null;
            ReportThinking(Choice, first: 1, last: held ? 1 : script.Reports);
            _heldMove = held ? Choice : null;
        }

        TimeSpan ThinkTime(TimeSpan? moveTime, TimeSpan? timeLeft) => (script.Budget, moveTime, timeLeft) switch
        {
            (null, _, _) => script.Think,
            (_, { } fixedTime, _) => fixedTime,
            ({ } share, null, { } left) => left / share,
            _ => script.Think,
        };

        void MoveNow()
        {
            if (_search is { } search)
            {
                (_search, _heldMove) = (null, null);
                var move = Choice;
                if (!script.ReportAtStart && !search.Infinite)
                {
                    ReportThinking(move, first: 1, last: script.Reports);
                }

                if (script.BeforeMove is { } line)
                {
                    Say(line);
                }

                Move(move);
                _moves++;
            }
        }

        string Choice => script.Move ?? FirstLegalMove(Game) ?? "0000";

        void ReportThinking(string move, int first, int last)
        {
            if (IsQuiet)
            {
                return;
            }

            for (var depth = first; depth <= last; depth++)
            {
                Report(depth, 10 * (depth - 1), move);
            }
        }

        string Variation(string move)
        {
            var line = Game.Clone();
            var moves = new List<string>();
            for (var next = move; next is not null && moves.Count < script.Variation; next = FirstLegalMove(line))
            {
                moves.Add(next);
                if (!line.Position.TryParseUciMove(next, _chess960, out var legal))
                {
                    break;
                }

                line.MakeMove(legal);
            }

            return string.Join(' ', moves);
        }

        string? FirstLegalMove(Game game) => LegalMove(game, 0);

        string? LegalMove(Game game, int at)
        {
            var moves = game.Position.GetLegalMoves();
            return moves.Length > at ? Uci.Format(moves[at], _chess960) : null;
        }

        int? Ranks => _multiPv is { } asked ? Math.Clamp(Game.Position.GetLegalMoves().Length, 1, asked) : script.MultiPv;

        void Listen()
        {
            while (Console.In.ReadLine() is { } line)
            {
                _log?.WriteLine(line);
                _heard.Add(line);
            }

            _heard.CompleteAdding();
        }

        static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;

        int? Hear(string[] words)
        {
            switch (words)
            {
                case ["uci"] when !script.Mute:
                    Say("id name Fake");
                    Say("id author NeatChess");
                    Say("option name Hash type spin default 16 min 1 max 1024");
                    Say("option name Ponder type check default false");
                    Say("option name Style type combo default Normal var Solid var Normal var Risky");
                    Say("option name Clear Hash type button");
                    Say("option name Book type string default <empty>");
                    Say("option name UCI_Chess960 type check default false");
                    if (script.AnalysisOptions is { } most)
                    {
                        Say($"option name MultiPV type spin default 1 min 1 max {most}");
                        Say("option name UCI_AnalyseMode type check default false");
                    }

                    Say("uciok");
                    break;
                case ["setoption", "name", "Ponder", "value", var value] when bool.TryParse(value, out var on):
                    _ponder = on;
                    break;
                case ["setoption", "name", "UCI_Chess960", "value", var value] when bool.TryParse(value, out var on):
                    _chess960 = on;
                    break;
                case ["setoption", "name", "MultiPV", "value", var value] when script.AnalysisOptions is { } allowed && int.TryParse(value, out var lines):
                    _multiPv = Math.Clamp(lines, 1, allowed);
                    break;
                case ["isready"]:
                    Say("readyok");
                    break;
                case ["position", .. var setup]:
                    if (!TrySetUp(setup))
                    {
                        return UnplayablePosition;
                    }

                    break;
                case ["go", ..] when script.ExitOnGo is { } exitCode:
                    Console.Error.WriteLine($"exiting with code {exitCode}");
                    return exitCode;
                case ["go", "infinite"]:
                    StartAnalysing();
                    break;
                case ["go", "ponder", .. var fields]:
                    _ponderhitThinks = ThinkTimeFor(fields);
                    _search = new Search(Due: null);
                    if (FirstLegalMove(Game) is { } reply)
                    {
                        Say($"info depth 2 score cp 7 nodes 1 time 1 pv {reply}");
                    }

                    break;
                case ["go", .. var fields]:
                    StartThinking(ThinkTimeFor(fields));
                    break;
                case ["ponderhit"] when IsPondering:
                    StartThinking(_ponderhitThinks);
                    break;
                case ["stop"] when !script.IgnoreStop:
                    MoveNow();
                    break;
                case ["quit"] when !script.IgnoreQuit:
                    return 0;
            }

            return null;
        }

        void Report(int depth, int centipawns, string move)
        {
            var ranks = Ranks;
            var score = script.Mate is { } mate ? $"mate {mate}" : $"cp {centipawns}";
            var tables = $"{(script.HashFull is { } hash ? $" hashfull {hash}" : "")}{(script.TablebaseHits is { } hits ? $" tbhits {hits}" : "")}";
            var lines = new List<string> { $"info depth {depth}{(ranks is null ? "" : " multipv 1")} score {score} nodes {script.Nodes} time 1{tables} pv {Line(move)}" };
            for (var rank = 2; rank <= ranks; rank++)
            {
                lines.Add($"info depth {depth} multipv {rank} score cp -50 nodes {script.Nodes} time 1{tables} pv {Line(LegalMove(Game, rank - 1) ?? move)}");
            }

            if (script.WorstFirst)
            {
                lines.Reverse();
            }

            lines.ForEach(Say);
        }

        string Line(string move) => script.Variation > 1 ? Variation(move) : move;

        void Move(string move) => Say(Guess(move) is { } reply ? $"bestmove {move} ponder {reply}" : $"bestmove {move}");

        TimeSpan ThinkTimeFor(string[] fields) =>
            ThinkTime(Milliseconds(fields, "movetime"), Milliseconds(fields, Game.Position.SideToMove == PlayerColor.White ? "wtime" : "btime"));

        static TimeSpan? Milliseconds(string[] fields, string name) =>
            Array.IndexOf(fields, name) is >= 0 and var at && at + 1 < fields.Length && long.TryParse(fields[at + 1], out var milliseconds)
                ? TimeSpan.FromMilliseconds(milliseconds)
                : null;

        string? Guess(string move)
        {
            if (!_ponder || script.Move is not null || !Game.Position.TryParseUciMove(move, _chess960, out var played))
            {
                return null;
            }

            var after = Game.Clone();
            after.MakeMove(played);
            return FirstLegalMove(after);
        }

        bool TrySetUp(string[] setup)
        {
            var moves = Array.IndexOf(setup, "moves");
            var board = moves < 0 ? setup : setup[..moves];
            if (board is ["fen", .. var fen])
            {
                if (!Fen.TryParse(string.Join(' ', fen), out var position))
                {
                    return false;
                }

                Game = new Game(position!);
            }
            else
            {
                Game = new Game();
            }

            foreach (var text in moves < 0 ? [] : setup[(moves + 1)..])
            {
                if (!Game.Position.TryParseUciMove(text, _chess960, out var move))
                {
                    return false;
                }

                Game.MakeMove(move);
            }

            return true;
        }

        readonly record struct Search(DateTime? Due, bool Infinite = false);
    }
}
