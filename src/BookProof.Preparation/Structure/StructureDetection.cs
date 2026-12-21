using System.Xml;
using System.Xml.XPath;

namespace Vipl.BookProof.Preparation;

/// <summary>How many elements an expression selected in one document; <see cref="Truncated"/> when it had more than were kept.</summary>
public sealed record StructureDocumentCount( string Path, int Count, bool Truncated );

/// <summary>
/// What one expression selects in a book: its matches in reading order, the count of each document it searched and
/// the documents it could not read. <see cref="LimitReached"/> says that a document or the book had more matches than a
/// limit keeps; once the book limit is reached, the documents after it are not searched or counted.
/// </summary>
public sealed record StructurePreview( StructureXPath Selector,
    ImmutableArray<StructureMatch> Matches,
    ImmutableArray<StructureDocumentCount> Documents,
    ImmutableArray<StructureDocumentProblem> Unreadable,
    bool LimitReached )
{
    public int Total => Matches.Length;
}

/// <summary>
/// XPath structure detection over the spine content documents of a book. It reads a captured copy of their sources, so
/// it can run away from the thread that owns the book, and it never changes the book, its drafts or its table of
/// contents. Evaluation is bounded: an expression has at most <see cref="StructureXPath.MaximumLength"/> characters,
/// one document gives at most <see cref="MaximumMatchesPerDocument"/> matches and the book at most
/// <see cref="MaximumMatches"/>, and cancellation is honoured before each document and between matches.
/// </summary>
public static class StructureDetection
{
    /// <summary>The most matches one expression keeps from one document.</summary>
    public const int MaximumMatchesPerDocument = 5_000;

    /// <summary>The most matches one expression keeps from the whole book.</summary>
    public const int MaximumMatches = 20_000;

    private const string SvgPrefix = "svg";

    /// <summary>An SVG image element with a reference: <c>xlink:href</c> as EPUB 2 writes it, or SVG 2's plain <c>href</c>.</summary>
    private const string SvgImageWithReference = $"{SvgPrefix}:{HtmlTags.SvgImage}[@xlink:{MarkupAttributes.Href} or @{MarkupAttributes.Href}]";

    /// <summary>
    /// The image <c>removeFirstImage</c> leaves out: as in calibre, the first <c>img</c> with a source in reading order, or
    /// the outermost <c>svg</c> that draws an image, which is how an EPUB cover page commonly shows its cover (#453, #690).
    /// The whole <c>svg</c> goes, so the output keeps no empty viewport where the cover was.
    /// </summary>
    private static readonly StructureXPath FirstImage = StructureXPath.Parse( $"//{StructureXPath.ElementPrefix}:{HtmlTags.Image}[@{MarkupAttributes.Src}]"
        + $" | //{SvgPrefix}:{HtmlTags.Svg}[not(ancestor::{SvgPrefix}:{HtmlTags.Svg})][.//{SvgImageWithReference}]" );

    /// <summary>The first referenced image inside a selected <c>svg</c>.</summary>
    private static readonly StructureXPath SvgImage = StructureXPath.Parse( $"descendant::{SvgImageWithReference}" );

    /// <summary>The spine documents of <paramref name="book"/> in reading order, captured as text on the thread that owns the book.</summary>
    public static ImmutableArray<StructureSource> Capture( Book book )
    {
        ArgumentNullException.ThrowIfNull( book );
        return [ .. book.Documents.Select( document => new StructureSource( document.Path, document.Serialize() ) ) ];
    }

    /// <summary>The elements <paramref name="expression"/> selects in <paramref name="sources"/>, document by document in their order.</summary>
    /// <exception cref="InvalidDataException">The expression is refused; the message names it.</exception>
    public static StructurePreview Preview( IEnumerable<StructureSource> sources, string expression, CancellationToken ct = default )
    {
        var selector = StructureXPath.Parse( expression );
        if ( selector.IsOff )
            return new( selector, [], [], [], false );

        var budget = new MatchBudget( selector );
        var matches = ImmutableArray.CreateBuilder<StructureMatch>();
        var counts = ImmutableArray.CreateBuilder<StructureDocumentCount>();
        var unreadable = new List<StructureDocumentProblem>();
        foreach ( var source in sources )
        {
            ct.ThrowIfCancellationRequested();
            if ( budget.Exhausted )
                break;
            if ( StructureDocument.Read( source, unreadable ) is not { } document )
                continue;

            var ( elements, truncated ) = budget.Select( document, ct );
            matches.AddRange( elements.Select( document.Describe ) );
            counts.Add( new( document.Path, elements.Count, truncated ) );
        }

        return new( selector, matches.ToImmutable(), counts.ToImmutable(), [ .. unreadable ], budget.LimitReached );
    }

    /// <summary>
    /// The structure the print output applies to <paramref name="sources"/> under <paramref name="options"/>. Unlike a
    /// preview, detection refuses a chapter or break expression that reaches a limit, because output needs every mark.
    /// </summary>
    /// <exception cref="InvalidDataException">An expression is refused or reaches a limit; the message names it.</exception>
    public static OutputStructure Detect( IEnumerable<StructureSource> sources, StructureDetectionOptions options, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( options );
        var chapters = new MatchBudget( StructureXPath.Parse( options.ChapterXpath ) );
        var breaks = new MatchBudget( StructureXPath.Parse( options.BreakXpath ) );
        var start = StructureXPath.Parse( options.StartXpath );
        if ( chapters.Selector.IsOff && breaks.Selector.IsOff && start.IsOff && !options.RemoveFirstImage )
            return new( [], null, null, [] );

        var marks = ImmutableArray.CreateBuilder<OutputMark>();
        var unreadable = new List<StructureDocumentProblem>();
        StructureMatch? startMatch = null;
        OutputImageRemoval? removedImage = null;
        foreach ( var source in sources )
        {
            ct.ThrowIfCancellationRequested();
            if ( StructureDocument.Read( source, unreadable ) is not { } document )
                continue;

            marks.AddRange( Marks( document, chapters.SelectAll( document, ct ), breaks.SelectAll( document, ct ), options.ChapterMark ) );
            if ( startMatch is null && !start.IsOff && start.SelectFirst( document.Root ) is { } first )
            {
                startMatch = document.Describe( first );
            }

            if ( options.RemoveFirstImage && removedImage is null && FirstImage.SelectFirst( document.Root ) is { } image )
            {
                removedImage = new( document.Describe( image ), ImageSource( image ) );
            }
        }

        return new( marks.ToImmutable(), startMatch, removedImage, [ .. unreadable ] );
    }

    /// <summary>The reference of a removed image as written: an <c>img</c> source, or the first image an <c>svg</c> draws.</summary>
    private static string ImageSource( XPathNavigator image )
    {
        if ( image.NamespaceURI != XmlNamespaces.Svg )
            return image.GetAttribute( MarkupAttributes.Src, "" );

        var drawn = SvgImage.SelectFirst( image )!;
        var linked = drawn.GetAttribute( MarkupAttributes.Href, XmlNamespaces.Xlink );
        return linked.Length > 0 ? linked : drawn.GetAttribute( MarkupAttributes.Href, "" );
    }

    /// <summary>The chapter starts and break elements of one document merged in document order, an element in both once.</summary>
    private static IEnumerable<OutputMark> Marks( StructureDocument document, List<XPathNavigator> chapters, List<XPathNavigator> breaks, ChapterMark mark )
    {
        var chapter = 0;
        var pageBreak = 0;
        while ( chapter < chapters.Count || pageBreak < breaks.Count )
        {
            var order = chapter == chapters.Count ? XmlNodeOrder.After
                : pageBreak == breaks.Count ? XmlNodeOrder.Before
                : chapters[ chapter ].ComparePosition( breaks[ pageBreak ] );
            var isChapter = order != XmlNodeOrder.After;
            var isBreak = order != XmlNodeOrder.Before;
            yield return OutputMark.Of( document.Describe( isChapter ? chapters[ chapter ] : breaks[ pageBreak ] ), isChapter, isBreak, mark );
            chapter += isChapter ? 1 : 0;
            pageBreak += isBreak ? 1 : 0;
        }
    }

    /// <summary>The matches one expression has kept so far: the count an evaluation carries from document to document.</summary>
    private sealed class MatchBudget( StructureXPath selector )
    {
        private int _kept;

        internal StructureXPath Selector => selector;

        /// <summary>Whether a document or the book had more matches than were kept.</summary>
        internal bool LimitReached { get; private set; }

        /// <summary>Whether the book limit stops the evaluation before the next document.</summary>
        internal bool Exhausted { get; private set; }

        /// <summary>The selected elements of <paramref name="document"/> in document order, as many as the limits keep.</summary>
        internal ( List<XPathNavigator> Elements, bool Truncated ) Select( StructureDocument document, CancellationToken ct )
        {
            List<XPathNavigator> elements = [];
            if ( selector.IsOff )
                return ( elements, false );

            var truncated = false;
            foreach ( var element in selector.SelectElements( document.Root ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( elements.Count == MaximumMatchesPerDocument || _kept == MaximumMatches )
                {
                    truncated = LimitReached = true;
                    Exhausted = _kept == MaximumMatches;
                    break;
                }

                elements.Add( element.Clone() );
                _kept ++;
            }

            elements.Sort( DocumentOrder );
            return ( elements, truncated );
        }

        /// <summary>Every selected element of <paramref name="document"/>, refusing the expression when a limit would drop one.</summary>
        internal List<XPathNavigator> SelectAll( StructureDocument document, CancellationToken ct )
        {
            var ( elements, truncated ) = Select( document, ct );
            return truncated
                ? throw new InvalidDataException( ErrorText.Format( PreparationText.XPathMatchLimitReached, selector.Expression, MaximumMatchesPerDocument, MaximumMatches ) )
                : elements;
        }

        private static int DocumentOrder( XPathNavigator first, XPathNavigator second ) => first.ComparePosition( second ) switch
        {
            XmlNodeOrder.Before => - 1,
            XmlNodeOrder.After => 1,
            _ => 0
        };
    }
}
