using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BookProof.Core;

/// <summary>Selected text of one document, as the source it was selected in.</summary>
public sealed record CharacterTarget( string Path, string Source, int Anchor, int Active );

/// <summary>
/// Font family and size of selected text and alignment of selected paragraphs. Each value is a managed class with one rule in
/// the BookProof stylesheet, so a profile that forbids inline styles still holds, and an element takes the new class in place
/// of an earlier one for the same property.
/// </summary>
public static partial class CharacterStyles
{
    private const string IdPrefix = "character-";
    private const string FontClassPrefix = "bp-font-";
    private const string SizeClassPrefix = "bp-size-";
    private const string AlignmentClassPrefix = "bp-align-";
    private const int MaximumSlugLength = 40;
    /// <summary>Bytes of the value's hash that keep classes of values with the same slug apart.</summary>
    private const int DistinguishingHashBytes = 3;

    [ GeneratedRegex( "[^a-z0-9]+" ) ]
    private static partial Regex SlugSeparators();

    /// <summary>Whether a managed style is a character style rather than a paragraph style.</summary>
    internal static bool Owns( NamedStyle style ) => style.Id.StartsWith( IdPrefix, StringComparison.Ordinal );

    /// <summary>The CSS value that selects one family: a generic family as written, any other family quoted.</summary>
    public static string FamilyValue( string family ) => CssFontFamilies.IsGeneric( family ) ? family.ToLowerInvariant() : "\"" + family + "\"";

    /// <summary>The managed style that sets one character property to one value.</summary>
    public static NamedStyle For( string property, string value )
    {
        var suffix = Suffix( value );
        var className = ClassPrefix( property ) + suffix;
        return new( IdPrefix + className, property + ": " + value, null, className, new( StringComparer.Ordinal )
        {
            [ property ] = value
        } );
    }

    /// <summary>
    /// Classes the selected text and saves the class rule. The selected document links the BookProof stylesheet in its own source
    /// first, so its text changes only by the new markup and the returned selection covers the same text.
    /// </summary>
    internal static async Task<SourceStructureResult> ApplyAsync( Book book, CharacterTarget target, string property, string value, CancellationToken ct )
    {
        if ( !book.IsEpub )
        {
            throw new InvalidOperationException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }
        if ( book.GetDocumentSource( target.Path ) != target.Source )
        {
            throw new InvalidOperationException( ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied );
        }

        var style = BookStyles.Validate( For( property, value ) );
        var prefix = ClassPrefix( property );
        var classed = SourceInlineFormatting.ApplyClass( target.Source, target.Anchor, target.Active, style.ClassName, token => token.StartsWith( prefix, StringComparison.Ordinal ), ct );
        var result = Linked( book, target.Path, classed, BookStyles.ManagedStylesheetPath( book ), ct );
        await book.ReplaceDocumentSourceAsync( target.Path, result.Text, ct ).ConfigureAwait( false );
        BookStyles.Save( book, style );
        return result;
    }

    /// <summary>Gives the selected paragraphs the class of one value in place of their earlier class for the property, and saves its rule.</summary>
    internal static void ApplyToParagraphs( Book book, string path, IEnumerable<int> indices, string property, string value )
    {
        if ( !book.IsEpub )
        {
            throw new InvalidOperationException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }

        var style = BookStyles.Validate( For( property, value ) );
        var prefix = ClassPrefix( property );
        var ( document, blocks ) = BookStyles.SelectedBlocks( book, path, indices );
        document.Edit( _ =>
        {
            foreach ( var block in blocks )
            {
                block.ClassList.Remove( [ .. block.ClassList.Where( token => token.StartsWith( prefix, StringComparison.Ordinal ) ) ] );
                block.ClassList.Add( style.ClassName );
            }
        } );
        BookStyles.Save( book, style );
    }

    /// <summary>The source with a link to the stylesheet before its head closes, unless it links it already, and the selection moved past the link.</summary>
    private static SourceStructureResult Linked( Book book, string documentPath, SourceStructureResult source, string stylesheetPath, CancellationToken ct )
    {
        var document = book.FindDocument( documentPath ) ?? throw new InvalidOperationException( ErrorText.SelectAnHTMLXHTMLContentDocument );
        if ( Book.LocalStylesheetPaths( document.Dom, documentPath, ct ).Contains( stylesheetPath, StringComparer.Ordinal ) )
            return source;
        var head = SourceXml.Read( source.Text, ct ).FirstOrDefault( element => element.Local == HtmlTags.Head && element.Namespace == XmlNamespaces.Xhtml && !element.Empty );
        if ( head is null )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.NeedsAnXHTMLHeadForItsStylesheetLink, documentPath ) );
        }

        var name = head.Name[ .. ( head.Name.IndexOf( ':' ) + 1 ) ] + HtmlTags.Link;
        var link = $"<{name} {MarkupAttributes.Rel}=\"{HtmlGrammar.StylesheetRelation}\" {MarkupAttributes.Type}=\"{EpubFormat.Css}\" {MarkupAttributes.Href}=\"{SecurityElement.Escape( SourceNavigation.Relative( documentPath, stylesheetPath ) )}\"/>";
        int Shift( int offset ) => offset >= head.CloseStart ? offset + link.Length : offset;
        return new( source.Text.Insert( head.CloseStart, link ), Shift( source.Anchor ), Shift( source.Active ) );
    }

    private static string ClassPrefix( string property ) => property switch
    {
        CssProperties.FontFamily => FontClassPrefix,
        CssProperties.FontSize => SizeClassPrefix,
        CssProperties.TextAlign => AlignmentClassPrefix,
        _ => throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedValue, property, "" ) )
    };

    /// <summary>A readable class suffix; a value that its slug does not spell exactly adds a short hash of itself.</summary>
    private static string Suffix( string value )
    {
        var slug = SlugSeparators().Replace( value.ToLowerInvariant(), "-" ).Trim( '-' );
        if ( slug.Length > MaximumSlugLength )
        {
            slug = slug[ .. MaximumSlugLength ].TrimEnd( '-' );
        }
        if ( slug == value )
            return slug;
        var hash = Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( value ) ).AsSpan( 0, DistinguishingHashBytes ) );
        return slug.Length == 0 ? hash : slug + "-" + hash;
    }
}
