/// <summary>
/// An <see cref="IDraftEditor{TDraft}"/> that keeps its draft. <see cref="Edit"/> checks a draft with <see cref="Check"/>, then
/// publishes it, which raises <see cref="Changed"/> only when it differs.
/// </summary>
abstract class DraftEditor<TDraft>(TDraft draft) : IDraftEditor<TDraft>
{
    /// <summary>Raised when the draft changes, and when anything else a form shows of the editor changes.</summary>
    public event Action? Changed;

    public TDraft Draft { get; private set; } = draft;

    /// <summary>Shows the draft the user edited.</summary>
    public void Edit(TDraft draft)
    {
        Check(draft);
        Publish(draft);
    }

    /// <summary>Throws when <paramref name="draft"/> holds a value the editor's form never offers.</summary>
    protected virtual void Check(TDraft draft)
    {
    }

    /// <summary>Shows <paramref name="draft"/> unchecked, raising <see cref="Changed"/> when it differs.</summary>
    protected void Publish(TDraft draft)
    {
        if (!EqualityComparer<TDraft>.Default.Equals(draft, Draft))
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>Raises <see cref="Changed"/> for a change besides the draft's, such as a file the editor read.</summary>
    protected void RaiseChanged() => Changed?.Invoke();
}
