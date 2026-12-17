using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The running matter of one print (#459, #590): what every page carries, and the laid-out layer that paints the headers
/// and footers over the pages of the book. A header or footer that has no room in its margin is left out and reported
/// rather than printed over the text. Each page is described to the running matter by its section from the contents of
/// the output, whether the engine left it blank and the source page from the book's page-break markers.
/// </summary>
internal sealed class PrintRunningLayer : IDisposable
{
    /// <summary>How far a line may reach beyond the text area before it counts as not fitting, in points: the rounding of the layout.</summary>
    private const double WidthTolerancePoints = 0.5;

    private readonly HtmlDocument? _layer;

    /// <summary>The page of the layer that holds the running text of a page of the book, by the physical position of that page.</summary>
    private readonly Dictionary<int, int> _layerPages;

    private PrintRunningLayer( ImmutableArray<PrintRunningPage> pages, HtmlDocument? layer, Dictionary<int, int> layerPages )
    {
        Pages = pages;
        _layer = layer;
        _layerPages = layerPages;
    }

    /// <summary>What every page of the book's layout carries, by physical position.</summary>
    internal ImmutableArray<PrintRunningPage> Pages { get; }

    /// <summary>
    /// What the layer is made from: the settings, the page geometry, the output's title and author, where the contents
    /// landed, and what lays text out; the pages the engine left blank and where the book's page-break markers landed.
    /// </summary>
    internal sealed record Source( PrintRunningSettings Settings, PrintPageStyle Page, PrintOutputMetadata Metadata, ImmutableArray<PrintContentsLine> Contents, BookRenderContext Context,
        string FontCss, string? Language )
    {
        public IReadOnlySet<int> BlankPages { get; init; } = new HashSet<int>();

        /// <summary>Whether the first page is a cover page, which carries no running text (#689).</summary>
        public bool OpensWithCover { get; init; }

        public ImmutableArray<PrintContentsLine> PageBreaks { get; init; } = [];
    }

    internal static async Task<PrintRunningLayer> LayOutAsync( Source source, int pageCount, ImmutableArray<PrintFinding>.Builder findings )
    {
        var settings = source.Settings;
        findings.AddRange( PrintRunningMatter.UnknownTokens( string.Concat( settings.Templates ) )
            .Select( token => new PrintFinding( PrintFindingKind.RunningTokenUnknown, ErrorText.Format( PrintText.PrintRunningTokenUnknown, token ) ) ) );
        findings.AddRange( settings.PageMap.Problems.Select( problem => new PrintFinding( PrintFindingKind.PageMapNotValid, problem ) ) );

        var headerFits = !States( true ) || PrintRunningOverlay.Fits( source.Page, settings.HeaderOffsetPoints, true );
        var footerFits = !States( false ) || PrintRunningOverlay.Fits( source.Page, settings.FooterOffsetPoints, false );
        settings = settings with
        {
            HeaderTemplate = headerFits ? settings.HeaderTemplate : "",
            FooterTemplate = footerFits ? settings.FooterTemplate : "",
            PageMap = settings.PageMap with
            {
                Variants = [ .. settings.PageMap.Variants.Where( variant => variant.Header ? headerFits : footerFits ) ]
            }
        };
        var pages = PrintRunningMatter.Pages( settings, source.Metadata.Title, source.Metadata.Author, Facts( source, pageCount ) );
        // The layer holds only the pages that carry something: the engine gives a page without content no sheet of its own.
        int[] carrying = [ .. Enumerable.Range( 0, pageCount ).Where( index => pages[ index ].Header.Length > 0 || pages[ index ].Footer.Length > 0 ) ];
        var layer = carrying.Length > 0 ? await LayerAsync( pages, carrying, source with
        {
            Settings = settings
        } ) : null;
        var sheetsMatch = layer is null || layer.Pages.Count == carrying.Length;
        if ( !headerFits || !footerFits || !sheetsMatch || ( layer is not null && Overflows( layer, carrying, source.Page ) ) )
        {
            findings.Add( new( PrintFindingKind.RunningTextDoesNotFit, PrintText.PrintRunningTextDoesNotFit ) );
        }

        // A layer whose sheets are not the pages it was made for cannot be told which page each belongs to; nothing of it is painted.
        return new( pages, layer, sheetsMatch ? carrying.Index().ToDictionary( item => item.Item, item => item.Index ) : [] );

        bool States( bool header ) => ( header ? settings.HeaderTemplate : settings.FooterTemplate ).Length > 0
            || settings.PageMap.Variants.Any( variant => variant.Header == header && variant.Template.Length > 0 );
    }

    /// <summary>
    /// The pages without a line of text: those the engine leaves blank before a section that starts on a right-hand or
    /// left-hand page (#453), and those that hold only pictures, which take no running text either. The engine does not
    /// say which of its pages it reserved as blank, so the two are not told apart.
    /// </summary>
    internal static IReadOnlySet<int> BlankPageIndexes( ImmutableArray<PrintPage> pages ) => pages.Where( page => page.TextRuns.IsEmpty ).Select( page => page.Index ).ToHashSet();

    /// <summary>Paints the header and footer of a page over what its canvas already holds.</summary>
    internal async Task PaintAsync( int pageIndex, Canvas canvas )
    {
        if ( _layer is not null && _layerPages.TryGetValue( pageIndex, out var layerPage ) )
        {
            await _layer.PaintPageAsync( layerPage, canvas );
        }
    }

    public void Dispose() => _layer?.Dispose();

    /// <summary>
    /// What the layout says about every page. Its section is the last entry of the first level that starts on the page or
    /// before it, numbered by the entries before it; its source page is the last page-break marker that landed on the page
    /// or before it, as its section is. The first page is the cover where the flow opens with one.
    /// </summary>
    private static PrintRunningPageFacts[] Facts( Source source, int pageCount )
    {
        PrintContentsLine[] sections = [ .. source.Contents.Where( entry => entry is { Level: 1, PageIndex: not null } ).OrderBy( entry => entry.PageIndex ) ];
        PrintContentsLine[] breaks = [ .. source.PageBreaks.Where( marker => marker.PageIndex is not null ).OrderBy( marker => marker.PageIndex ) ];
        return [ .. Enumerable.Range( 0, pageCount ).Select( index =>
        {
            var number = sections.Count( entry => entry.PageIndex <= index );
            return new PrintRunningPageFacts( number > 0 ? sections[ number - 1 ].Label : "",
                number,
                sections.Any( entry => entry.PageIndex == index ),
                source.BlankPages.Contains( index ),
                breaks.LastOrDefault( marker => marker.PageIndex <= index )?.Label ?? "",
                index == 0 && source.OpensWithCover );
        } ) ];
    }

    /// <summary>Whether a line of the layer reaches beyond the text area of its page, where it is cut off.</summary>
    private static bool Overflows( HtmlDocument layer, int[] carrying, PrintPageStyle page ) => layer.Pages.Where( sheet => sheet.Index < carrying.Length ).Any( sheet =>
    {
        // The engine numbers pages from one, and its odd pages are the right-hand ones.
        var margins = carrying[ sheet.Index ] % 2 == 0 ? page.OddPage : page.EvenPage;
        var left = PrintPageStyle.Points( margins.Left ) - WidthTolerancePoints;
        var right = page.WidthPoints - PrintPageStyle.Points( margins.Right ) + WidthTolerancePoints;
        return layer.GetTextRuns( sheet.Index ).Any( run => run.Bounds.X < left || run.Bounds.X + run.Bounds.Width > right );
    } );

    private static async Task<HtmlDocument> LayerAsync( ImmutableArray<PrintRunningPage> pages, int[] carrying, Source source )
    {
        var options = new HtmlDocumentOptions
        {
            MediaType = MediaType.Print,
            Syntax = DocumentSyntax.Xml,
            RecordTextRuns = true,
            DefaultLanguage = source.Language,
            UserStyleSheet = PrintRunningOverlay.Style( source.Page ) + " " + source.FontCss,
            PageWidthPoints = source.Page.WidthPoints,
            PageHeightPoints = source.Page.HeightPoints,
            MarginTopPoints = 0,
            MarginRightPoints = 0,
            MarginBottomPoints = 0,
            MarginLeftPoints = 0
        };
        var layer = await HtmlDocument.LoadAsync( PrintRunningOverlay.Xhtml( pages, carrying, source.Page, source.Settings, source.Language ), source.Context, options );
        using var measuring = PdfCanvas.CreateMeasuring( source.Context, layer.ContentArea );
        await layer.LayoutAsync( measuring );
        return layer;
    }
}
