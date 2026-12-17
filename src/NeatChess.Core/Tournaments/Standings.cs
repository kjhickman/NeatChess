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
/// Wins, draws, and losses: an entrant's over every finished game it played, or against one opponent. A win is one point and a
/// draw half a point.
/// </summary>
readonly record struct Wdl(int Wins, int Draws, int Losses)
{
    public int Games => Wins + Draws + Losses;

    public double Points => Wins + Draws / 2.0;

    /// <summary>The share of the games' points won, from 0 to 1, or null with no games.</summary>
    public double? Score => Games == 0 ? null : Points / Games;

    /// <summary>The Elo difference this record measures, or null when <see cref="EloEstimate.Of"/> has none.</summary>
    public EloEstimate? Elo => EloEstimate.Of(Wins, Draws, Losses);

    /// <summary>The likelihood of superiority, from 0 to 1, which draws don't move, or null with no win and no loss.</summary>
    public double? Los => Wins + Losses == 0 ? null : (1 + Erf((Wins - Losses) / Math.Sqrt(2.0 * (Wins + Losses)))) / 2;

    /// <summary>The same games from the other side.</summary>
    public Wdl Reversed() => new(Losses, Draws, Wins);

    public static Wdl operator +(Wdl left, Wdl right) =>
        new(left.Wins + right.Wins, left.Draws + right.Draws, left.Losses + right.Losses);

    static double Erf(double x)
    {
        var t = 1 / (1 + 0.3275911 * Math.Abs(x));
        var polynomial = ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t;
        return Math.CopySign(1 - polynomial * Math.Exp(-x * x), x);
    }
}

/// <summary>
/// One entrant's line in the standings, which is its <see cref="Record"/> over every finished game it played. <see cref="Entrant"/>
/// is its place in <see cref="TournamentPlan.Entrants"/>. <see cref="EliminatedInRound"/> is the round a knockout put it out in, or
/// null while it is still in, and always null in the other formats.
/// </summary>
sealed record Standing(int Entrant, string Name, Wdl Record, int? EliminatedInRound);

/// <summary>
/// The standings of a tournament, best first, and each entrant's record against each other entrant. A knockout ranks first by how
/// far each entrant got. The entrants still in come first, and an entrant put out in a later round comes before one put out in an
/// earlier round. Every format then ranks by points, then by the better score, which between equal points is the fewer games, then
/// by seed.
/// </summary>
sealed class Standings
{
    readonly ImmutableArray<Wdl> _table;

    Standings(ImmutableArray<Standing> ranked, ImmutableArray<Wdl> table, SprtReading? sprt) => (Ranked, _table, Sprt) = (ranked, table, sprt);

    public ImmutableArray<Standing> Ranked { get; }

    /// <summary>
    /// The test of a <see cref="TournamentFormat.Sprt"/> after the first entrant's record against the second, or null in any other
    /// format.
    /// </summary>
    public SprtReading? Sprt { get; }

    /// <summary>
    /// The record of <paramref name="entrant"/> against <paramref name="opponent"/>, each its place in
    /// <see cref="TournamentPlan.Entrants"/>. It has no games for two entrants that never finished a game together, and for an entrant
    /// against itself. An entrant's <see cref="Standing.Record"/> is the sum of its records against every entrant.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Either place is outside the entrants.</exception>
    public Wdl Against(int entrant, int opponent)
    {
        var count = Ranked.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)entrant, (uint)count, nameof(entrant));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)opponent, (uint)count, nameof(opponent));
        return _table[entrant * count + opponent];
    }

    /// <summary>
    /// The standings after <paramref name="games"/>, which <paramref name="schedule"/> started for <paramref name="plan"/>. A game
    /// counts once it has a result, as a win for the result's winner and a loss for the other side, or as a draw for both. A game
    /// with no result counts for no one.
    /// </summary>
    public static Standings Of(TournamentPlan plan, Schedule schedule, ReadOnlySpan<TournamentGame> games)
    {
        var count = plan.Entrants.Length;
        var table = new Wdl[count * count];
        var eliminatedIn = new int?[count];
        var winners = schedule.Winners(games);
        foreach (var game in games)
        {
            if (game.Result is not { } result)
            {
                continue;
            }

            var (white, black) = (game.Slot.White, game.Slot.Black);
            var forWhite = result.Winner switch
            {
                PlayerColor.White => new Wdl(1, 0, 0),
                PlayerColor.Black => new Wdl(0, 0, 1),
                _ => new Wdl(0, 1, 0),
            };
            table[white * count + black] += forWhite;
            table[black * count + white] += forWhite.Reversed();

            if (winners[game.Slot.Encounter] is { } winner)
            {
                eliminatedIn[winner == white ? black : white] = game.Slot.Round;
            }
        }

        var records = new Wdl[count];
        for (var entrant = 0; entrant < count; entrant++)
        {
            for (var opponent = 0; opponent < count; opponent++)
            {
                records[entrant] += table[entrant * count + opponent];
            }
        }

        ImmutableArray<Standing> ranked =
        [
            .. plan.Entrants
                .Select((player, entrant) => new Standing(entrant, player.Entry.Name, records[entrant], eliminatedIn[entrant]))
                .OrderByDescending(standing => standing.EliminatedInRound ?? int.MaxValue)
                .ThenByDescending(standing => standing.Record.Points)
                .ThenBy(standing => standing.Record.Games)
                .ThenBy(standing => standing.Entrant),
        ];
        var sprt = plan.Format is TournamentFormat.Sprt { Test: var test } ? test.Read(table[0 * count + 1]) : (SprtReading?)null;
        return new(ranked, [.. table], sprt);
    }
}
