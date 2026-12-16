using System.Text.Json.Serialization;
using System.Text.Json;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The book's styling before its first design: the named-styles stylesheet (or its absence) with the documents that linked it, and the
/// palette stylesheet. It is stored in the book, so it survives saving the project, and restoring it changes only stylesheets and their
/// links, never the text.
/// </summary>
public static partial class BookDesignOrigin
{
    private const string SnapshotFormat = "BookProof design origin v1";
    private const string Stem = "Styles/bookproof-design-origin";
    private const string ManifestIdStem = "bookproof-design-origin";

    private sealed record Snapshot( string Format, string? ManagedPath, string? Managed, ImmutableArray<string> LinkedDocuments, string? PalettePath, string? Palette );

    /// <summary>Whether the book remembers the styling it had before its first design.</summary>
    public static bool IsAvailable( Book book ) => Read( book ) is not null;

    /// <summary>Records the current styling unless an earlier design already recorded the original one.</summary>
    internal static void CaptureIfMissing( Book book )
    {
        if ( Read( book ) is not null || !book.IsEpub || book.PackagePath is null )
            return;
        var managed = BookStyles.ManagedStylesheetPath( book );
        var exists = book.Resources.TryGetValue( managed, out var managedBytes );
        var linked = exists
            ? book.AllDocuments.Where( document => Book.LocalStylesheetPaths( document.Dom, document.Path ).Contains( managed, StringComparer.Ordinal ) ).Select( document => document.Path )
            : [];
        var palette = BookPalette.StylesheetPath( book );
        var snapshot = new Snapshot( SnapshotFormat,
            managed,
            exists ? Convert.ToBase64String( managedBytes.AsSpan() ) : null,
            [ .. linked ],
            palette,
            palette is null ? null : Convert.ToBase64String( book.Resources[ palette ].AsSpan() ) );
        var path = BookAssets.AvailablePath( book, Stem, EpubFormat.JsonExtension );
        book.Resources[ path ] = [ .. JsonSerializer.SerializeToUtf8Bytes( snapshot, OriginJson.Default.Snapshot ) ];
        BookAssets.Register( book, path, EpubFormat.Json, ManifestIdStem );
    }

    /// <summary>Puts the recorded named-styles and palette stylesheets back and forgets the record.</summary>
    internal static void Restore( Book book )
    {
        var ( path, managedPath, snapshot ) = Read( book ) ?? throw new BookOperationRefusedException( FormattingText.TheBookHasNoOriginalDesign );
        if ( snapshot.Managed is { } managed )
        {
            book.Resources[ managedPath ] = [ .. Convert.FromBase64String( managed ) ];
            BookStyles.UnlinkEverywhere( book, managedPath, snapshot.LinkedDocuments.ToHashSet( StringComparer.Ordinal ) );
        }
        else if ( book.Resources.ContainsKey( managedPath ) )
        {
            BookStyles.UnlinkEverywhere( book, managedPath );
            BookFiles.Remove( book, managedPath );
        }

        if ( snapshot is { Palette: { } palette, PalettePath: { } palettePath } )
        {
            if ( BookPalette.StylesheetPath( book ) is { } current && current != palettePath )
            {
                BookPalette.Remove( book );
            }

            book.Resources[ palettePath ] = [ .. Convert.FromBase64String( palette ) ];
            BookAssets.Register( book, palettePath, EpubFormat.Css, "bookproof-palette" );
            BookStyles.LinkEverywhere( book, palettePath );
        }
        else if ( BookPalette.StylesheetPath( book ) is not null )
        {
            BookPalette.Remove( book );
        }

        BookFiles.Remove( book, path );
    }

    private static ( string Path, string ManagedPath, Snapshot Snapshot )? Read( Book book )
    {
        foreach ( var ( path, bytes ) in BookAssets.JsonCatalogs( book, "{\"Format\":\"" + SnapshotFormat + "\"," ) )
        {
            try
            {
                if ( JsonSerializer.Deserialize( bytes.AsSpan(), OriginJson.Default.Snapshot ) is { Format: SnapshotFormat, ManagedPath: { } managedPath, LinkedDocuments.IsDefault: false } snapshot )
                    return ( path, managedPath, snapshot );
            }
            catch ( Exception error ) when ( error is JsonException or FormatException )
            {
                throw new InvalidDataException( ErrorText.Format( FormattingText.DamagedBookDesignOrigin, path ), error );
            }
        }

        return null;
    }

    [ JsonSerializable( typeof( Snapshot ) ) ]
    private sealed partial class OriginJson : JsonSerializerContext;
}
