using System.Text.Json;

namespace Vipl.BookProof.Core;

/// <summary>Reads optional members of bibliographic JSON without failing on a missing member or another kind of value.</summary>
internal static class JsonFields
{
    /// <summary>The member of an object, or the default element when <paramref name="item"/> is not an object or has no such member.</summary>
    internal static JsonElement Property( JsonElement item, string name ) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty( name, out var value ) ? value : default;

    /// <summary>The trimmed text of a string member, or of a number when <paramref name="allowNumber"/> is set; otherwise null.</summary>
    internal static string? Text( JsonElement item, string name, bool allowNumber = false ) => Property( item, name ) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString()?.Trim(),
        { ValueKind: JsonValueKind.Number } value when allowNumber => value.GetRawText(),
        _ => null
    };
}
