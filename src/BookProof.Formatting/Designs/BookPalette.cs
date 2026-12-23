using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The book's color palette: paper, text, heading, accent and link colors written to their own stylesheet. It is linked after the
/// design stylesheets, so applying another design keeps the palette, and its colors never change the typography.
/// </summary>
public static partial class BookPalette
{
    private const string Stem = "Styles/bookproof-palette";
    private const string ManifestIdStem = "bookproof-palette";
    private const string CatalogFormat = "BookProof palettes v1";
    private const string CatalogId = "bookproof-palettes";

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
        var name = css[ BookColorStylesheet.Marker.Length .. css.IndexOf( " */", StringComparison.Ordinal ) ];
        var colors = RoleDeclarations().Matches( css ).ToDictionary( match => match.Groups[ 1 ].Value, match => match.Groups[ 2 ].Value, StringComparer.Ordinal );
        return new( name, [ .. Roles.Select( role => colors.GetValueOrDefault( role, "" ) ) ] );
    }

    /// <summary>Writes the palette stylesheet, registers it and links it last in every document.</summary>
    internal static void Apply( Book book, BookDesignPalette palette )
    {
        var valid = BookDesignFile.ValidatePalette( palette ) ?? throw new InvalidDataException( FormattingText.TheBookDesignPaletteIsInvalid );
        if ( !book.IsEpub || book.PackagePath is null )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.NamedStylesCanOnlyChangeTheRevisionEPUB );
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
        var path = StylesheetPath( book ) ?? throw new BookOperationRefusedException( FormattingText.TheBookHasNoOwnPalette );
        BookStyles.UnlinkEverywhere( book, path );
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
        var valid = BookDesignFile.ValidatePalette( palette ) ?? throw new InvalidDataException( FormattingText.TheBookDesignPaletteIsInvalid );
        var ( path, palettes ) = ReadCatalog( book );
        if ( NameConflict( valid.Name, palettes.Select( entry => entry.Name ).Concat( reserved ) ) is { } refusal )
        {
            throw new BookOperationRefusedException( refusal );
        }

        BookDesignResources.Write( book, path, CatalogId, new Catalog( CatalogFormat, [ .. palettes, valid ] ), PaletteJson.Default.Catalog );
    }

    /// <summary>The palette editor and the catalog use the same name check.</summary>
    internal static string? NameConflict( string name, IEnumerable<string> takenNames )
    {
        try
        {
            var key = BookThemes.NormalizedName( name );
            return takenNames.Any( taken => BookThemes.NormalizedName( taken ) == key ) ? FormattingText.BookPaletteNameAlreadyExists : null;
        }
        catch ( ArgumentException )
        {
            return FormattingText.TheBookDesignPaletteIsInvalid;
        }
    }

    private static ( string? Path, ImmutableArray<BookDesignPalette> Palettes ) ReadCatalog( Book book )
    {
        foreach ( var ( path, bytes ) in BookDesignResources.OfFormat( book, CatalogFormat ) )
        {
            try
            {
                var catalog = JsonSerializer.Deserialize( bytes.AsSpan(), PaletteJson.Default.Catalog );
                if ( catalog is null || catalog.Palettes.IsDefault || catalog.Palettes.Any( palette => BookDesignFile.ValidatePalette( palette ) is null ) )
                {
                    throw new JsonException();
                }

                return ( path, catalog.Palettes );
            }
            catch ( Exception error ) when ( error is JsonException or InvalidDataException )
            {
                throw new InvalidDataException( ErrorText.Format( FormattingText.DamagedBookPalettes, path ), error );
            }
        }

        return ( null, [] );
    }

    /// <summary>The palette stylesheet, found by its marker among the book's stylesheets.</summary>
    public static string? StylesheetPath( Book book ) => BookColorStylesheet.Path( book );

    private static string Css( BookDesignPalette palette )
    {
        var css = new StringBuilder( BookColorStylesheet.Marker ).Append( palette.Name.Replace( "*/", "", StringComparison.Ordinal ) ).Append( " */\n:root {\n" );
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

    [ JsonSerializable( typeof( Catalog ) ) ]
    private sealed partial class PaletteJson : JsonSerializerContext;
}
