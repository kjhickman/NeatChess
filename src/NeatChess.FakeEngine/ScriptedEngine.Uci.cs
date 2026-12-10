using ChessLite;
using ChessLite.Parsing;

public static partial class ScriptedEngine
{
    sealed class UciConversation(Script script) : Conversation(script)
    {
        bool _ponder;
        TimeSpan _ponderhitThinks;

        protected override int? Hear(string[] words)
        {
            switch (words)
            {
                case ["uci"] when !Script.Mute:
                    Say("id name Fake");
                    Say("id author NeatChess");
                    Say("option name Hash type spin default 16 min 1 max 1024");
                    Say("option name Ponder type check default false");
                    Say("option name Style type combo default Normal var Solid var Normal var Risky");
                    Say("option name Clear Hash type button");
                    Say("option name Book type string default <empty>");
                    Say("uciok");
                    break;
                case ["setoption", "name", "Ponder", "value", var value] when bool.TryParse(value, out var on):
                    _ponder = on;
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
                case ["go", ..] when Script.ExitOnGo is { } exitCode:
                    return exitCode;
                case ["go", "ponder", .. var fields]:
                    _ponderhitThinks = ThinkTimeFor(fields);
                    StartPondering();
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
                case ["stop"] when !Script.IgnoreStop:
                    MoveNow();
                    break;
                case ["quit"] when !Script.IgnoreQuit:
                    return 0;
            }

            return null;
        }

        protected override void Report(int depth, int centipawns, string move)
        {
            var variation = Script.Variation > 1 ? Variation(move, static (_, text) => text) : move;
            Say($"info depth {depth}{(Script.MultiPv is null ? "" : " multipv 1")} score cp {centipawns} nodes 1 time 1 pv {variation}");
            for (var rank = 2; rank <= Script.MultiPv; rank++)
            {
                Say($"info depth {depth} multipv {rank} score cp -50 nodes 1 time 1 pv {LegalMove(Game, rank - 1) ?? move}");
            }
        }

        protected override void Move(string move)
        {
            Say(Guess(move) is { } reply ? $"bestmove {move} ponder {reply}" : $"bestmove {move}");
        }

        TimeSpan ThinkTimeFor(string[] fields) =>
            ThinkTime(Milliseconds(fields, "movetime"), Milliseconds(fields, Game.Position.WhiteToMove ? "wtime" : "btime"));

        static TimeSpan? Milliseconds(string[] fields, string name) =>
            Array.IndexOf(fields, name) is >= 0 and var at && at + 1 < fields.Length && long.TryParse(fields[at + 1], out var milliseconds)
                ? TimeSpan.FromMilliseconds(milliseconds)
                : null;

        string? Guess(string move)
        {
            if (!_ponder || Script.Move is not null || !Game.TryParseUciMove(move, out var played))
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
                if (!Game.TryParseUciMove(text, out var move))
                {
                    return false;
                }

                Game.MakeMove(move);
            }

            return true;
        }
    }
}
