using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Formatting;

/// <summary>Registers a design resource in the EPUB and locates it by its persisted format marker.</summary>
internal static class BookDesignResources
{
    internal static IEnumerable<( string Path, ImmutableArray<byte> Bytes )> OfFormat( Book book, string format ) =>
        BookAssets.JsonCatalogs( book, "{\"Format\":\"" + format + "\"," );

    internal static void Write<T>( Book book, string? path, string id, T value, JsonTypeInfo<T> json )
    {
        path ??= BookAssets.AvailablePath( book, "Styles/" + id, EpubFormat.JsonExtension );
        book.Resources[ path ] = [ .. JsonSerializer.SerializeToUtf8Bytes( value, json ) ];
        BookAssets.Register( book, path, EpubFormat.Json, id );
    }
}
