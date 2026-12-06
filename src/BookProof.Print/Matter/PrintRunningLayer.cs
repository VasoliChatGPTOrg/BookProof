using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.PDF;

namespace Vipl.BookProof.Print;

/// <summary>
/// The running matter of one print (#459): what every page carries, and the laid-out layer that paints the headers and
/// footers over the pages of the book. A header or footer that has no room in its margin is left out and reported
/// rather than printed over the text.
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

    /// <summary>What the layer is made from: the settings, the page geometry, the output's title and author, where the contents landed, and what lays text out.</summary>
    internal sealed record Source( PrintRunningSettings Settings, PrintPageStyle Page, PrintOutputMetadata Metadata, ImmutableArray<PrintContentsLine> Contents, BookRenderContext Context,
        string FontCss, string? Language );

    internal static async Task<PrintRunningLayer> LayOutAsync( Source source, int pageCount, ImmutableArray<PrintFinding>.Builder findings )
    {
        var settings = source.Settings;
        findings.AddRange( PrintRunningMatter.UnknownTokens( settings.HeaderTemplate + settings.FooterTemplate )
            .Select( token => new PrintFinding( PrintFindingKind.RunningTokenUnknown, ErrorText.Format( ErrorText.PrintRunningTokenUnknown, token ) ) ) );
        if ( settings.PageMapNotApplied )
        {
            findings.Add( new( PrintFindingKind.PageMapNotApplied, ErrorText.PrintPageMapNotApplied ) );
        }

        var headerFits = settings.HeaderTemplate.Length == 0 || PrintRunningOverlay.Fits( source.Page, settings.HeaderOffsetPoints, true );
        var footerFits = settings.FooterTemplate.Length == 0 || PrintRunningOverlay.Fits( source.Page, settings.FooterOffsetPoints, false );
        settings = settings with
        {
            HeaderTemplate = headerFits ? settings.HeaderTemplate : "",
            FooterTemplate = footerFits ? settings.FooterTemplate : ""
        };
        var pages = PrintRunningMatter.Pages( settings, source.Metadata.Title, source.Metadata.Author, Sections( source.Contents, pageCount ), pageCount );
        // The layer holds only the pages that carry something: the engine gives a page without content no sheet of its own.
        int[] carrying = [ .. Enumerable.Range( 0, pageCount ).Where( index => pages[ index ].Header.Length > 0 || pages[ index ].Footer.Length > 0 ) ];
        var layer = carrying.Length > 0 ? await LayerAsync( pages, carrying, source with
        {
            Settings = settings
        } ).ConfigureAwait( false ) : null;
        var sheetsMatch = layer is null || layer.Pages.Count == carrying.Length;
        if ( !headerFits || !footerFits || !sheetsMatch || ( layer is not null && Overflows( layer, carrying, source.Page ) ) )
        {
            findings.Add( new( PrintFindingKind.RunningTextDoesNotFit, ErrorText.PrintRunningTextDoesNotFit ) );
        }

        // A layer whose sheets are not the pages it was made for cannot be told which page each belongs to; nothing of it is painted.
        return new( pages, layer, sheetsMatch ? carrying.Index().ToDictionary( item => item.Item, item => item.Index ) : [] );
    }

    /// <summary>Paints the header and footer of a page over what its canvas already holds.</summary>
    internal async Task PaintAsync( int pageIndex, Canvas canvas )
    {
        if ( _layer is not null && _layerPages.TryGetValue( pageIndex, out var layerPage ) )
        {
            await _layer.PaintPageAsync( layerPage, canvas ).ConfigureAwait( false );
        }
    }

    public void Dispose() => _layer?.Dispose();

    /// <summary>The section of every page: the label of the last entry of the first level that starts on the page or before it.</summary>
    private static string[] Sections( ImmutableArray<PrintContentsLine> contents, int pageCount )
    {
        var sections = new string[ pageCount ];
        Array.Fill( sections, "" );
        foreach ( var entry in contents.Where( entry => entry is { Level: 1, PageIndex: not null } ).OrderBy( entry => entry.PageIndex ) )
        {
            Array.Fill( sections, entry.Label, entry.PageIndex!.Value, pageCount - entry.PageIndex.Value );
        }

        return sections;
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
        var layer = await HtmlDocument.LoadAsync( PrintRunningOverlay.Xhtml( pages, carrying, source.Page, source.Settings, source.Language ), source.Context, options ).ConfigureAwait( false );
        using var measuring = PdfCanvas.CreateMeasuring( source.Context, layer.ContentArea );
        await layer.LayoutAsync( measuring ).ConfigureAwait( false );
        return layer;
    }
}
