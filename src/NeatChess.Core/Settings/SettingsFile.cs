using System.Text.Json;
using System.Text.Json.Serialization;

/// <param name="Theme">The id of the picked theme. A value that isn't a JSON string reads as null.</param>
/// <param name="ThemeMode">"system", "light", or "dark". A value that isn't a JSON string reads as null.</param>
/// <param name="AnalysisEngine">The id of the engine last analysed with. A value that isn't a JSON string reads as null.</param>
/// <param name="AnalysisLines">The lines last asked of an analysis. A value that isn't a whole JSON number reads as null.</param>
/// <param name="AnalysisOn">Whether the user last left analysis on. A value that isn't a JSON boolean reads as null.</param>
sealed record SettingsFile(
    string? AppendFinishedGamesTo = null,
    [property: JsonConverter(typeof(LenientString))] string? Theme = null,
    [property: JsonConverter(typeof(LenientString))] string? ThemeMode = null,
    [property: JsonConverter(typeof(LenientString))] string? AnalysisEngine = null,
    [property: JsonConverter(typeof(LenientInt))] int? AnalysisLines = null,
    [property: JsonConverter(typeof(LenientBool))] bool? AnalysisOn = null);

/// <summary>
/// Reads a JSON value of the setting's type as itself and any other value, such as an object or an array, as null, so a setting
/// of the wrong type falls back to its default instead of making the whole file unreadable.
/// </summary>
abstract class Lenient<T> : JsonConverter<T>
{
    public sealed override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = ValueOrNull(ref reader);
        if (value is null)
        {
            reader.Skip();
        }

        return value;
    }

    protected abstract T? ValueOrNull(ref Utf8JsonReader reader);
}

sealed class LenientString : Lenient<string?>
{
    protected override string? ValueOrNull(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.String ? reader.GetString() : null;

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

/// <summary>Reads a whole JSON number that an <see cref="int"/> holds.</summary>
sealed class LenientInt : Lenient<int?>
{
    protected override int? ValueOrNull(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number) ? number : null;

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options) => writer.WriteNumberValue(value!.Value);
}

sealed class LenientBool : Lenient<bool?>
{
    protected override bool? ValueOrNull(ref Utf8JsonReader reader) =>
        reader.TokenType is JsonTokenType.True or JsonTokenType.False ? reader.GetBoolean() : null;

    public override void Write(Utf8JsonWriter writer, bool? value, JsonSerializerOptions options) => writer.WriteBooleanValue(value!.Value);
}
