using System.Globalization;
using PeachBrackets;
using PeachDrawing.PDF;

namespace Vipl.BookProof.Print;

/// <summary>
/// Lays out the print pages of a book revision with the PeachPDF engine and draws the PDF from the same layout. It reads
/// only the immutable snapshot it is given, on a background thread, and never changes the book or its EPUB. The content
/// documents form one flow in reading order, each starting a new page, on the profile's trim with its margins; the
/// book's own CSS styles the text. What cannot be printed as the book states it is a finding of the layout, never
/// dropped without a word. System fonts are embedded where the book names them or a character needs them.
/// </summary>
public sealed class BookPrintService
{
    /// <summary>The application named as the PDF's creator.</summary>
    private const string Creator = "BookProof";

    /// <summary>
    /// Renders the snapshot with the profile. Cancellation is honored between the documents of the flow, between the
    /// layout steps and between pages; the engine's own layout of the flow runs to its end once it has started.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PrintOutput> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        return Task.Run( () => RenderOnWorkerAsync( book, profile, cancellationToken ), cancellationToken );
    }

    private static async Task<PrintOutput> RenderOnWorkerAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken )
    {
        var findings = ImmutableArray.CreateBuilder<PrintFinding>();
        var styles = PrintStyles.Read( profile );
        var output = PrintOutputMetadata.Read( profile, book.Metadata, book.Name );
        var matter = PrintFrontMatter.Read( profile, output );
        var contents = PrintContentsSettings.Read( profile );
        var running = PrintRunningSettings.Read( profile );

        // A running text that names the section of a page needs the entries of the contents even where the output shows none.
        var entries = PrintContents.Read( book, contents with
        {
            PdfOutline = contents.PdfOutline || running.UsesSections
        }, cancellationToken );
        var additions = new PrintFlow.Additions( matter, PrintNotePlacements.Read( profile ), entries, contents );
        var flow = PrintFlow.Build( book, styles, additions, cancellationToken );
        var author = PrintAuthorStyle.Read( flow.Stylesheets, cancellationToken );
        var fonts = PrintFontStyle.Read( profile, author );
        if ( fonts.Scale is { } scale )
        {
            // The scale needs the size of the book's own body text, which only the first reading of its stylesheets gives.
            styles = styles.Rescaling( scale );
            flow = PrintFlow.Build( book, styles, additions, cancellationToken );
        }

        findings.AddRange( flow.Findings );
        var page = PrintPageStyle.Resolve( profile, author, findings );
        var paragraphs = PrintParagraphStyle.Read( profile, author );
        var breaks = PrintBreakStyle.Read( profile, author );
        if ( paragraphs.SpacingModesConflict )
        {
            findings.Add( new( PrintFindingKind.ParagraphSpacingModesConflict, ErrorText.PrintParagraphSpacingModesConflict ) );
        }

        // The text is laid out and hyphenated in the book's own language; a language override names the output only.
        var language = book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value;
        if ( output.LanguageNotValid )
        {
            findings.Add( new( PrintFindingKind.OutputLanguageNotValid, ErrorText.PrintOutputLanguageNotValid ) );
        }

        if ( matter.ReplacementCoverNotUsed )
        {
            findings.Add( new( PrintFindingKind.ReplacementCoverNotUsed, ErrorText.PrintReplacementCoverNotUsed ) );
        }

        if ( breaks.Hyphenates && string.IsNullOrWhiteSpace( language ) )
        {
            findings.Add( new( PrintFindingKind.HyphenationLanguageUnknown, ErrorText.PrintHyphenationNeedsTheBookLanguage ) );
        }

        var options = new HtmlDocumentOptions
        {
            MediaType = MediaType.Print,
            Syntax = DocumentSyntax.Xml,
            RecordTextRuns = true,
            DefaultLanguage = language,
            UserStyleSheet = string.Join( " ", page.Css, fonts.Css, paragraphs.Css, breaks.Css, PrintFlow.Style, PrintFlow.TitlePageStyle, PrintFootnotes.Style, PrintFootnotes.CollectedStyle,
                PrintContentsPages.Style )
        };
        page.Apply( options );

        var context = new BookRenderContext( book, flow.BaseUri, styles, fonts.GenericFonts );
        cancellationToken.ThrowIfCancellationRequested();
        using var document = await HtmlDocument.LoadAsync( flow.Xhtml, context, options ).ConfigureAwait( false );
        cancellationToken.ThrowIfCancellationRequested();
        using ( var measuring = PdfCanvas.CreateMeasuring( context, document.ContentArea ) )
        {
            await document.LayoutAsync( measuring ).ConfigureAwait( false );
        }

        var pages = Pages( document, flow.Anchors, cancellationToken );
        var listed = PrintContentsPages.Locate( document, flow.Contents, flow.ElementOrder );
        var pdfSettings = PrintPdfSettings.Read( profile );
        using var layer = await PrintRunningLayer.LayOutAsync( new( running, page, output, listed, context, fonts.Css, language ), pages.Length, findings ).ConfigureAwait( false );
        var runningPages = layer.Pages;
        pages = [ .. pages.Select( ( laidOut, index ) => laidOut with
        {
            Running = runningPages[ index ]
        } ) ];
        var pdf = await WritePdfAsync( document, context, new( output, pdfSettings, contents.PdfOutline ? listed : [], layer, running.NumbersDifferFromPages ), cancellationToken ).ConfigureAwait( false );
        findings.AddRange( pdfSettings.NotApplied.Select( key => new PrintFinding( PrintFindingKind.PdfSettingNotApplied, ErrorText.Format( ErrorText.PrintPdfSettingNotApplied, key ) ) ) );
        findings.AddRange( EngineFindings( document, context, pages ) );
        findings.AddRange( styles.Findings() );
        findings.AddRange( FontFindings( fonts, context ) );
        return new( new( pages, findings.ToImmutable() )
        {
            Contents = listed
        }, pdf );
    }

    /// <summary>What the font settings ask for that this print could not do: families that are not installed, an unreadable size scale, embedding switched off.</summary>
    private static IEnumerable<PrintFinding> FontFindings( PrintFontStyle fonts, BookRenderContext context )
    {
        foreach ( var family in fonts.StatedFamilies.Where( family => !context.IsFontExists( family ) ) )
        {
            yield return new( PrintFindingKind.FontNotAvailable, ErrorText.Format( ErrorText.PrintFontFamilyNotAvailable, family ) );
        }

        if ( fonts.SizeScaleNotValid )
        {
            yield return new( PrintFindingKind.FontSizeScaleNotValid, ErrorText.Format( ErrorText.PrintFontSizeScaleNotValid, PrintFontScale.Keywords.Length ) );
        }

        if ( fonts.EmbeddingNotAdjustable )
        {
            yield return new( PrintFindingKind.FontEmbeddingNotAdjustable, ErrorText.PrintFontEmbeddingNotAdjustable );
        }
    }

    private static ImmutableArray<PrintPage> Pages( HtmlDocument document, PrintAnchors anchors, CancellationToken cancellationToken )
    {
        var cursor = anchors.Read();
        var pages = ImmutableArray.CreateBuilder<PrintPage>( document.Pages.Count );
        foreach ( var page in document.Pages )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runs = document.GetTextRuns( page.Index )
                .Select( run => new PrintTextRun( run.Text,
                    new( run.Bounds.X, run.Bounds.Y, run.Bounds.Width, run.Bounds.Height ),
                    run.Baseline,
                    cursor.Next( run.ElementId ) ) )
                .ToImmutableArray();
            pages.Add( new( page.Index, page.WidthPoints, page.HeightPoints, runs ) );
        }
        return pages.MoveToImmutable();
    }

    /// <summary>What a PDF is written with: its document information, its PDF settings, the entries of its outline, of which those that lead nowhere are left out, the running matter painted over its pages, and whether each page states its label.</summary>
    private sealed record PdfContent( PrintOutputMetadata Metadata, PrintPdfSettings Settings, ImmutableArray<PrintContentsLine> Outline, PrintRunningLayer Running, bool WritesPageLabels );

    /// <summary>The creation date of a PDF/A file whose book states no publication date: a PDF/A file must state one, and the clock would make every print differ.</summary>
    private static readonly DateTimeOffset UndatedCreation = DateTimeOffset.UnixEpoch;

    private static async Task<ImmutableArray<byte>> WritePdfAsync( HtmlDocument document, BookRenderContext context, PdfContent content, CancellationToken cancellationToken )
    {
        var ( metadata, settings, outline, running, writesPageLabels ) = content;

        var options = new PdfComposerOptions
        {
            Title = metadata.Title,
            Author = Stated( metadata.Author ),
            Subject = Stated( metadata.Description ),
            Keywords = Stated( metadata.Tags ),
            Language = Stated( metadata.Language ),
            Creator = Creator,
            // The same book and profile give the same PDF bytes: no random document ID or font subset tag, no clock time.
            Deterministic = true,
            CompressContentStreams = settings.Compresses
        };
        if ( settings.Format != PrintPdfFormat.Pdf )
        {
            options.Conformance = settings.Format == PrintPdfFormat.PdfA2U ? PdfAConformance.PdfA2U : PdfAConformance.PdfA2B;
            options.CreationDate = DateTimeOffset.TryParse( metadata.PublicationDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published ) ? published : UndatedCreation;
        }

        if ( metadata.Producer.Length > 0 )
        {
            options.Producer = metadata.Producer;
        }

        using var composer = new PdfComposer( context, options );
        foreach ( var page in document.Pages )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = composer.AddPage( page.WidthPoints, page.HeightPoints );
            await document.PaintPageAsync( page.Index, target.Canvas ).ConfigureAwait( false );
            await running.PaintAsync( page.Index, target.Canvas ).ConfigureAwait( false );
            target.Finish();
        }

        // Every page is painted by now, which is when the engine knows where each link and its destination are.
        foreach ( var page in settings.WritesLinks ? document.Pages : [] )
        {
            document.PaintLinks( page.Index, composer.Pages[ page.Index ].Canvas );
        }

        if ( writesPageLabels )
        {
            // Each page states its own label, so a viewer shows the numbers the profile gives rather than the positions of the pages.
            composer.AddPageLabels( running.Pages.Select( ( page, index ) => new PdfPageLabelRange( index, PdfPageLabelStyle.None, page.Label ) ) );
        }

        composer.AddBookmarks( outline
            .Where( entry => entry.PageIndex is not null )
            .Select( entry => new PdfBookmark( entry.Level, entry.Label, true )
            {
                PageIndex = entry.PageIndex,
                TopPoints = entry.TopPoints
            } ) );

        using var output = new MemoryStream();
        await composer.SaveAsync( output, cancellationToken ).ConfigureAwait( false );
        return [ .. output.ToArray() ];

        static string? Stated( string field ) => field.Length > 0 ? field : null;
    }

    /// <summary>What the engine reports after painting: characters without a glyph, resources it could not load, images it could not draw and clipped text.</summary>
    private static IEnumerable<PrintFinding> EngineFindings( HtmlDocument document, BookRenderContext context, ImmutableArray<PrintPage> pages )
    {
        foreach ( var codePoint in context.MissingCodePoints )
        {
            var character = char.ConvertFromUtf32( codePoint );
            var where = pages.SelectMany( page => page.TextRuns.Select( run => ( page.Index, run ) ) ).FirstOrDefault( line => line.run.Text.Contains( character, StringComparison.Ordinal ) );
            yield return new( PrintFindingKind.MissingGlyph,
                ErrorText.Format( ErrorText.NoFontHasAGlyphForACharacter, character, codePoint.ToString( "X4", CultureInfo.InvariantCulture ) ),
                where.run?.Source?.Path,
                where.run is null ? null : where.Index );
        }
        foreach ( var address in context.UnavailableResources )
        {
            yield return new( PrintFindingKind.UnavailableResource, ErrorText.Format( ErrorText.ThePrintLayoutCannotLoadAResource, address ) );
        }
        foreach ( var failure in document.ImageLoadFailures )
        {
            yield return new( PrintFindingKind.ImageNotDrawn, ErrorText.Format( ErrorText.ThePrintLayoutCannotDrawAnImage, BookRenderContext.Describe( failure.Url ) ) );
        }
        foreach ( var clipped in document.ClippedText )
        {
            yield return new( PrintFindingKind.ClippedText, ErrorText.Format( ErrorText.ThePrintLayoutClipsText, clipped.Text ) );
        }
    }
}
