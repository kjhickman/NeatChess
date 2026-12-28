using ChessLite.Uci;

sealed record EngineEntry(
    Guid Id,
    string Name,
    EngineLaunch Launch,
    IReadOnlyList<UciOption> Options,
    IReadOnlyDictionary<string, string> Overrides)
{
    public static EngineEntry Create(EngineLaunch launch, EngineIdentity identity) =>
        new(Guid.NewGuid(), identity.Name, launch, identity.Options, new Dictionary<string, string>());

    public string ValueOf(UciOption option) => Overrides.GetValueOrDefault(option.Name) ?? option.DefaultText ?? "";

    /// <summary>
    /// Sets the value of <paramref name="option"/> as <see cref="UciOption.TryAccept"/> returns it. Text the option rejects
    /// leaves the entry as it was. Null, or the default, removes the value.
    /// </summary>
    public EngineEntry WithValue(UciOption option, string? text)
    {
        string? value = null;
        if (text is not null && !option.TryAccept(text, out value))
        {
            return this;
        }

        var overrides = new Dictionary<string, string>(Overrides);
        if (value is null || value == option.DefaultText)
        {
            overrides.Remove(option.Name);
        }
        else
        {
            overrides[option.Name] = value;
        }

        return this with { Overrides = overrides };
    }

    /// <summary>
    /// Takes a new launch and what a probe of it returned. Keeps <see cref="Name"/> and each value that an option of the same
    /// name still accepts.
    /// </summary>
    public EngineEntry Relaunched(EngineLaunch launch, EngineIdentity identity)
    {
        var overrides = new Dictionary<string, string>();
        foreach (var option in identity.Options)
        {
            if (Overrides.TryGetValue(option.Name, out var text) && option.TryAccept(text, out var value) && value != option.DefaultText)
            {
                overrides[option.Name] = value;
            }
        }

        return this with { Launch = launch, Options = identity.Options, Overrides = overrides };
    }
}
