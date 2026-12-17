using System.Collections.Immutable;

/// <summary>
/// One part of how each engine plays in New Tournament, such as its time, or its pondering and limits: one shared editor that sets
/// every engine, or, while <see cref="Own"/>, one editor for each saved engine. Each saved engine keeps its own editor whether or
/// not it plays, so ticking it again finds what it had.
/// </summary>
sealed class EngineEditors<TEditor, TDraft> : IEditor
    where TEditor : DraftEditor<TDraft>
{
    readonly Dictionary<Guid, TEditor> _own;
    readonly Func<ImmutableArray<Guid>> _playing;
    bool _arranging;

    /// <param name="engines">
    /// Every saved engine, with the draft its own editor starts on. The editors start split when any of them differs from
    /// <paramref name="shared"/>.
    /// </param>
    /// <param name="playing">The engines that play, in seed order.</param>
    public EngineEditors(
        TDraft shared,
        IEnumerable<(Guid Engine, TDraft Draft)> engines,
        Func<TDraft, TEditor> create,
        Func<ImmutableArray<Guid>> playing)
    {
        _playing = playing;
        Shared = create(shared);
        _own = engines.ToDictionary(engine => engine.Engine, engine => create(engine.Draft));
        Own = _own.Values.Any(editor => !EqualityComparer<TDraft>.Default.Equals(editor.Draft, shared));
        foreach (var editor in _own.Values.Prepend(Shared))
        {
            editor.Changed += Relay;
        }
    }

    /// <summary>Raised when any of its editors' drafts changes, and once when it splits or joins.</summary>
    public event Action? Changed;

    public TEditor Shared { get; }

    public bool Own { get; private set; }

    public IEnumerable<TEditor> Shown => Own ? _playing().Select(Of) : [Shared];

    /// <summary>The own editor of <paramref name="engine"/>, which sets it while <see cref="Own"/>.</summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public TEditor Of(Guid engine) =>
        _own.TryGetValue(engine, out var editor) ? editor : throw new ArgumentException("No saved engine has this id.", nameof(engine));

    /// <summary>The editor whose draft <paramref name="engine"/> plays on: its own while <see cref="Own"/>, else the shared one.</summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public TEditor For(Guid engine)
    {
        var own = Of(engine);
        return Own ? own : Shared;
    }

    /// <summary>
    /// Splits the shared editor into one for each engine, each showing what the shared one showed, or joins them, the shared one
    /// showing the first playing engine's draft, or keeping its own while none plays. Setting what it already is does nothing.
    /// </summary>
    public void SetOwn(bool own)
    {
        if (own == Own)
        {
            return;
        }

        _arranging = true;
        if (own)
        {
            foreach (var editor in _own.Values)
            {
                editor.Edit(Shared.Draft);
            }
        }
        else if (_playing() is [var first, ..])
        {
            Shared.Edit(Of(first).Draft);
        }

        Own = own;
        _arranging = false;
        Changed?.Invoke();
    }

    void Relay()
    {
        if (!_arranging)
        {
            Changed?.Invoke();
        }
    }
}
