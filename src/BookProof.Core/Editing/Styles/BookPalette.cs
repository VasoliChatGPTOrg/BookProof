using System.Globalization;
using System.Text;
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
