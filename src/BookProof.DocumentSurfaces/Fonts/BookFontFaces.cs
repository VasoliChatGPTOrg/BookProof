using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Fonts;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The faces a book embeds for one CSS family, registered under that family's name rather than the names inside the font files.</summary>
public sealed class BookFontCollection( Uri key ) : FontCollectionBase
{
    public override Uri Key { get; } = key;

    /// <summary>Adds the face in <paramref name="bytes"/> under <paramref name="family"/>, or returns false when the platform cannot load it.</summary>
    public bool TryAdd( string family, ImmutableArray<byte> bytes )
    {
        // The platform typeface keeps reading its tables from the stream, so the stream lives as long as the face.
        var stream = new MemoryStream( [ .. bytes ], false );
        // The face is listed under the family its file names as well; Design asks only for the CSS family.
        if ( TryAddGlyphTypeface( stream, out var face ) )
            return face.FamilyName == family || TryAddGlyphTypeface( family, new FontCollectionKey( face.Style, face.Weight, face.Stretch ), face );
        stream.Dispose();
        return false;
    }
}

/// <summary>
/// Registers the faces books embed for their @font-face families with the font manager, so Design renders a book font as a
/// reader would. One collection holds the faces of one family, keyed by a hash of the family and its bytes, so equal faces
/// share it across books and edits; a family whose files the platform cannot load falls through to the next family.
/// </summary>
public static class BookFontFaces
{
    private const string CollectionPrefix = "fonts:bookproof-";
    private const int CollectionHashBytes = 8;

    private sealed record Registration( long Revision, IReadOnlyDictionary<string, FontFamily> Faces );

    private static readonly Dictionary<string, FontFamily?> Collections = new( StringComparer.Ordinal );
    private static readonly ConditionalWeakTable<Book, Registration> Books = new();
    private static readonly IReadOnlyDictionary<string, FontFamily> None = new Dictionary<string, FontFamily>();

    /// <summary>The rendered family of each declared family of the book whose embedded faces load, by CSS family name.</summary>
    public static IReadOnlyDictionary<string, FontFamily> For( Book? book )
    {
        if ( book is null )
            return None;
        if ( Books.TryGetValue( book, out var registration ) && registration.Revision == book.Resources.Revision )
            return registration.Faces;
        registration = new( book.Resources.Revision, Register( book ) );
        Books.AddOrUpdate( book, registration );
        return registration.Faces;
    }

    private static IReadOnlyDictionary<string, FontFamily> Register( Book book )
    {
        var faces = new Dictionary<string, FontFamily>( StringComparer.OrdinalIgnoreCase );
        var obfuscated = ObfuscatedFonts.Of( book.Resources, book.Metadata );
        foreach ( var font in BookFontDiscovery.Declared( book ) )
        {
            ImmutableArray<byte>[] files = [ .. font.Resources.Select( path => obfuscated.Readable( path, book.Resources[ path ] ) ) ];
            if ( files.Length > 0 && Collection( font.Family, files ) is { } family )
            {
                faces[ font.Family ] = family;
            }
        }
        return faces;
    }

    private static FontFamily? Collection( string family, ImmutableArray<byte>[] files )
    {
        var key = CollectionPrefix + Hash( family, files );
        if ( Collections.TryGetValue( key, out var registered ) )
            return registered;
        var collection = new BookFontCollection( new Uri( key ) );
        var loaded = files.Aggregate( false, ( any, file ) => any | collection.TryAdd( family, file ) );
        if ( loaded )
        {
            FontManager.Current.AddFontCollection( collection );
        }
        else
        {
            ( ( IDisposable ) collection ).Dispose();
        }
        registered = loaded ? new FontFamily( key + "#" + family ) : null;
        Collections[ key ] = registered;
        return registered;
    }

    private static string Hash( string family, ImmutableArray<byte>[] files )
    {
        using var hash = IncrementalHash.CreateHash( HashAlgorithmName.SHA256 );
        hash.AppendData( Encoding.UTF8.GetBytes( family ) );
        foreach ( var file in files )
        {
            hash.AppendData( file.AsSpan() );
        }
        return Convert.ToHexStringLower( hash.GetHashAndReset().AsSpan( 0, CollectionHashBytes ) );
    }
}
