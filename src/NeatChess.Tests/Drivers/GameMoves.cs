using System.Collections.Immutable;
using Avalonia.Threading;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

static class GameMoves
{
    public static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    public static void Play(this ChessGame game, params string[] uciMoves)
    {
        foreach (var uci in uciMoves)
        {
            if (!game.TryTakeTurn(out var turn)
                || !turn.TryGetLegalMove(Enum.Parse<Square>(uci[..2]), Enum.Parse<Square>(uci[2..4]), PromotedPieceType.None, out var move))
            {
                throw new InvalidOperationException($"A person can't play {uci} here.");
            }

            turn.Play(move);
        }
    }

    public static ChessGame.HeldTurn Held(this ChessGame game) =>
        game.TryHoldTurn(out var turn) ? turn : throw new InvalidOperationException("No engine is to move.");

    /// <summary>
    /// Plays <paramref name="uci"/> for the engine to move as its seat does: it begins the search, lets <paramref name="took"/> pass
    /// on <paramref name="time"/> when given, and plays the move with <paramref name="thinking"/>.
    /// </summary>
    public static void EnginePlays(this ChessGame game, string uci, Thinking? thinking = null, FakeTimeProvider? time = null, TimeSpan took = default)
    {
        var turn = game.Held();
        turn.TryBeginSearch(out _);
        time?.Pass(took);
        if (!turn.TryPlay(MoveIn(turn, uci), thinking))
        {
            throw new InvalidOperationException($"No engine can play {uci} here.");
        }
    }

    public static bool PersonCanMove(this ChessGame game) => game.TryTakeTurn(out _);

    public static string FirstLegalMove(this ChessGame game) => LegalMove(new Game(game.Plies[^1].Position), 0);

    public static string LegalMove(Game game, int at)
    {
        Span<Move> moves = stackalloc Move[Move.MaxLegalMoves];
        return game.WriteLegalMoves(moves) > at ? moves[at].ToString() : throw new ArgumentOutOfRangeException(nameof(at), at, null);
    }

    /// <summary>
    /// The SAN of the line the fake engine expects from the game's last position: the first legal move, the first legal reply, and
    /// so on for <paramref name="moves"/> moves.
    /// </summary>
    public static string[] FirstLegalLine(this ChessGame game, int moves)
    {
        var line = new Game(game.Plies[^1].Position);
        var sans = new List<string>();
        Span<Move> legal = stackalloc Move[Move.MaxLegalMoves];
        while (sans.Count < moves && line.WriteLegalMoves(legal) > 0)
        {
            sans.Add(San.Format(line.Position, legal[0]));
            line.MakeMove(legal[0]);
        }

        return [.. sans];
    }

    public static Move MoveIn(ChessGame.HeldTurn turn, string uci) =>
        new Game(turn.Line[^1].Position).TryParseUciMove(uci, out var move)
            ? move
            : throw new ArgumentException($"{uci} is not legal at the end of the line.", nameof(uci));

    public static ChessGame Played(params string[] moves)
    {
        var game = new ChessGame();
        game.Play(moves);
        return game;
    }

    /// <summary>A game on <paramref name="time"/>, or on a fake time of its own, newly started between <paramref name="players"/>.</summary>
    public static ChessGame Seated(this Players players, FakeTimeProvider? time = null, GameStart? start = null, Adjudication? adjudication = null)
    {
        var game = new ChessGame(time ?? new FakeTimeProvider());
        game.NewGame(players, start, adjudication);
        return game;
    }

    /// <summary>A start at the standard position whose line is <paramref name="uciMoves"/>, keeping <paramref name="opening"/>.</summary>
    public static GameStart Start(Opening opening, params string[] uciMoves)
    {
        var game = new Game();
        var line = ImmutableArray.CreateBuilder<Move>();
        foreach (var uci in uciMoves)
        {
            if (!game.TryParseUciMove(uci, out var move))
            {
                throw new ArgumentException($"{uci} is not legal after {string.Join(' ', line)}.", nameof(uciMoves));
            }

            game.MakeMove(move);
            line.Add(move);
        }

        return new GameStart(GameStart.Standard.Initial, line.ToImmutable(), opening);
    }
}

static class FakeTime
{
    /// <summary>Moves <paramref name="time"/> on, then runs what that posted to the game's thread.</summary>
    public static void Pass(this FakeTimeProvider time, TimeSpan span)
    {
        time.Advance(span);
        Dispatcher.UIThread.RunJobs();
    }
}
