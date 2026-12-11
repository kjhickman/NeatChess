using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CheckOption), "check")]
[JsonDerivedType(typeof(SpinOption), "spin")]
[JsonDerivedType(typeof(ComboOption), "combo")]
[JsonDerivedType(typeof(StringOption), "string")]
[JsonDerivedType(typeof(ButtonOption), "button")]
abstract record EngineOption(string Name)
{
    public abstract string? DefaultText { get; }

    /// <summary>
    /// Checks <paramref name="text"/> against this option and returns it the way UCI sets it: <c>true</c> or <c>false</c>,
    /// an invariant number, or a choice spelled as the engine declared it. No accepted value holds a line break.
    /// </summary>
    public abstract bool TryAccept(string text, [NotNullWhen(true)] out string? value);

    public bool Matches(string name) => string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);
}

sealed record CheckOption(string Name, bool Default) : EngineOption(Name)
{
    public override string DefaultText => Text(Default);

    public override bool TryAccept(string text, [NotNullWhen(true)] out string? value)
    {
        value = bool.TryParse(text, out var on) ? Text(on) : null;
        return value is not null;
    }

    static string Text(bool on) => on ? "true" : "false";
}

sealed record SpinOption(string Name, long Default, long Min, long Max) : EngineOption(Name)
{
    public override string DefaultText => Default.ToString(CultureInfo.InvariantCulture);

    public override bool TryAccept(string text, [NotNullWhen(true)] out string? value)
    {
        value = long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number >= Min && number <= Max
            ? number.ToString(CultureInfo.InvariantCulture)
            : null;
        return value is not null;
    }
}

sealed record ComboOption(string Name, string Default, IReadOnlyList<string> Choices) : EngineOption(Name)
{
    public override string DefaultText => Default;

    public override bool TryAccept(string text, [NotNullWhen(true)] out string? value)
    {
        value = Choices.FirstOrDefault(choice => string.Equals(choice, text, StringComparison.OrdinalIgnoreCase));
        return value is not null;
    }
}

sealed record StringOption(string Name, string Default) : EngineOption(Name)
{
    public override string DefaultText => Default;

    public override bool TryAccept(string text, [NotNullWhen(true)] out string? value)
    {
        value = text.AsSpan().ContainsAny('\n', '\r') ? null : text;
        return value is not null;
    }
}

sealed record ButtonOption(string Name) : EngineOption(Name)
{
    public override string? DefaultText => null;

    public override bool TryAccept(string text, [NotNullWhen(true)] out string? value)
    {
        value = null;
        return false;
    }
}
