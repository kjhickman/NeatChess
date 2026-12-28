using System.Collections.Immutable;
using ChessLite.Uci;

/// <summary>
/// Option values an engine plays with over its saved ones, such as a tournament's own, matched by name in any case. Each value is
/// one its option accepted, and a value equal to the option's default is kept, so the engine is told it.
/// </summary>
sealed record OptionOverrides
{
    readonly ImmutableDictionary<string, string> _values;

    OptionOverrides(ImmutableDictionary<string, string> values) => _values = values;

    public static OptionOverrides None { get; } = new(ImmutableDictionary.Create<string, string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The values set, by option name in any case.</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>The value <paramref name="option"/> plays with: this one when set, else <paramref name="entry"/>'s saved one.</summary>
    public string ValueOf(EngineEntry entry, UciOption option) =>
        _values.TryGetValue(option.Name, out var value) ? value : entry.ValueOf(option);

    /// <summary>Sets <paramref name="option"/> as <see cref="UciOption.TryAccept"/> returns <paramref name="text"/>. Text it rejects changes nothing.</summary>
    public OptionOverrides With(UciOption option, string text) =>
        option.TryAccept(text, out var value) ? new(_values.SetItem(option.Name, value)) : this;

    public OptionOverrides Without(UciOption option) => new(_values.Remove(option.Name));

    /// <summary>The values that an option <paramref name="entry"/> declares still accepts, for an engine whose options changed since.</summary>
    public OptionOverrides KeepingValid(EngineEntry entry) =>
        entry.Options.Aggregate(None, (kept, option) => _values.TryGetValue(option.Name, out var text) ? kept.With(option, text) : kept);

    /// <summary>The values the engine starts with: <paramref name="entry"/>'s saved ones, with these over them.</summary>
    public IReadOnlyDictionary<string, string> AppliedTo(EngineEntry entry)
    {
        if (_values.IsEmpty)
        {
            return entry.Overrides;
        }

        var applied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in entry.Overrides.Concat(_values))
        {
            applied[name] = value;
        }

        return applied;
    }

    public bool Equals(OptionOverrides? other) =>
        other is not null
        && _values.Count == other._values.Count
        && _values.All(pair => other._values.TryGetValue(pair.Key, out var value) && value == pair.Value);

    public override int GetHashCode()
    {
        var hash = 0;
        foreach (var (name, value) in _values)
        {
            hash ^= HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(name), value);
        }

        return hash;
    }
}
