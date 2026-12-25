using System.Xml.Linq;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// Keeps the obfuscated fonts of a book as its container states them while the package or a font file changes (#705). The key of such a font
/// comes from an identifier of the package and the encryption file names it by its path, so an edit of either would leave a font that no
/// reader opens.
/// </summary>
public static class ObfuscatedFontEdits
{
    /// <summary>What the fonts of the book open with now, for <see cref="PackageFonts.KeepIn"/> after an edit of its package; null for a book without an encryption file.</summary>
    internal static PackageFonts? Capture( Book book ) => book is { IsEpub: true, PackagePath: not null } && book.Resources.ContainsKey( EpubFormat.EncryptionPath )
        ? new( ObfuscatedFonts.Of( book.Resources, book.Metadata ), PackageIdentifiers.Of( PackageDocument.Read( book ) ) )
        : null;

    /// <summary>Puts a file in the place of the one at <paramref name="path"/>. A font is obfuscated as the container states; any other file is no longer named there.</summary>
    public static void Replace( Book book, string path, ImmutableArray<byte> file )
    {
        book.Resources[ path ] = file;
        if ( Capture( book ) is not { } fonts || !fonts.Fonts.Methods.TryGetValue( path, out var method ) )
            return;
        if ( ObfuscatedFonts.IsFont( file ) && ObfuscatedFonts.Knows( method ) )
        {
            fonts.Store( book, path, method, file );
        }
        else
        {
            Remove( book, path );
        }
    }

    /// <summary>Lets the encryption file name a renamed file at its new path.</summary>
    public static void Rename( Book book, string path, string target ) =>
        EditEntries( book, path, entry => entry.Set( EncryptionNames.CipherReference, EncryptionNames.Uri, SourceNavigation.Relative( "", target ) ) );

    /// <summary>Takes a removed file out of the encryption file, and with its last entry the encryption file out of the book.</summary>
    public static void Remove( Book book, string path ) => EditEntries( book, path, entry => entry.Data.Remove() );

    private static void EditEntries( Book book, string path, Action<EncryptionEntry> edit )
    {
        if ( EncryptionEntry.Read( book.Resources ) is not { } encryption )
            return;
        var named = EncryptionEntry.All( encryption ).Where( entry => entry.Path == path ).ToArray();
        if ( named.Length == 0 )
            return;

        foreach ( var entry in named )
        {
            edit( entry );
        }

        if ( encryption.Root!.HasElements )
        {
            book.Resources[ EpubFormat.EncryptionPath ] = PackageDocument.Bytes( encryption );
        }
        else
        {
            book.Resources.Remove( EpubFormat.EncryptionPath );
        }
    }

    /// <summary>The fonts of a book and the identifiers that open them, at one moment.</summary>
    internal sealed record PackageFonts( ObfuscatedFonts Fonts, PackageIdentifiers Identifiers )
    {
        /// <summary>Obfuscates every font that opened before with the key that the package of the book gives now. Without a change of an identifier no font changes.</summary>
        internal void KeepIn( Book book )
        {
            if ( Capture( book ) is not { } now || now.Identifiers.Same( Identifiers ) )
                return;
            foreach ( var ( path, method ) in now.Fonts.Methods )
            {
                if ( ObfuscatedFonts.Knows( method ) && book.Resources.TryGetValue( path, out var stored ) && Fonts.Readable( path, stored ) is var font && ObfuscatedFonts.IsFont( font ) )
                {
                    now.Store( book, path, method, font );
                }
            }
        }

        /// <summary>
        /// Writes a font as the container states it. Where no identifier is the UUID that Adobe's method needs, the font takes the method of the
        /// specification. A package without an identifier has no key, so the font stays plain until it gets one.
        /// </summary>
        internal void Store( Book book, string path, string method, ImmutableArray<byte> font )
        {
            var identifier = method == EncryptionNames.AdobeObfuscation ? Identifiers.Uuid : Identifiers.Unique;
            if ( identifier is null && Identifiers.Unique is not null )
            {
                method = EncryptionNames.EpubObfuscation;
                identifier = Identifiers.Unique;
                EditEntries( book, path, entry => entry.Set( EncryptionNames.EncryptionMethod, EncryptionNames.Algorithm, method ) );
            }

            book.Resources[ path ] = identifier is null ? font : ObfuscatedFonts.Mixed( font, method, identifier ) ?? font;
        }
    }

    /// <summary>The identifiers of a package, which the keys of its fonts come from: the unique one, or the first where the package names none, and all of them in their order.</summary>
    internal sealed record PackageIdentifiers( string? Unique, ImmutableArray<string> All )
    {
        /// <summary>The first identifier that Adobe's method can use.</summary>
        internal string? Uuid => All.FirstOrDefault( identifier => ObfuscatedFonts.Key( EncryptionNames.AdobeObfuscation, identifier ) is not null );

        internal bool Same( PackageIdentifiers other ) => Unique == other.Unique && All.SequenceEqual( other.All );

        internal static PackageIdentifiers Of( XDocument package )
        {
            var unique = ( string? ) package.Root?.Attribute( MarkupAttributes.UniqueIdentifier );
            var identifiers = EpubFormat.PackageChildren( package, EpubElements.Metadata )
                .Where( element => element.Name.LocalName == EpubElements.Identifier && !string.IsNullOrWhiteSpace( element.Value ) )
                .ToArray();
            var main = identifiers.FirstOrDefault( element => unique is not null && ( string? ) element.Attribute( MarkupAttributes.Id ) == unique ) ?? identifiers.FirstOrDefault();
            return new( main?.Value, [ .. identifiers.Select( element => element.Value ) ] );
        }
    }
}
