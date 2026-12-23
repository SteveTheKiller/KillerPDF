using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
namespace KillerFamily.Compat;

/// <summary>The serializer calls the shared files make, answered from SavedTypes: the app's own JsonSerializerContext, in this
/// namespace, with a JsonSerializable line for every type it saves or prints. Native builds cannot work those out at run time,
/// so a type without a line throws and names itself.</summary>
internal static class JsonSerializer
{
    private static readonly JsonSerializerOptions Plain = new() { TypeInfoResolver = SavedTypes.Default };
    // A caller's own options (naming, converters, enums as text) are kept, with SavedTypes answering for the types,
    // so a file written here reads the same as one the Windows build wrote.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> Kept = new();
    private static JsonSerializerOptions With(JsonSerializerOptions? options) => options switch
    {
        null => Plain,
        { TypeInfoResolver: not null } => options,
        _ => Kept.GetValue(options, own => new JsonSerializerOptions(own) { TypeInfoResolver = SavedTypes.Default }),
    };
    private static JsonTypeInfo<T> Info<T>(JsonSerializerOptions? options) => (JsonTypeInfo<T>)With(options).GetTypeInfo(typeof(T));
    public static T? Deserialize<T>(string json) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(null));
    public static T? Deserialize<T>(string json, JsonSerializerOptions? options) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(options));
    public static T? Deserialize<T>(byte[] json) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(null));
    public static T? Deserialize<T>(Stream json, JsonSerializerOptions? options = null) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(options));
    public static string Serialize<T>(T value, JsonSerializerOptions? options = null) => System.Text.Json.JsonSerializer.Serialize(value, Info<T>(options));
    public static void Serialize<T>(Stream json, T value, JsonSerializerOptions? options = null) => System.Text.Json.JsonSerializer.Serialize(json, value, Info<T>(options));
    // A caller that names its own type info already works in a native build, so it is passed straight through.
    public static T? Deserialize<T>(string json, JsonTypeInfo<T> info) => System.Text.Json.JsonSerializer.Deserialize(json, info);
    public static string Serialize<T>(T value, JsonTypeInfo<T> info) => System.Text.Json.JsonSerializer.Serialize(value, info);
}
