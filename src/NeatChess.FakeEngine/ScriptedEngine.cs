using System.Collections.Concurrent;
using ChessLite;
using ChessLite.Movement;

/// <summary>
/// A chess engine for tests. It plays the first legal move ChessLite generates, so its moves are legal and the same on every run.
/// </summary>
/// <remarks>
/// It speaks UCI. Its flags script misbehavior:
/// <c>--mute</c> never answers the handshake,
/// <c>--exit-on-go CODE</c> exits with CODE when asked to search,
/// <c>--think MS</c> waits that long before moving unless told to stop,
/// <c>--budget N</c> thinks for 1/N of its own time left instead, read from <c>wtime</c> or <c>btime</c> for the side it moves for,
/// or for the whole <c>movetime</c> when one is sent, and as <c>--think</c> says when it is told no time,
/// <c>--ignore-stop</c> keeps thinking when told to stop,
/// <c>--ignore-quit</c> keeps running after <c>quit</c>,
/// <c>--move TEXT</c> answers every search with TEXT,
/// <c>--log PATH</c> writes its process id to PATH and then every line it receives,
/// <c>--log-dir DIR</c> writes the same to DIR/PID.log, where PID is its process id, so every process started with one DIR keeps
/// its own journal,
/// <c>--banner TEXT</c> writes TEXT as soon as it starts, before it reads anything,
/// <c>--quiet-after N</c> reports its thinking for its first N moves only,
/// <c>--reports N</c> reports N lines of thinking on each move instead of one,
/// <c>--report-at-start</c> reports its thinking as soon as it starts to think, and none when it moves,
/// <c>--variation N</c> gives each line of thinking a variation of N moves: MOVE, then the first legal reply, and so on,
/// <c>--hold PATH</c> makes <c>--report-at-start</c> report only its first line at once, and the others when the file PATH
/// exists. It goes on answering while it waits for the file,
/// <c>--multipv N</c> marks each line of thinking <c>multipv 1</c> and follows it with
/// <c>info depth DEPTH multipv RANK score cp -50 nodes 1 time 1 pv OTHER</c> for each RANK from 2 to N, where OTHER is the RANKth
/// legal move, or MOVE when there is none.
/// Before each move it reports its thinking on that move: for each DEPTH from 1 to N, <c>info depth DEPTH score cp SCORE nodes 1
/// time 1 pv MOVE</c>, where SCORE is 10 for each depth past 1.
/// It declares Hash (spin), Ponder (check), Style (combo), Clear Hash (button), and Book (string).
/// Told <c>setoption name Ponder value true</c>, it answers <c>bestmove MOVE ponder GUESS</c>, where GUESS is the first legal move
/// after MOVE, unless <c>--move</c> is set or no move follows MOVE. <c>go ponder</c> makes it ponder with no deadline, so it never
/// moves on its own, and it reports <c>info depth 2 score cp 7 nodes 1 time 1 pv REPLY</c>, where REPLY is the first legal move in
/// the pondered position, even under <c>--quiet-after</c>. <c>ponderhit</c> turns pondering into a search timed as that
/// <c>go ponder</c> says, and <c>stop</c> while pondering answers <c>bestmove</c> for the pondered position.
/// </remarks>
public static partial class ScriptedEngine
{
    const int UnplayablePosition = 4;

    static readonly TimeSpan HoldCheck = TimeSpan.FromMilliseconds(5);

    public static int Main(string[] args)
    {
        return new Conversation(Script.Parse(args)).Run();
    }

    sealed record Script
    {
        public bool Mute { get; init; }

        public int? ExitOnGo { get; init; }

        public TimeSpan Think { get; init; }

        public int? Budget { get; init; }

        public bool IgnoreStop { get; init; }

        public bool IgnoreQuit { get; init; }

        public string? Move { get; init; }

        public string? Log { get; init; }

        public string? Banner { get; init; }

        public int? QuietAfter { get; init; }

        public int Reports { get; init; } = 1;

        public bool ReportAtStart { get; init; }

        public int Variation { get; init; } = 1;

        public string? Hold { get; init; }

        public int? MultiPv { get; init; }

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
                    "--log" => script with { Log = args[++at] },
                    "--log-dir" => script with { Log = Path.Combine(args[++at], $"{Environment.ProcessId}.log") },
                    "--banner" => script with { Banner = args[++at] },
                    "--quiet-after" => script with { QuietAfter = int.Parse(args[++at]) },
                    "--reports" => script with { Reports = int.Parse(args[++at]) },
                    "--report-at-start" => script with { ReportAtStart = true },
                    "--variation" => script with { Variation = int.Parse(args[++at]) },
                    "--hold" => script with { Hold = args[++at] },
                    "--multipv" => script with { MultiPv = int.Parse(args[++at]) },
                    var flag => throw new ArgumentException($"Unknown flag {flag}."),
                };
            }

            return script;
        }
    }

    sealed partial class Conversation(Script script)
    {
        readonly BlockingCollection<string> _heard = [];
        readonly StreamWriter? _log = script.Log is { } path
            ? new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true }
            : null;
        Search? _search;
        string? _heldMove;
        int _moves;

        Script Script { get; } = script;

        Game Game { get; set; } = new();

        bool IsThinking => _search is not null;

        bool IsPondering => _search is { Due: null };

        bool IsQuiet => Script.QuietAfter is { } quiet && _moves >= quiet;

        public int Run()
        {
            _log?.WriteLine(Environment.ProcessId);
            if (Script.Banner is { } banner)
            {
                Say(banner);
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
                    if (File.Exists(Script.Hold))
                    {
                        _heldMove = null;
                        ReportThinking(held, first: 2, last: Script.Reports);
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
            if (Script.ReportAtStart)
            {
                var held = Script.Hold is not null;
                ReportThinking(Choice, first: 1, last: held ? 1 : Script.Reports);
                _heldMove = held ? Choice : null;
            }

            if (think == TimeSpan.Zero)
            {
                MoveNow();
            }
        }

        TimeSpan ThinkTime(TimeSpan? moveTime, TimeSpan? timeLeft) => (Script.Budget, moveTime, timeLeft) switch
        {
            (null, _, _) => Script.Think,
            (_, { } fixedTime, _) => fixedTime,
            ({ } share, null, { } left) => left / share,
            _ => Script.Think,
        };

        void StartPondering() => _search = new Search(Due: null);

        void StopThinking() => (_search, _heldMove) = (null, null);

        void MoveNow()
        {
            if (IsThinking)
            {
                StopThinking();
                var move = Choice;
                if (!Script.ReportAtStart)
                {
                    ReportThinking(move, first: 1, last: Script.Reports);
                }

                Move(move);
                _moves++;
            }
        }

        string Choice => Script.Move ?? FirstLegalMove(Game) ?? "0000";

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
            for (var next = move; next is not null && moves.Count < Script.Variation; next = FirstLegalMove(line))
            {
                moves.Add(next);
                if (!line.TryParseUciMove(next, out var legal))
                {
                    break;
                }

                line.MakeMove(legal);
            }

            return string.Join(' ', moves);
        }

        static string? FirstLegalMove(Game game) => LegalMove(game, 0);

        static string? LegalMove(Game game, int at)
        {
            Span<Move> moves = stackalloc Move[218];
            return game.WriteLegalMoves(moves) > at ? moves[at].ToString() : null;
        }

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

        readonly record struct Search(DateTime? Due);
    }
}
