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
/// <c>--ignore-stop</c> keeps thinking when told to stop,
/// <c>--ignore-quit</c> keeps running after <c>quit</c>,
/// <c>--move TEXT</c> answers every search with TEXT,
/// <c>--log PATH</c> writes its process id to PATH and then every line it receives.
/// These apply to xboard only:
/// <c>--gnuchess</c> talks like GNU Chess 6.3, which writes its move as <c>1. ... e7e5</c> and <c>My move is : e7e5</c>, echoes
/// each move it is sent, and answers every ping twice,
/// <c>--resign</c> resigns instead of moving,
/// <c>--no-done</c> names its features without <c>done</c>,
/// <c>--no-setboard</c> offers no <c>setboard</c>,
/// <c>--refuse-moves</c> answers every move it is sent with <c>Illegal move</c>.
/// It declares Hash (spin), Ponder (check), Style (combo), Clear Hash (button), and Book (text). As an xboard engine it asks for
/// SAN, and writes its moves in SAN if that is accepted.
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

        public bool IgnoreStop { get; init; }

        public bool IgnoreQuit { get; init; }

        public string? Move { get; init; }

        public string? Log { get; init; }

        public bool GnuChess { get; init; }

        public bool Resign { get; init; }

        public bool NoDone { get; init; }

        public bool NoSetBoard { get; init; }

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
                    "--ignore-stop" => script with { IgnoreStop = true },
                    "--ignore-quit" => script with { IgnoreQuit = true },
                    "--move" => script with { Move = args[++at] },
                    "--log" => script with { Log = args[++at] },
                    "--gnuchess" => script with { GnuChess = true },
                    "--resign" => script with { Resign = true },
                    "--no-done" => script with { NoDone = true },
                    "--no-setboard" => script with { NoSetBoard = true },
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
        DateTime? _moveDue;

        protected Script Script { get; } = script;

        protected Game Game { get; set; } = new();

        protected bool IsThinking => _moveDue is not null;

        public int Run()
        {
            _log?.WriteLine(Environment.ProcessId);
            new Thread(Listen) { IsBackground = true }.Start();
            while (!_heard.IsCompleted)
            {
                var patience = _moveDue is { } due ? Max(due - DateTime.UtcNow, TimeSpan.Zero) : Timeout.InfiniteTimeSpan;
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

        protected abstract void Move(string move);

        protected static void Say(string line) => Console.Out.WriteLine(line);

        protected void StartThinking()
        {
            _moveDue = DateTime.UtcNow + Script.Think;
            if (Script.Think == TimeSpan.Zero)
            {
                MoveNow();
            }
        }

        protected void StopThinking() => _moveDue = null;

        protected void MoveNow()
        {
            if (IsThinking)
            {
                StopThinking();
                Move(Script.Move ?? FirstLegalMove());
            }
        }

        string FirstLegalMove()
        {
            Span<Move> moves = stackalloc Move[218];
            return Game.WriteLegalMoves(moves) > 0 ? moves[0].ToString() : "0000";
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
    }
}
