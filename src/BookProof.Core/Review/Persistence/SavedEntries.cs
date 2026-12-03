using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>
/// Reading policy for saved data. A value read with <see cref="Annotated"/> options satisfies the nullable annotations of
/// its members, and a member a constructor requires must be present, so the code that restores it relies on the
/// annotations. Annotations cannot exclude a null collection entry; the entry lists below read each entry separately
/// and drop one that is null or unreadable, keeping the others.
/// </summary>
public static class SavedEntries
{
    private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> AnnotatedCopies = new();

    /// <summary>The default options with annotations respected, for saved data without options of its own.</summary>
    public static JsonSerializerOptions Default => Annotated( JsonSerializerOptions.Default );

    /// <summary>Annotated default options that read every array or list of <typeparamref name="T"/> entry by entry.</summary>
    public static JsonSerializerOptions ForEntries<T>() where T : class => EntryOptions<T>.Value;

    /// <summary>A copy of the options that refuses a null or missing value its annotation does not allow.</summary>
    public static JsonSerializerOptions Annotated( JsonSerializerOptions options ) => options.RespectNullableAnnotations && options.RespectRequiredConstructorParameters
        ? options
        : AnnotatedCopies.GetValue( options, static source => new( source )
        {
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true
        } );

    /// <summary>Whether a list read from a file holds a null entry, which the annotation of its element type cannot exclude.</summary>
    public static bool HasNullEntry<T>( IEnumerable<T?> entries ) where T : class => entries.Any( entry => entry is null );

    internal static List<T> Read<T>( ref Utf8JsonReader reader, JsonSerializerOptions options ) where T : class
    {
        if ( reader.TokenType != JsonTokenType.StartArray )
        {
            throw new JsonException();
        }

        var entryOptions = Annotated( options );
        using var document = JsonDocument.ParseValue( ref reader );
        List<T> entries = [];
        foreach ( var element in document.RootElement.EnumerateArray() )
        {
            if ( Entry<T>( element, entryOptions ) is { } entry )
            {
                entries.Add( entry );
            }
        }

        return entries;
    }

    private static T? Entry<T>( JsonElement element, JsonSerializerOptions options ) where T : class
    {
        if ( element.ValueKind == JsonValueKind.Null )
            return null;
        try
        {
            return element.Deserialize<T>( options );
        }
        catch ( JsonException )
        {
            return null;
        }
    }
}

file static class EntryOptions<T> where T : class
{
    internal static readonly JsonSerializerOptions Value = new( SavedEntries.Default )
    {
        Converters =
        {
            new SavedEntryArray<T>(), new SavedEntryImmutableArray<T>(), new SavedEntryList<T>()
        }
    };
}

/// <summary>A saved array of independent entries; see <see cref="SavedEntries"/>.</summary>
public sealed class SavedEntryArray<T> : JsonConverter<T[]> where T : class
{
    public override T[] Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options ) => [ .. SavedEntries.Read<T>( ref reader, options ) ];

    public override void Write( Utf8JsonWriter writer, T[] value, JsonSerializerOptions options ) => JsonSerializer.Serialize<IEnumerable<T>>( writer, value, options );
}

/// <summary>A saved list of independent entries; see <see cref="SavedEntries"/>.</summary>
public sealed class SavedEntryList<T> : JsonConverter<List<T>> where T : class
{
    public override List<T> Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options ) => SavedEntries.Read<T>( ref reader, options );

    public override void Write( Utf8JsonWriter writer, List<T> value, JsonSerializerOptions options ) => JsonSerializer.Serialize<IEnumerable<T>>( writer, value, options );
}

/// <summary>A saved immutable array of independent entries; see <see cref="SavedEntries"/>.</summary>
public sealed class SavedEntryImmutableArray<T> : JsonConverter<ImmutableArray<T>> where T : class
{
    public override ImmutableArray<T> Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options ) => [ .. SavedEntries.Read<T>( ref reader, options ) ];

    public override void Write( Utf8JsonWriter writer, ImmutableArray<T> value, JsonSerializerOptions options ) => JsonSerializer.Serialize<IEnumerable<T>>( writer, value.IsDefault ? [] : value, options );
}
