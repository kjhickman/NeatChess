using System.Collections.Concurrent;
using ChessLite;
using ChessLite.Movement;

/// <summary>
/// A chess engine for tests. It plays the first legal move ChessLite generates, so its moves are legal and the same on every run.
/// </summary>
/// <remarks>
/// <c>--protocol uci</c> or <c>--protocol xboard</c> picks the protocol. The other flags script misbehavior:
/// <c>--mute</c> never answers the handshake,
/// <c>--exit-on-go CODE</c> exits with CODE when asked to search,
/// <c>--think MS</c> waits that long before moving unless told to stop,
/// <c>--budget N</c> thinks for 1/N of its own time left instead, read from <c>wtime</c> or <c>btime</c> for the side it moves for
/// or from the last <c>time</c>, or for the whole <c>movetime</c> or <c>st</c> when one is sent, and as <c>--think</c> says when it
/// is told no time,
/// <c>--ignore-stop</c> keeps thinking when told to stop,
/// <c>--ignore-quit</c> keeps running after <c>quit</c>,
/// <c>--move TEXT</c> answers every search with TEXT,
/// <c>--log PATH</c> writes its process id to PATH and then every line it receives,
/// <c>--quiet-after N</c> reports its thinking for its first N moves only,
/// <c>--reports N</c> reports N lines of thinking on each move instead of one,
/// <c>--report-at-start</c> reports its thinking as soon as it starts to think, and none when it moves.
/// Before each move it reports its thinking on that move: for each DEPTH from 1 to N, <c>info depth DEPTH score cp SCORE nodes 1
/// time 1 pv MOVE</c> as a UCI engine, <c>DEPTH SCORE 1 1 MOVE</c> as an xboard engine, where SCORE is 10 for each depth past 1.
/// This applies to UCI only:
/// <c>--multipv N</c> marks each of those lines <c>multipv 1</c> and follows it with
/// <c>info depth DEPTH multipv RANK score cp -50 nodes 1 time 1 pv OTHER</c> for each RANK from 2 to N, where OTHER is the RANKth
/// legal move, or MOVE when there is none.
/// These apply to xboard only:
/// <c>--gnuchess</c> talks like GNU Chess 6.3, which writes its move as <c>1. ... e7e5</c> and <c>My move is : e7e5</c>, echoes
/// each move it is sent, and answers every ping twice,
/// <c>--resign</c> resigns instead of moving,
/// <c>--no-done</c> names its features without <c>done</c>,
/// <c>--no-setboard</c> offers no <c>setboard</c>,
/// <c>--no-time</c> declares <c>time=0</c>, so it asks for no <c>time</c> or <c>otim</c>,
/// <c>--refuse-moves</c> answers every move it is sent with <c>Illegal move</c>,
/// <c>--san-thinking</c> writes the moves in its thinking in SAN, as GNU Chess does without asking for SAN.
/// It declares Hash (spin), Ponder (check), Style (combo), Clear Hash (button), and Book (text). As an xboard engine it asks for
/// SAN, and writes its moves in SAN if that is accepted.
/// It ponders the way each protocol asks. As a UCI engine told <c>setoption name Ponder value true</c>, it answers
/// <c>bestmove MOVE ponder GUESS</c>, where GUESS is the first legal move after MOVE, unless <c>--move</c> is set or no move follows
/// MOVE. <c>go ponder</c> makes it ponder with no deadline, so it never moves on its own, and it reports
/// <c>info depth 2 score cp 7 nodes 1 time 1 pv REPLY</c>, where REPLY is the first legal move in the pondered position.
/// <c>ponderhit</c> turns pondering into a search timed as that <c>go ponder</c> says, and <c>stop</c> while pondering answers
/// <c>bestmove</c> for the pondered position.
/// As an xboard engine it keeps track of force mode: <c>force</c> enters it, and <c>new</c> and <c>go</c> leave it. <c>new</c> also
/// stops thinking and forgets its time. A move it is sent outside force mode leaves it to move, so it thinks and moves without
/// <c>go</c>, and <c>--exit-on-go</c> exits there too. After <c>hard</c>, and until <c>easy</c>, each move it plays is followed by
/// <c>2 7 1 1 (GUESS) REPLY</c>, where GUESS is the first legal move after its move and REPLY the first after GUESS, both written as
/// it writes its thinking, unless no move follows its move. It writes only that line and never thinks on its opponent's time.
/// Both ponder lines are written even under <c>--quiet-after</c>.
/// </remarks>
public static partial class ScriptedEngine
{
    const int UnplayablePosition = 4;

    public static int Main(string[] args)
    {
        var script = Script.Parse(args);
        Conversation conversation = script.Protocol switch
        {
            "uci" => new UciConversation(script),
            "xboard" => new XboardConversation(script),
            var protocol => throw new ArgumentException($"Unknown protocol {protocol}."),
        };
        return conversation.Run();
    }

    sealed record Script(string Protocol)
    {
        public bool Mute { get; init; }

        public int? ExitOnGo { get; init; }

        public TimeSpan Think { get; init; }

        public int? Budget { get; init; }

        public bool IgnoreStop { get; init; }

        public bool IgnoreQuit { get; init; }

        public string? Move { get; init; }

        public string? Log { get; init; }

        public int? QuietAfter { get; init; }

        public int Reports { get; init; } = 1;

        public bool ReportAtStart { get; init; }

        public int? MultiPv { get; init; }

        public bool SanThinking { get; init; }

        public bool GnuChess { get; init; }

        public bool Resign { get; init; }

        public bool NoDone { get; init; }

        public bool NoSetBoard { get; init; }

        public bool NoTime { get; init; }

        public bool RefuseMoves { get; init; }

        public static Script Parse(string[] args)
        {
            var script = new Script("");
            for (var at = 0; at < args.Length; at++)
            {
                script = args[at] switch
                {
                    "--protocol" => script with { Protocol = args[++at] },
                    "--mute" => script with { Mute = true },
                    "--exit-on-go" => script with { ExitOnGo = int.Parse(args[++at]) },
                    "--think" => script with { Think = TimeSpan.FromMilliseconds(int.Parse(args[++at])) },
                    "--budget" => script with { Budget = int.Parse(args[++at]) },
                    "--ignore-stop" => script with { IgnoreStop = true },
                    "--ignore-quit" => script with { IgnoreQuit = true },
                    "--move" => script with { Move = args[++at] },
                    "--log" => script with { Log = args[++at] },
                    "--quiet-after" => script with { QuietAfter = int.Parse(args[++at]) },
                    "--reports" => script with { Reports = int.Parse(args[++at]) },
                    "--report-at-start" => script with { ReportAtStart = true },
                    "--multipv" => script with { MultiPv = int.Parse(args[++at]) },
                    "--san-thinking" => script with { SanThinking = true },
                    "--gnuchess" => script with { GnuChess = true },
                    "--resign" => script with { Resign = true },
                    "--no-done" => script with { NoDone = true },
                    "--no-setboard" => script with { NoSetBoard = true },
                    "--no-time" => script with { NoTime = true },
                    "--refuse-moves" => script with { RefuseMoves = true },
                    var flag => throw new ArgumentException($"Unknown flag {flag}."),
                };
            }

            return script;
        }
    }

    abstract class Conversation(Script script)
    {
        readonly BlockingCollection<string> _heard = [];
        readonly StreamWriter? _log = script.Log is { } path
            ? new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true }
            : null;
        Search? _search;
        int _moves;

        protected Script Script { get; } = script;

        protected Game Game { get; set; } = new();

        protected bool IsThinking => _search is not null;

        protected bool IsPondering => _search is { Due: null };

        protected bool IsQuiet => Script.QuietAfter is { } quiet && _moves >= quiet;

        public int Run()
        {
            _log?.WriteLine(Environment.ProcessId);
            new Thread(Listen) { IsBackground = true }.Start();
            while (!_heard.IsCompleted)
            {
                var patience = _search?.Due is { } due ? Max(due - DateTime.UtcNow, TimeSpan.Zero) : Timeout.InfiniteTimeSpan;
                if (_heard.TryTake(out var line, patience))
                {
                    if (Hear(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)) is { } exitCode)
                    {
                        return exitCode;
                    }
                }
                else if (!_heard.IsCompleted)
                {
                    MoveNow();
                }
            }

            return 0;
        }

        protected abstract int? Hear(string[] words);

        protected abstract void Report(int depth, int centipawns, string move);

        protected abstract void Move(string move);

        protected static void Say(string line) => Console.Out.WriteLine(line);

        protected void StartThinking(TimeSpan think)
        {
            _search = new Search(DateTime.UtcNow + think);
            if (Script.ReportAtStart)
            {
                ReportThinking(Choice);
            }

            if (think == TimeSpan.Zero)
            {
                MoveNow();
            }
        }

        protected TimeSpan ThinkTime(TimeSpan? moveTime, TimeSpan? timeLeft) => (Script.Budget, moveTime, timeLeft) switch
        {
            (null, _, _) => Script.Think,
            (_, { } fixedTime, _) => fixedTime,
            ({ } share, null, { } left) => left / share,
            _ => Script.Think,
        };

        protected void StartPondering() => _search = new Search(Due: null);

        protected void StopThinking() => _search = null;

        protected void MoveNow()
        {
            if (IsThinking)
            {
                StopThinking();
                var move = Choice;
                if (!Script.ReportAtStart)
                {
                    ReportThinking(move);
                }

                Move(move);
                _moves++;
            }
        }

        string Choice => Script.Move ?? FirstLegalMove(Game) ?? "0000";

        void ReportThinking(string move)
        {
            if (IsQuiet)
            {
                return;
            }

            for (var depth = 1; depth <= Script.Reports; depth++)
            {
                Report(depth, 10 * (depth - 1), move);
            }
        }

        protected static string? FirstLegalMove(Game game) => LegalMove(game, 0);

        protected static string? LegalMove(Game game, int at)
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
