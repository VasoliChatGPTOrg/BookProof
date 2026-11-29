using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BookProof.Core;

/// <summary>
/// The book's color palette: paper, text, heading, accent and link colors written to their own stylesheet. It is linked after the
/// design stylesheets, so applying another design keeps the palette, and its colors never change the typography.
/// </summary>
public static partial class BookPalette
{
    private const string Stem = "Styles/bookproof-palette";
    private const string ManifestIdStem = "bookproof-palette";
    private const string Marker = "/* BookProof palette: ";
    private const string CatalogFormat = "BookProof palettes v1";
    private const string CatalogStem = "Styles/bookproof-palettes";

    private sealed record Catalog( string Format, ImmutableArray<BookDesignPalette> Palettes );

    private static readonly string[] Roles = [ "paper", "text", "heading", "accent", "link" ];

    [ GeneratedRegex( @"--bookproof-(paper|text|heading|accent|link):\s*(#[0-9a-fA-F]{3,6})\s*;" ) ]
    private static partial Regex RoleDeclarations();

    /// <summary>The palette the book carries, or null when it uses its design's colors.</summary>
    public static BookDesignPalette? Read( Book book )
    {
        if ( StylesheetPath( book ) is not { } path )
            return null;
        var css = Encoding.UTF8.GetString( [ .. book.Resources[ path ] ] );
        var name = css[ Marker.Length .. css.IndexOf( " */", StringComparison.Ordinal ) ];
        var colors = RoleDeclarations().Matches( css ).ToDictionary( match => match.Groups[ 1 ].Value, match => match.Groups[ 2 ].Value, StringComparer.Ordinal );
        return new( name, [ .. Roles.Select( role => colors.GetValueOrDefault( role, "" ) ) ] );
    }

    /// <summary>Writes the palette stylesheet, registers it and links it last in every document.</summary>
    internal static void Apply( Book book, BookDesignPalette palette )
    {
        var valid = BookDesignFile.ValidatePalette( palette ) ?? throw new InvalidDataException( ErrorText.TheBookDesignPaletteIsInvalid );
        if ( !book.IsEpub || book.PackagePath is null )
        {
            throw new BookOperationRefusedException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }

        var path = StylesheetPath( book ) ?? BookAssets.AvailablePath( book, Stem, EpubFormat.CssExtension );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( Css( valid ) ) ];
        BookAssets.Register( book, path, EpubFormat.Css, ManifestIdStem );
        BookStyles.LinkEverywhere( book, path );
    }

    /// <summary>
    /// Removes the book's palette so every color role comes from the applied design again: its links leave every document and the
    /// stylesheet leaves the package.
    /// </summary>
    internal static void Remove( Book book )
    {
        var path = StylesheetPath( book ) ?? throw new BookOperationRefusedException( ErrorText.TheBookHasNoOwnPalette );
        foreach ( var document in book.AllDocuments )
        {
            var href = SourceNavigation.Relative( document.Path, path );
            if ( document.Dom.Head?.QuerySelectorAll( HtmlTags.Link ).Where( link => link.GetAttribute( MarkupAttributes.Href ) == href ).ToArray() is not { Length: > 0 } links )
                continue;
            document.Edit( _ =>
            {
                foreach ( var link in links )
                {
                    link.Remove();
                }
            } );
        }

        BookFiles.Remove( book, path );
    }

    /// <summary>The custom palettes saved in the book, in the order they were saved.</summary>
    public static ImmutableArray<BookDesignPalette> CustomPalettes( Book book ) => ReadCatalog( book ).Palettes;

    /// <summary>
    /// Saves a reusable custom palette in the book's palette catalog. Invalid colors, an empty name and a name another saved palette or
    /// one of <paramref name="reserved"/> already has (compared without case after Unicode normalization) are refused.
    /// </summary>
    internal static void SaveCustom( Book book, BookDesignPalette palette, IEnumerable<string> reserved )
    {
        var valid = BookDesignFile.ValidatePalette( palette ) ?? throw new InvalidDataException( ErrorText.TheBookDesignPaletteIsInvalid );
        var ( path, palettes ) = ReadCatalog( book );
        static string Key( string name ) => name.Trim().Normalize( NormalizationForm.FormKC ).ToUpperInvariant();
        if ( palettes.Select( entry => entry.Name ).Concat( reserved ).Any( name => Key( name ) == Key( valid.Name ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.BookPaletteNameAlreadyExists );
        }

        path ??= BookAssets.AvailablePath( book, CatalogStem, EpubFormat.JsonExtension );
        book.Resources[ path ] = [ .. JsonSerializer.SerializeToUtf8Bytes( new Catalog( CatalogFormat, [ .. palettes, valid ] ) ) ];
        BookAssets.Register( book, path, EpubFormat.Json, CatalogStem.Replace( "Styles/", "", StringComparison.Ordinal ) );
    }

    private static ( string? Path, ImmutableArray<BookDesignPalette> Palettes ) ReadCatalog( Book book )
    {
        foreach ( var ( path, bytes ) in BookAssets.JsonCatalogs( book, "{\"Format\":\"" + CatalogFormat + "\"," ) )
        {
            try
            {
                var catalog = JsonSerializer.Deserialize<Catalog>( bytes.AsSpan() );
                if ( catalog is null || catalog.Palettes.IsDefault || catalog.Palettes.Any( palette => BookDesignFile.ValidatePalette( palette ) is null ) )
                {
                    throw new JsonException();
                }

                return ( path, catalog.Palettes );
            }
            catch ( Exception error ) when ( error is JsonException or InvalidDataException )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.DamagedBookPalettes, path ), error );
            }
        }

        return ( null, [] );
    }

    /// <summary>The palette stylesheet, found by its marker among the book's stylesheets.</summary>
    public static string? StylesheetPath( Book book ) => book.Resources
        .Where( pair => pair.Key.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) && pair.Value.AsSpan().StartsWith( Encoding.UTF8.GetBytes( Marker ) ) )
        .Select( pair => pair.Key )
        .Order( StringComparer.Ordinal )
        .FirstOrDefault();

    private static string Css( BookDesignPalette palette )
    {
        var css = new StringBuilder( Marker ).Append( palette.Name.Replace( "*/", "", StringComparison.Ordinal ) ).Append( " */\n:root {\n" );
        foreach ( var ( role, color ) in Roles.Zip( palette.Colors ) )
        {
            css.Append( CultureInfo.InvariantCulture, $"  --bookproof-{role}: {color};\n" );
        }

        return css.Append( "}\nbody { background-color: var(--bookproof-paper); color: var(--bookproof-text); }\n" )
            .Append( "h1, h2, h3, h4, h5, h6 { color: var(--bookproof-heading); }\n" )
            .Append( "hr, blockquote { border-color: var(--bookproof-accent); }\n" )
            .Append( "a { color: var(--bookproof-link); }\n" )
            .ToString();
    }
}
