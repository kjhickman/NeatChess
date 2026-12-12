using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>
/// Confirmations that answer from a script instead of asking: each takes the next answer queued, or agrees when none is, so a test
/// that closes a running game or tournament closes it. Every question asked is recorded.
/// </summary>
sealed class Answers : IConfirmations
{
    readonly Queue<bool> _answers = new();
    readonly List<string> _asked = [];

    /// <summary>Each question asked, in order, such as "End this game?".</summary>
    public IReadOnlyList<string> Asked => _asked;

    public Answers Declining()
    {
        _answers.Enqueue(false);
        return this;
    }

    public Answers Agreeing()
    {
        _answers.Enqueue(true);
        return this;
    }

    public Task<bool> Confirm(Window owner, Confirmation confirmation)
    {
        _asked.Add(confirmation.Question);
        return Task.FromResult(!_answers.TryDequeue(out var answer) || answer);
    }
}
