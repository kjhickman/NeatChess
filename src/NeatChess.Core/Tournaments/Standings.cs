using System.Collections.Immutable;
using ChessLite;

/// <summary>
/// An Elo difference measured from a score, and the error margin that is half the width of its 95% confidence interval. Both
/// follow cutechess's formulas. The interval uses the normal distribution's 97.5% quantile, 1.959964. cutechess approximates it
/// as 1.9572, so its margins are a little narrower: 268.0 where this gives 268.7 for six wins, two draws, and two losses.
/// <see cref="Margin"/> is null when the interval reaches a score of 0% or 100%, whose Elo isn't finite, as after a few lopsided
/// games.
/// </summary>
readonly record struct EloEstimate(double Difference, double? Margin)
{
    const double Z95 = 1.959964;

    /// <summary>
    /// The estimate for a record of <paramref name="wins"/>, <paramref name="draws"/>, and <paramref name="losses"/>. Null with no
    /// games and with a score of 0% or 100%, whose difference isn't finite.
    /// </summary>
    public static EloEstimate? Of(int wins, int draws, int losses)
    {
        var games = wins + draws + losses;
        if (games == 0)
        {
            return null;
        }

        var score = (wins + draws / 2.0) / games;
        if (score is 0 or 1)
        {
            return null;
        }

        var variance = (wins * Square(1 - score) + draws * Square(0.5 - score) + losses * Square(0 - score)) / games;
        var reach = Z95 * Math.Sqrt(variance / games);
        var (low, high) = (score - reach, score + reach);
        return new(Elo(score), low > 0 && high < 1 ? (Elo(high) - Elo(low)) / 2 : null);

        static double Elo(double score) => 400 * Math.Log10(score / (1 - score));

        static double Square(double value) => value * value;
    }
}

/// <summary>
/// One entrant's line in the standings, which is its record over every finished game it played. <see cref="Entrant"/> is its place in
/// <see cref="TournamentPlan.Entrants"/>. <see cref="EliminatedInRound"/> is the round a knockout put it out in, or null while it
/// is still in, and always null in the other formats.
/// </summary>
sealed record Standing(int Entrant, string Name, int Wins, int Draws, int Losses, int? EliminatedInRound)
{
    public int Games => Wins + Draws + Losses;

    /// <summary>One point for a win and half a point for a draw.</summary>
    public double Points => Wins + Draws / 2.0;

    /// <summary>The share of its games' points the entrant took, from 0 to 1, or null before its first finished game.</summary>
    public double? Score => Games == 0 ? null : Points / Games;

    /// <summary>The entrant's Elo difference against the entrants it met, or null when <see cref="EloEstimate.Of"/> has none.</summary>
    public EloEstimate? Elo => EloEstimate.Of(Wins, Draws, Losses);
}

/// <summary>
/// The standings of a tournament, best first. A knockout ranks first by how far each entrant got. The entrants still in come
/// first, and an entrant put out in a later round comes before one put out in an earlier round. Every format then ranks by
/// points, then by the better score, which between equal points is the fewer games, then by seed.
/// </summary>
sealed record Standings(ImmutableArray<Standing> Ranked)
{
    /// <summary>
    /// The standings after <paramref name="games"/>, which <paramref name="schedule"/> started for <paramref name="plan"/>. A game
    /// counts once it has a result, as a win for the result's winner and a loss for the other side, or as a draw for both. A game
    /// with no result counts for no one.
    /// </summary>
    public static Standings Of(TournamentPlan plan, Schedule schedule, ReadOnlySpan<TournamentGame> games)
    {
        var records = new (int Wins, int Draws, int Losses)[plan.Entrants.Length];
        var eliminatedIn = new int?[plan.Entrants.Length];
        var winners = schedule.Winners(games);
        foreach (var game in games)
        {
            if (game.Result is not { } result)
            {
                continue;
            }

            var (white, black) = (game.Slot.White, game.Slot.Black);
            switch (result.Winner)
            {
                case PlayerColor.White:
                    records[white].Wins++;
                    records[black].Losses++;
                    break;
                case PlayerColor.Black:
                    records[black].Wins++;
                    records[white].Losses++;
                    break;
                default:
                    records[white].Draws++;
                    records[black].Draws++;
                    break;
            }

            if (winners[game.Slot.Encounter] is { } winner)
            {
                eliminatedIn[winner == white ? black : white] = game.Slot.Round;
            }
        }

        return new(
        [
            .. plan.Entrants
                .Select((player, entrant) =>
                    new Standing(entrant, player.Entry.Name, records[entrant].Wins, records[entrant].Draws, records[entrant].Losses, eliminatedIn[entrant]))
                .OrderByDescending(standing => standing.EliminatedInRound ?? int.MaxValue)
                .ThenByDescending(standing => standing.Points)
                .ThenBy(standing => standing.Games)
                .ThenBy(standing => standing.Entrant),
        ]);
    }
}
