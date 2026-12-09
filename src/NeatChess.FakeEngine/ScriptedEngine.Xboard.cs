using ChessLite;
using ChessLite.Parsing;

public static partial class ScriptedEngine
{
    sealed class XboardConversation(Script script) : Conversation(script)
    {
        readonly List<string> _unansweredPings = [];
        bool _san;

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
                case ["new"]:
                    Game = new Game();
                    break;
                case ["force"] when !Script.IgnoreStop:
                    StopThinking();
                    AnswerPings();
                    break;
                case ["setboard", .. var fen] when Fen.TryParse(string.Join(' ', fen), out var position):
                    Game = new Game(position!);
                    break;
                case ["usermove", var text]:
                    HearMove(text);
                    break;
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
                    StartThinking();
                    break;
                case ["?"] when !Script.IgnoreStop:
                    MoveNow();
                    break;
                case ["quit"] when !Script.IgnoreQuit:
                    return 0;
            }

            return null;
        }

        protected override void Move(string move)
        {
            var legal = Game.TryParseUciMove(move, out var played);
            var text = legal && _san ? San.Format(Game.Position, played) : move;
            if (Script.Resign)
            {
                Say("resign");
            }
            else if (Script.GnuChess)
            {
                Say($"1 0 1 1 {text}");
                Say($"{Game.Position.FullmoveNumber}. ... {text}");
                Say($"My move is : {text}");
            }
            else
            {
                Say($"1 0 1 1 {text}");
                Say($"move {text}");
            }

            if (legal)
            {
                Game.MakeMove(played);
            }

            AnswerPings();
        }

        void DeclareFeatures()
        {
            if (!Script.NoDone)
            {
                Say("feature done=0");
            }

            Say($"feature myname=\"Fake\" ping=1 setboard={(Script.NoSetBoard ? 0 : 1)} usermove=1 san=1 sigint=0 sigterm=0");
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

        void HearMove(string text)
        {
            if (Script.RefuseMoves || !Game.TryParseUciMove(text, out var move))
            {
                Say($"Illegal move: {text}");
                return;
            }

            if (Script.GnuChess)
            {
                Say($"{Game.Position.FullmoveNumber}. {text}");
            }

            Game.MakeMove(move);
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
