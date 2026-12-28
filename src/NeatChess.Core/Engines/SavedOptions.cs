using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ChessLite.Uci;

/// <summary>
/// How a saved file holds an engine's options: each an object whose <c>type</c> is the option's UCI type, beside the option's own
/// properties. The names of those properties are the package's, so <c>SavedOptionsTests</c> pins the text.
/// </summary>
static class SavedOptions
{
    /// <summary>
    /// How <paramref name="context"/> reads and writes a <typeparamref name="T"/> that holds options. The context must list every
    /// kind of <see cref="UciOption"/>.
    /// </summary>
    public static JsonTypeInfo<T> In<T>(JsonSerializerContext context) =>
        (JsonTypeInfo<T>)new JsonSerializerOptions(context.Options) { TypeInfoResolver = context.WithAddedModifier(NameKinds) }.GetTypeInfo(typeof(T));

    static void NameKinds(JsonTypeInfo type)
    {
        if (type.Type == typeof(UciOption))
        {
            type.PolymorphismOptions = new()
            {
                TypeDiscriminatorPropertyName = "type",
                DerivedTypes =
                {
                    new(typeof(UciOption.Check), "check"),
                    new(typeof(UciOption.Spin), "spin"),
                    new(typeof(UciOption.Combo), "combo"),
                    new(typeof(UciOption.Text), "string"),
                    new(typeof(UciOption.Button), "button"),
                },
            };
        }
    }
}
