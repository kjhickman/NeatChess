/// <summary>A model a form follows: it raises <see cref="Changed"/> after anything a form shows of it changed.</summary>
interface IEditor
{
    event Action? Changed;
}

/// <summary>
/// A model that edits one immutable draft: <see cref="Draft"/> is what the form shows, and <see cref="Edit"/> takes a draft the user
/// changed, checks it, and raises <see cref="IEditor.Changed"/> when it differs. A <see cref="DraftBinder{TDraft}"/> binds a form to one.
/// </summary>
interface IDraftEditor<TDraft> : IEditor
{
    TDraft Draft { get; }

    void Edit(TDraft draft);
}
