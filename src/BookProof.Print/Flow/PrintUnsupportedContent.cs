using AngleSharp.Dom;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// What a content document holds that the engine leaves out or sets as something else (#417): embedded pages and canvases, media
/// without anything to print in its place, lists of choices that show several at once, <c>epub:switch</c>, whose cases all print, and the MathML the engine does not lay out.
/// </summary>
internal static class PrintUnsupportedContent
{
    private const string Canvas = "canvas", Video = "video", Audio = "audio", EpubSwitch = "epub:switch";
    private const string Input = "input", Select = "select", Multiple = "multiple", Size = "size", UnreadOptions = "optgroup, option[label]";
    private const string Math = "math", Annotation = "annotation", AnnotationXml = "annotation-xml", FormulaIdPrefix = "bookproof-formula-";

    /// <summary>The elements of a formula the engine sets as they are, and those that only align or describe others.</summary>
    private static readonly FrozenSet<string> SupportedMath = FrozenSet.Create( StringComparer.Ordinal,
        Math,
        "mrow",
        "mi",
        "mn",
        "mo",
        "mtext",
        "ms",
        "mspace",
        "mstyle",
        "merror",
        "mpadded",
        "mphantom",
        "maction",
        "semantics",
        "mfrac",
        "msqrt",
        "mroot",
        "msub",
        "msup",
        "msubsup",
        "munder",
        "mover",
        "munderover",
        "mmultiscripts",
        "mprescripts",
        "none",
        "mtable",
        "mtr",
        PrintFormulaMarkup.Fenced,
        PrintFormulaMarkup.LabeledRow,
        "mtd",
        "maligngroup",
        "malignmark" );

    /// <summary>One finding for each kind of element the engine cannot set in the document, with how often the document has it.</summary>
    internal static IEnumerable<PrintFinding> Findings( IDocument document, string path ) => Elements( document )
        .CountBy( name => name, StringComparer.Ordinal )
        .Select( element => new PrintFinding( PrintFindingKind.ContentNotSupported,
            ErrorText.Format( PrintText.PrintContentNotSupported, element.Key, path, element.Value ),
            path ) );

    /// <summary>
    /// The formulas of the flow, each by the ID the layout knows it by and with the book path of its document. The HTML reader gives the
    /// root of a formula no place in the source, so it has no ID of the flow until it is named here.
    /// </summary>
    internal static ImmutableArray<PrintFormula> Formulas( IDocument flow, PrintIds ids )
    {
        var formulas = ImmutableArray.CreateBuilder<PrintFormula>();
        foreach ( var document in flow.QuerySelectorAll( PrintFlow.BookDocuments ) )
        {
            foreach ( var formula in document.Descendants<IElement>().Where( element => element.LocalName == Math ) )
            {
                if ( string.IsNullOrEmpty( formula.Id ) )
                {
                    formula.Id = ids.Next( FormulaIdPrefix );
                }

                formulas.Add( new( formula.Id, document.GetAttribute( PrintFlow.DocumentPathAttribute )! ) );
            }
        }

        return formulas.ToImmutable();
    }

    private static IEnumerable<string> Elements( IDocument document )
    {
        foreach ( var element in document.Body?.Descendants<IElement>() ?? [] )
        {
            if ( element.NamespaceUri != XmlNamespaces.MathMl && LeavesOut( element ) )
            {
                yield return element.LocalName;
            }
            else if ( element is { NamespaceUri: XmlNamespaces.MathMl, LocalName: Math } )
            {
                foreach ( var name in UnsupportedMath( element ) )
                {
                    yield return name;
                }
            }
        }
    }

    private static bool LeavesOut( IElement element ) => element.LocalName switch
    {
        HtmlTags.Iframe or Canvas or EpubSwitch => true,
        HtmlTags.Object or HtmlTags.Embed => !HasFallback( element ) && !IsPicture( element ),
        Input => string.Equals( element.GetAttribute( MarkupAttributes.Type ), HtmlTags.SvgImage, StringComparison.OrdinalIgnoreCase ),
        Select => element.HasAttribute( Multiple ) || ( int.TryParse( element.GetAttribute( Size ), out var rows ) && rows > 1 ) || element.QuerySelector( UnreadOptions ) is not null,
        Video => !element.HasAttribute( MarkupAttributes.Poster ) && !HasFallback( element ),
        Audio => !HasFallback( element ),
        _ => false
    };

    /// <summary>Whether an embedded object is a picture, which the engine draws, by the type it states or the name of its file.</summary>
    private static bool IsPicture( IElement embedded )
    {
        const string picture = "image/", data = "data:";
        var address = embedded.GetAttribute( MarkupAttributes.Data ) ?? embedded.GetAttribute( MarkupAttributes.Src ) ?? "";
        return ( embedded.GetAttribute( MarkupAttributes.Type ) ?? "" ).StartsWith( picture, StringComparison.OrdinalIgnoreCase )
            || address.StartsWith( data + picture, StringComparison.OrdinalIgnoreCase )
            || EpubFormat.MediaTypeFor( Path.GetExtension( address ).ToLowerInvariant() ).StartsWith( picture, StringComparison.Ordinal );
    }

    /// <summary>Whether media holds text or a picture, which the engine prints in its place.</summary>
    private static bool HasFallback( IElement media ) => !string.IsNullOrWhiteSpace( media.TextContent ) || media.QuerySelector( HtmlTags.Image ) is not null;

    /// <summary>The outermost elements of a formula the engine does not lay out. Annotations describe the formula and are not part of what it shows.</summary>
    private static IEnumerable<string> UnsupportedMath( IElement parent ) => parent.Children
        .Where( child => child is { NamespaceUri: XmlNamespaces.MathMl, LocalName: not ( Annotation or AnnotationXml ) } )
        .SelectMany( child => SupportedMath.Contains( child.LocalName ) ? UnsupportedMath( child ) : [ child.LocalName ] );
}

/// <summary>A formula of the flow: its ID there and the book path of its document.</summary>
internal readonly record struct PrintFormula( string ElementId, string DocumentPath );
