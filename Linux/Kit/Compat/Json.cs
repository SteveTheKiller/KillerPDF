using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
namespace KillerFamily.Compat;

/// <summary>The serializer calls the shared files make, answered from SavedTypes: the app's own JsonSerializerContext, in this
/// namespace, with a JsonSerializable line for every type it saves. Native builds cannot work those out at run time.</summary>
internal static class JsonSerializer
{
    private static readonly JsonSerializerOptions Plain = new() { TypeInfoResolver = SavedTypes.Default };
    private static readonly JsonSerializerOptions Indented = new() { TypeInfoResolver = SavedTypes.Default, WriteIndented = true };
    private static JsonTypeInfo<T> Info<T>(JsonSerializerOptions? options) => (JsonTypeInfo<T>)(options?.WriteIndented == true ? Indented : Plain).GetTypeInfo(typeof(T));
    public static T? Deserialize<T>(string json) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(null));
    public static T? Deserialize<T>(byte[] json) => System.Text.Json.JsonSerializer.Deserialize(json, Info<T>(null));
    public static string Serialize<T>(T value, JsonSerializerOptions? options = null) =>
        Plain.TryGetTypeInfo(typeof(T), out _) ? System.Text.Json.JsonSerializer.Serialize(value, Info<T>(options)) : Report(value, options?.WriteIndented == true);

    /// <summary>The command line prints unnamed types, which no list can name. They are only ever written, so a missing saved type still throws when it is read back.</summary>
    private static string Report(object? value, bool indented)
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = indented })) Write(json, value);
        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The project keeps its own types whole.")]
    private static void Write(Utf8JsonWriter json, object? value)
    {
        switch (value)
        {
            case null: json.WriteNullValue(); break;
            case string text: json.WriteStringValue(text); break;
            case bool flag: json.WriteBooleanValue(flag); break;
            case Enum name: json.WriteNumberValue(Convert.ToInt64(name)); break;
            case int or long or short or byte or uint or ushort: json.WriteNumberValue(Convert.ToInt64(value)); break;
            case double number: json.WriteNumberValue(number); break;
            case float number: json.WriteNumberValue(number); break;
            case decimal number: json.WriteNumberValue(number); break;
            case DateTime time: json.WriteStringValue(time); break;
            case DateTimeOffset time: json.WriteStringValue(time); break;
            case TimeSpan span: json.WriteStringValue(span.ToString("c")); break;
            case Guid id: json.WriteStringValue(id); break;
            case System.Collections.IDictionary map:
                json.WriteStartObject();
                foreach (System.Collections.DictionaryEntry pair in map) { json.WritePropertyName(Convert.ToString(pair.Key, System.Globalization.CultureInfo.InvariantCulture)!); Write(json, pair.Value); }
                json.WriteEndObject(); break;
            case System.Collections.IEnumerable list:
                json.WriteStartArray();
                foreach (object? item in list) Write(json, item);
                json.WriteEndArray(); break;
            default:
                json.WriteStartObject();
                foreach (var property in value.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                {
                    if (!property.CanRead || property.GetIndexParameters().Length > 0 || Attribute.IsDefined(property, typeof(System.Text.Json.Serialization.JsonIgnoreAttribute))) continue;
                    var named = (System.Text.Json.Serialization.JsonPropertyNameAttribute?)Attribute.GetCustomAttribute(property, typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute));
                    json.WritePropertyName(named?.Name ?? property.Name); Write(json, property.GetValue(value));
                }
                json.WriteEndObject(); break;
        }
    }
}
