using Avalonia.Controls;

/// <summary>A question to ask before an action that can't be undone, and the name of the button that takes it, such as "End game".</summary>
sealed record Confirmation(string Question, string Action);

/// <summary>Where the window's commands ask the user to confirm an action that can't be undone.</summary>
interface IConfirmations
{
    /// <summary>Asks <paramref name="confirmation"/> over <paramref name="owner"/>. True when the user takes the action, false when they cancel.</summary>
    Task<bool> Confirm(Window owner, Confirmation confirmation);
}

/// <summary>Asks in a <see cref="ConfirmWindow"/>, a small modal dialog over the window.</summary>
sealed class Confirmations : IConfirmations
{
    public Task<bool> Confirm(Window owner, Confirmation confirmation) => new ConfirmWindow(confirmation).ShowDialog<bool>(owner);
}
