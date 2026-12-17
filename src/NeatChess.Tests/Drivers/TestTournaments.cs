using System.Collections.Immutable;
using ChessLite;

namespace NeatChess.Tests;

static class TestTournaments
{
    public static readonly GameResult WhiteWins = GameResult.Resigned(PlayerColor.Black);
    public static readonly GameResult BlackWins = GameResult.Resigned(PlayerColor.White);
    public static readonly GameResult Drawn = GameResult.DrawAgreed;

    /// <summary>The draw of a game that starts from the standard position, for a test that reads only slots and results.</summary>
    public static readonly OpeningDraw StandardDraw = new(GameStart.Standard, BookSeed: 0);

    /// <summary>A plan for <paramref name="entrants"/> engines named A, B, C, and so on, in seed order. No test starts them.</summary>
    public static TournamentPlan Plan(
        TournamentFormat format,
        int entrants,
        int gamesPerPairing = 1,
        bool swapColors = true,
        string name = "Test",
        int openingRepeats = 1,
        TimeSpan wait = default,
        int concurrency = 1,
        string pgnPath = "games.pgn") =>
        new(
            name,
            [.. Enumerable.Range(0, entrants).Select(seed => TestEngines.Player($"{(char)('A' + seed)}", FakeEngine.Launch()))],
            format,
            gamesPerPairing,
            swapColors,
            Opening.Standard,
            openingRepeats,
            Adjudication.None,
            wait,
            concurrency,
            recoverCrashes: true,
            saveUnfinished: false,
            pgnPath);

    /// <summary>
    /// Every game <paramref name="schedule"/> starts when each game gets the result <paramref name="ending"/> gives it before the
    /// next one starts. A null result leaves the game running.
    /// </summary>
    public static ImmutableArray<TournamentGame> Play(Schedule schedule, Func<GameSlot, GameResult?> ending)
    {
        ImmutableArray<TournamentGame> games = [];
        while (schedule.Next(games.AsSpan()) is ScheduleStep.Start { Slot: var slot })
        {
            games = games.Add(new(slot, StandardDraw, ending(slot)));
        }

        return games;
    }

    public static GameResult WonBy(int entrant, GameSlot slot) => slot.White == entrant ? WhiteWins : BlackWins;

    public static GameResult LowerNumberWins(GameSlot slot) => WonBy(Math.Min(slot.White, slot.Black), slot);

    public static GameResult HigherNumberWins(GameSlot slot) => WonBy(Math.Max(slot.White, slot.Black), slot);

    public static (int Lower, int Higher) Pair(GameSlot slot) => (Math.Min(slot.White, slot.Black), Math.Max(slot.White, slot.Black));

    public static string[] Names(IEnumerable<EngineEntry> engines) => [.. engines.Select(engine => engine.Name)];

    public static string[] Names(TournamentPlan plan) => [.. plan.Entrants.Select(player => player.Entry.Name)];
}
