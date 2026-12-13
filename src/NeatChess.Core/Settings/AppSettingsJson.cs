using System.Text.Json;
using System.Text.Json.Serialization;

/// <param name="Theme">The id of the picked theme. A value that isn't a JSON string reads as null.</param>
/// <param name="ThemeMode">"system", "light", or "dark". A value that isn't a JSON string reads as null.</param>
sealed record SettingsFile(
    string? AppendFinishedGamesTo = null,
    [property: JsonConverter(typeof(LenientString))] string? Theme = null,
    [property: JsonConverter(typeof(LenientString))] string? ThemeMode = null);

/// <summary>
/// Reads a JSON string as itself and any other value, a number, a boolean, an object, or an array, as null, so a setting of the
/// wrong type falls back to its default instead of making the whole file unreadable.
/// </summary>
sealed class LenientString : JsonConverter<string?>
{
    public override bool HandleNull => true;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    IgnoreReadOnlyProperties = true,
    AllowOutOfOrderMetadataProperties = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SettingsFile))]
sealed partial class AppSettingsJson : JsonSerializerContext;
