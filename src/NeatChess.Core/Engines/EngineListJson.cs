using System.Text.Json.Serialization;

sealed record EngineListFile(IReadOnlyList<EngineEntry> Engines);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    IgnoreReadOnlyProperties = true,
    AllowOutOfOrderMetadataProperties = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(EngineListFile))]
sealed partial class EngineListJson : JsonSerializerContext;
