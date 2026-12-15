using AngleSharp.Dom;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The profile's CSS settings as one print layout applies them (#450): which style attributes the flow keeps, the
/// stylesheets without the filtered declarations, and the print-only CSS that comes after the book's own. It changes
/// only the copies the layout reads; what it leaves out or cannot do is a finding of the layout.
/// </summary>
internal sealed class PrintStyles( PrintStylePolicy policy, PrintExtraCss printOnly, bool decomposesLigatures )
{
    private const string UnicodeLigaturesKey = "keepLigatures";

    private readonly SortedDictionary<string, int> _notExpanded = new( StringComparer.Ordinal );

    internal static PrintStyles Read( PrintProfile profile ) =>
        new( PrintStylePolicy.Read( profile ), PrintExtraCss.Read( profile ), !PrintProfiles.Value( profile, UnicodeLigaturesKey ).Flag );

    /// <summary>These styles with the book's absolute font sizes following the profile's base size (#447); what they count starts again.</summary>
    internal PrintStyles Rescaling( PrintFontScale scale ) => new( policy.WithFontScale( scale ), printOnly, decomposesLigatures );

    /// <summary>
    /// Prints the letters of Unicode ligature characters where the profile does not keep them (#447). Only the copy the
    /// flow is built from changes; the book keeps its characters.
    /// </summary>
    internal void ApplyToText( IDocument document )
    {
        if ( !decomposesLigatures || document.Body is not { } body )
            return;
        foreach ( var text in body.Descendants<IText>() )
        {
            var letters = PrintFontStyle.DecomposeLigatures( text.Data );
            if ( letters.Length != text.Data.Length )
            {
                text.Data = letters;
            }
        }
    }

    /// <summary>The print-only CSS that may be used, which applies after every stylesheet of the book.</summary>
    internal string PrintOnlyCss => printOnly.Css;

    /// <summary>Whether a stylesheet of the book is read differently from how the book holds it.</summary>
    private bool ChangesStylesheets => policy.ChangesDeclarations;

    /// <summary>Drops or filters the style attributes of a document the flow is built from.</summary>
    internal void ApplyToStyleAttributes( IDocument document, string path )
    {
        foreach ( var element in document.QuerySelectorAll( "[" + MarkupAttributes.Style + "]" ) )
        {
            if ( policy.InlineStyle( element.GetAttribute( MarkupAttributes.Style )! ) is not { } kept )
            {
                element.RemoveAttribute( MarkupAttributes.Style );
                continue;
            }

            Count( kept, path );
            if ( kept.Changed )
            {
                element.SetAttribute( MarkupAttributes.Style, kept.Text );
            }
        }
    }

    /// <summary>A stylesheet as the print uses it.</summary>
    /// <param name="css">The stylesheet's text as the book holds it.</param>
    /// <param name="origin">The book path of the stylesheet, or of the document whose style element holds it.</param>
    internal string Stylesheet( string css, string origin )
    {
        var filtered = policy.Stylesheet( css );
        Count( filtered, origin );
        return filtered.Text;
    }

    /// <summary>The bytes of a stylesheet resource as the print uses it; bytes that do not decode are served as they are.</summary>
    internal ImmutableArray<byte> Stylesheet( ImmutableArray<byte> bytes, string path )
    {
        if ( !ChangesStylesheets )
            return bytes;
        try
        {
            return [ .. Encoding.UTF8.GetBytes( Stylesheet( Book.Decode( bytes ), path ) ) ];
        }
        catch ( DecoderFallbackException )
        {
            return bytes;
        }
    }

    /// <summary>What the CSS settings could not do as stated: ignored property names, unused print-only CSS and shorthands kept as written.</summary>
    internal IEnumerable<PrintFinding> Findings()
    {
        foreach ( var message in policy.UnusablePropertyMessages )
        {
            yield return new( PrintFindingKind.StyleFilterNameIgnored, message );
        }

        foreach ( var problem in printOnly.Problems )
        {
            yield return new( PrintFindingKind.PrintOnlyCssNotUsed, problem.Message );
        }

        foreach ( var ( origin, count ) in _notExpanded )
        {
            yield return new( PrintFindingKind.ShorthandNotExpanded, ErrorText.Format( PrintText.PrintShorthandsNotExpanded, count, origin ), origin );
        }
    }

    private void Count( PrintStyleText text, string origin )
    {
        if ( text.NotExpanded > 0 )
        {
            // The engine may ask for one stylesheet more than once; the count of a source is what one reading of it finds.
            _notExpanded[ origin ] = Math.Max( _notExpanded.GetValueOrDefault( origin ), text.NotExpanded );
        }
    }
}
