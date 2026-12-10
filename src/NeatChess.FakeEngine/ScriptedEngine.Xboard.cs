using ChessLite;
using ChessLite.Parsing;

public static partial class ScriptedEngine
{
    sealed class XboardConversation(Script script) : Conversation(script)
    {
        readonly List<string> _unansweredPings = [];
        bool _san;
        bool _force;
        bool _ponder;
        TimeSpan? _moveTime;
        TimeSpan? _timeLeft;

        protected override int? Hear(string[] words)
        {
            switch (words)
            {
                case ["protover", _] when !Script.Mute:
                    DeclareFeatures();
                    break;
                case ["accepted", "san"]:
                    _san = true;
                    break;
                case ["hard"]:
                    _ponder = true;
                    break;
                case ["easy"]:
                    _ponder = false;
                    break;
                case ["new"]:
                    Game = new Game();
                    _force = false;
                    _moveTime = null;
                    _timeLeft = null;
                    StopThinking();
                    break;
                case ["st", var seconds] when int.TryParse(seconds, out var moveTime):
                    _moveTime = TimeSpan.FromSeconds(moveTime);
                    break;
                case ["level", ..]:
                    _moveTime = null;
                    break;
                case ["time", var centiseconds] when long.TryParse(centiseconds, out var timeLeft):
                    _timeLeft = TimeSpan.FromMilliseconds(timeLeft * 10);
                    break;
                case ["force"]:
                    _force = true;
                    if (!Script.IgnoreStop)
                    {
                        StopThinking();
                        AnswerPings();
                    }

                    break;
                case ["setboard", .. var fen] when Fen.TryParse(string.Join(' ', fen), out var position):
                    Game = new Game(position!);
                    break;
                case ["usermove", var text]:
                    return HearMove(text);
                case ["ping", var number]:
                    _unansweredPings.Add(number);
                    if (!IsThinking)
                    {
                        AnswerPings();
                    }

                    break;
                case ["go"] when Script.ExitOnGo is { } exitCode:
                    return exitCode;
                case ["go"]:
                    _force = false;
                    StartThinking(ThinkTime(_moveTime, _timeLeft));
                    break;
                case ["?"] when !Script.IgnoreStop:
                    MoveNow();
                    break;
                case ["quit"] when !Script.IgnoreQuit:
                    return 0;
            }

            return null;
        }

        bool SanThinking => _san || Script.SanThinking;

        protected override void Report(int depth, int centipawns, string move)
        {
            if (!Script.Resign)
            {
                var variation = Script.Variation > 1
                    ? Variation(move, (game, text) => Written(game, text, SanThinking))
                    : Written(Game, move, SanThinking);
                Say($"{depth} {centipawns} 1 1 {variation}");
            }
        }

        protected override void Move(string move)
        {
            var legal = Game.TryParseUciMove(move, out var played);
            var text = Written(Game, move, _san);
            if (Script.Resign)
            {
                Say("resign");
            }
            else
            {
                if (Script.GnuChess)
                {
                    Say($"{Game.Position.FullmoveNumber}. ... {text}");
                    Say($"My move is : {text}");
                }
                else
                {
                    Say($"move {text}");
                }
            }

            if (legal)
            {
                Game.MakeMove(played);
                if (_ponder && !Script.Resign && PonderLine() is { } pondering)
                {
                    Say(pondering);
                }
            }

            AnswerPings();
        }

        string? PonderLine()
        {
            if (FirstLegalMove(Game) is not { } guess || !Game.TryParseUciMove(guess, out var guessed))
            {
                return null;
            }

            var written = Written(Game, guess, SanThinking);
            var after = Game.Clone();
            after.MakeMove(guessed);
            return FirstLegalMove(after) is { } reply ? $"2 7 1 1 ({written}) {Written(after, reply, SanThinking)}" : $"2 7 1 1 ({written})";
        }

        static string Written(Game game, string move, bool san) =>
            san && game.TryParseUciMove(move, out var legal) ? San.Format(game.Position, legal) : move;

        void DeclareFeatures()
        {
            if (!Script.NoDone)
            {
                Say("feature done=0");
            }

            Say($"feature myname=\"Fake\" ping=1 setboard={(Script.NoSetBoard ? 0 : 1)} usermove=1 san=1 sigint=0 sigterm=0{(Script.NoTime ? " time=0" : "")}");
            Say("feature option=\"Hash -spin 16 1 1024\"");
            Say("feature option=\"Ponder -check 0\"");
            Say("feature option=\"Style -combo Solid /// *Normal /// Risky\"");
            Say("feature option=\"Clear Hash -button\"");
            Say("feature option=\"Book -file\"");
            if (!Script.NoDone)
            {
                Say("feature done=1");
            }
        }

        int? HearMove(string text)
        {
            if (Script.RefuseMoves || !Game.TryParseUciMove(text, out var move))
            {
                Say($"Illegal move: {text}");
                return null;
            }

            if (Script.GnuChess)
            {
                Say($"{Game.Position.FullmoveNumber}. {text}");
            }

            Game.MakeMove(move);
            if (_force)
            {
                return null;
            }

            if (Script.ExitOnGo is { } exitCode)
            {
                return exitCode;
            }

            StartThinking(ThinkTime(_moveTime, _timeLeft));
            return null;
        }

        void AnswerPings()
        {
            foreach (var number in _unansweredPings)
            {
                Say($"pong {number}");
                if (Script.GnuChess)
                {
                    Say($"pong {number}");
                }
            }

            _unansweredPings.Clear();
        }
    }
}
