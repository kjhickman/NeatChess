using System.Text.Json.Serialization;

sealed record SettingsFile(string? AppendFinishedGamesTo = null);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    IgnoreReadOnlyProperties = true,
    AllowOutOfOrderMetadataProperties = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SettingsFile))]
sealed partial class AppSettingsJson : JsonSerializerContext;
