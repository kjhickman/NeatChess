/// <summary>The hypothesis an SPRT accepts once its log-likelihood ratio crosses a bound.</summary>
enum SprtHypothesis : byte
{
    /// <summary>The lower bound's: the tested engine is no better than <see cref="SprtTest.Elo0"/>.</summary>
    Elo0,

    /// <summary>The upper bound's: the tested engine is better by at least <see cref="SprtTest.Elo1"/>.</summary>
    Elo1,
}

/// <summary>
/// A sequential probability ratio test of whether one engine is better than another by <see cref="Elo1"/> rather than by
/// <see cref="Elo0"/>, in normalized Elo, as fastchess's default model measures it. <see cref="Alpha"/> is the chance it accepts
/// <see cref="SprtHypothesis.Elo1"/> when <see cref="SprtHypothesis.Elo0"/> is true, and <see cref="Beta"/> the reverse. It counts
/// single game results, not pairs of games that share an opening.
/// </summary>
sealed record SprtTest
{
    /// <summary>The largest normalized Elo either hypothesis can be.</summary>
    public const double MaxElo = 300;

    const int Outcomes = 3;
    const double MuReference = 0.5;
    const int MostIterations = 10;
    const double FitEpsilon = 1e-4;
    const double ThetaEpsilon = 1e-7;

    static readonly double EloScale = 800 / Math.Log(10);

    /// <exception cref="ArgumentOutOfRangeException">
    /// A value isn't finite, <paramref name="elo0"/> isn't below <paramref name="elo1"/>, either is beyond ±<see cref="MaxElo"/>,
    /// <paramref name="alpha"/> or <paramref name="beta"/> isn't between 0 and 1, or they add up to 1 or more.
    /// </exception>
    public SprtTest(double elo0, double elo1, double alpha, double beta)
    {
        if (!double.IsFinite(elo0) || !double.IsFinite(elo1) || Math.Abs(elo0) > MaxElo || Math.Abs(elo1) > MaxElo || elo0 >= elo1)
        {
            throw new ArgumentOutOfRangeException(nameof(elo1), elo1, "Elo 1 must be above Elo 0, and both within the largest Elo.");
        }

        if (!(alpha is > 0 and < 1) || !(beta is > 0 and < 1) || alpha + beta >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(beta), beta, "Alpha and beta must each be between 0 and 1, and add up to less than 1.");
        }

        (Elo0, Elo1, Alpha, Beta) = (elo0, elo1, alpha, beta);
    }

    public double Elo0 { get; }

    public double Elo1 { get; }

    public double Alpha { get; }

    public double Beta { get; }

    /// <summary>The log-likelihood ratio at or below which the test accepts <see cref="SprtHypothesis.Elo0"/>.</summary>
    public double Lower => Math.Log(Beta / (1 - Alpha));

    /// <summary>The log-likelihood ratio at or above which the test accepts <see cref="SprtHypothesis.Elo1"/>.</summary>
    public double Upper => Math.Log((1 - Beta) / Alpha);

    static ReadOnlySpan<double> Scores => [0, 0.5, 1];

    /// <summary>The test after <paramref name="record"/>, the tested engine's wins, draws, and losses against the other.</summary>
    public SprtReading Read(Wdl record) => new(this, Llr(record));

    /// <summary>
    /// The log-likelihood ratio of <see cref="Elo1"/> over <see cref="Elo0"/> after <paramref name="record"/>, as fastchess's
    /// normalized trinomial model works it out, which counts a missing outcome as a thousandth of a game.
    /// </summary>
    public double Llr(Wdl record)
    {
        var (losses, draws, wins) = (Regularized(record.Losses), Regularized(record.Draws), Regularized(record.Wins));
        var total = losses + draws + wins;
        Span<double> observed = stackalloc double[Outcomes];
        (observed[0], observed[1], observed[2]) = (losses / total, draws / total, wins / total);
        Span<double> underElo0 = stackalloc double[Outcomes];
        Span<double> underElo1 = stackalloc double[Outcomes];
        Fit(observed, Elo0 / EloScale, underElo0);
        Fit(observed, Elo1 / EloScale, underElo1);
        var mean = 0.0;
        for (var outcome = 0; outcome < Outcomes; outcome++)
        {
            mean += observed[outcome] * (Math.Log(underElo1[outcome]) - Math.Log(underElo0[outcome]));
        }

        return total * mean;
    }

    static double Regularized(int count) => count == 0 ? 1e-3 : count;

    static void Fit(ReadOnlySpan<double> observed, double t, Span<double> fitted)
    {
        fitted.Fill(1.0 / Outcomes);
        Span<double> phi = stackalloc double[Outcomes];
        for (var iteration = 0; iteration < MostIterations; iteration++)
        {
            var mu = 0.0;
            for (var outcome = 0; outcome < Outcomes; outcome++)
            {
                mu += Scores[outcome] * fitted[outcome];
            }

            var variance = 0.0;
            for (var outcome = 0; outcome < Outcomes; outcome++)
            {
                variance += fitted[outcome] * (Scores[outcome] - mu) * (Scores[outcome] - mu);
            }

            var sigma = Math.Sqrt(variance);
            var (lowest, highest) = (double.PositiveInfinity, double.NegativeInfinity);
            for (var outcome = 0; outcome < Outcomes; outcome++)
            {
                var z = (Scores[outcome] - mu) / sigma;
                phi[outcome] = Scores[outcome] - MuReference - 0.5 * t * sigma * (1 + z * z);
                lowest = Math.Min(lowest, phi[outcome]);
                highest = Math.Max(highest, phi[outcome]);
            }

            var theta = ItpRoot(observed, phi, -1 / lowest, -1 / highest);
            var change = 0.0;
            for (var outcome = 0; outcome < Outcomes; outcome++)
            {
                var next = observed[outcome] / (1 + theta * phi[outcome]);
                change = Math.Max(change, Math.Abs(next - fitted[outcome]));
                fitted[outcome] = next;
            }

            if (change < FitEpsilon)
            {
                break;
            }
        }
    }

    static double ItpRoot(ReadOnlySpan<double> observed, ReadOnlySpan<double> phi, double a, double b)
    {
        const double k1 = 0.1;
        const double k2 = 2;
        const double n0 = 0.99;
        var (fa, fb) = (double.NegativeInfinity, double.PositiveInfinity);
        var nMax = Math.Ceiling(Math.Log2(Math.Abs(b - a) / (2 * ThetaEpsilon))) + n0;
        for (var step = 0; Math.Abs(b - a) > 2 * ThetaEpsilon; step++)
        {
            var xHalf = (a + b) / 2;
            var r = ThetaEpsilon * Math.Pow(2, nMax - step) - Math.Abs(b - a) / 2;
            var delta = k1 * Math.Pow(b - a, k2);
            var xF = (fb * a - fa * b) / (fb - fa);
            var sigma = (xHalf - xF) / Math.Abs(xHalf - xF);
            var xT = delta <= Math.Abs(xHalf - xF) ? xF + sigma * delta : xHalf;
            var x = Math.Abs(xT - xHalf) <= r ? xT : xHalf - sigma * r;
            var fx = 0.0;
            for (var outcome = 0; outcome < Outcomes; outcome++)
            {
                fx += observed[outcome] * phi[outcome] / (1 + x * phi[outcome]);
            }

            if (fx == 0)
            {
                (a, b) = (x, x);
            }
            else if (double.IsNegative(fx))
            {
                (a, fa) = (x, fx);
            }
            else
            {
                (b, fb) = (x, fx);
            }
        }

        return (a + b) / 2;
    }
}

/// <summary>
/// An <see cref="SprtTest"/> after some games: the log-likelihood ratio they give, and the hypothesis it accepts once it reaches a
/// bound.
/// </summary>
readonly record struct SprtReading(SprtTest Test, double Llr)
{
    public SprtHypothesis? Accepted =>
        Llr >= Test.Upper ? SprtHypothesis.Elo1
        : Llr <= Test.Lower ? SprtHypothesis.Elo0
        : null;
}
