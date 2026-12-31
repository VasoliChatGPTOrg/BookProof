using System.Globalization;
using PeachBrackets;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.Print.Pdf;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// Lays out the print pages of a book revision with the PeachPDF engine and draws the PDF from the same layout. It reads
/// only the immutable snapshot it is given, on a background thread, and never changes the book or its EPUB. The content
/// documents form one flow in reading order, each starting a new page, on the profile's trim with its margins; the
/// book's own CSS styles the text. What cannot be printed as the book states it is a finding of the layout, never
/// dropped without a word. System fonts are embedded where the book names them or a character needs them.
/// </summary>
public static class BookPrintService
{
    /// <summary>The engine resamples an image to the size it is drawn at in CSS pixels, 96 to the inch, times its multiplier (#596).</summary>
    private const double EngineImagePixelsPerInch = 96;

    /// <summary>
    /// Renders the snapshot with the profile. Cancellation is honored between the documents of the flow, between the
    /// layout steps and between pages; the engine's own layout of the flow runs to its end once it has started.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PrintOutput> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken = default ) =>
        RenderAsync( book, profile, [], cancellationToken );

    /// <summary>Renders the snapshot with the profile and the fonts a host bundles for a platform without installed fonts (#567).</summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PrintOutput> RenderAsync( BookSnapshot book, PrintProfile profile, ImmutableArray<PrintBundledFont> bundledFonts, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        return Task.Run( () => RenderOnWorkerAsync( book, profile, bundledFonts.IsDefault ? [] : bundledFonts, cancellationToken ), cancellationToken );
    }

    /// <summary>
    /// The output copy with the profile's rules, normalizations and heuristics applied (#444, #690); proposals left for the review and steps
    /// that could not run are findings, so nothing is skipped silently.
    /// </summary>
    private static async Task<PrintPreparationResult> PrepareAsync( BookSnapshot book, PrintProfile profile, ImmutableArray<PrintFinding>.Builder findings,
        CancellationToken cancellationToken )
    {
        var prepared = await PrintPreparation.PrepareAsync( book, profile, cancellationToken );
        if ( prepared.LeftForReview > 0 )
        {
            findings.Add( new( PrintFindingKind.PreparationLeftForReview, ErrorText.Format( PrintText.PrintPreparationLeftForReview, prepared.LeftForReview ) ) );
        }

        findings.AddRange( prepared.Refusals.Select( reason => new PrintFinding( PrintFindingKind.PreparationNotApplied, reason ) ) );
        return prepared;
    }

    private static async Task<PrintOutput> RenderOnWorkerAsync( BookSnapshot book, PrintProfile profile, ImmutableArray<PrintBundledFont> bundledFonts, CancellationToken cancellationToken )
    {
        var findings = ImmutableArray.CreateBuilder<PrintFinding>();
        var prepared = await PrepareAsync( book, profile, findings, cancellationToken );
        var preparationChanges = PrintPreparationChanges.Between( book, prepared, cancellationToken );
        book = prepared.Book;
        var styles = PrintStyles.Read( profile );
        var output = PrintOutputMetadata.Read( profile, book.Metadata, book.Name );
        var matter = PrintFrontMatter.Read( profile, output );
        var contents = PrintMatterHeadings.Localize( PrintContentsSettings.Read( profile ), profile, output.Language );
        var running = PrintRunningSettings.Read( profile );

        // A running text that names the section of a page needs the entries of the contents even where the output shows none.
        var entries = PrintContents.Read( book, contents with
        {
            PdfOutline = contents.PdfOutline || running.UsesSections
        }, cancellationToken );
        var bookIndex = PrintMatterHeadings.Localize( PrintIndex.Read( book, profile, cancellationToken ), profile, output.Language );
        findings.AddRange( bookIndex.Problems.Select( problem => new PrintFinding( problem.Kind switch
        {
            PrintIndexProblemKind.Unresolved => PrintFindingKind.IndexEntryUnresolved,
            PrintIndexProblemKind.Duplicated => PrintFindingKind.IndexEntryDuplicated,
            _ => PrintFindingKind.IndexNotPlaced
        }, problem.Message ) ) );
        var additions = new PrintFlow.Additions( matter, PrintMatterHeadings.Localize( PrintNoteSettings.Read( profile ), profile, output.Language ), entries, contents )
        {
            Index = bookIndex,
            ReplacementCover = PrintMatterOutput.LoadCover( matter, findings )
        };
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
        var columns = PrintColumnStyle.Read( profile, author, PrintFlow.BookDocuments );
        if ( paragraphs.SpacingModesConflict )
        {
            findings.Add( new( PrintFindingKind.ParagraphSpacingModesConflict, PrintText.PrintParagraphSpacingModesConflict ) );
        }

        // The text is laid out and hyphenated in the book's own language; a language override names the output and its generated title page only.
        var language = book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value;
        if ( breaks.Hyphenates )
        {
            var ( untaggedDocument, withoutBreakpoints ) = PrintHyphenationLanguages.Inspect( flow.Xhtml, cancellationToken );
            if ( untaggedDocument is not null )
            {
                findings.Add( new( PrintFindingKind.HyphenationLanguageUnknown, PrintText.PrintHyphenationNeedsTheBookLanguage, untaggedDocument ) );
            }

            findings.AddRange( withoutBreakpoints
                .Select( missing => new PrintFinding( PrintFindingKind.HyphenationPatternsMissing,
                    ErrorText.Format( PrintText.PrintHyphenationPatternsMissing, missing.Language ), missing.DocumentPath ) ) );
        }

        var pdfSettings = PrintPdfSettings.Read( profile );
        var options = new HtmlDocumentOptions
        {
            MediaType = MediaType.Print,
            Syntax = DocumentSyntax.Xml,
            RecordTextRuns = true,
            DefaultLanguage = language,
            MediumFontSizePoints = ( double ) fonts.MediumSizePoints,
            UserStyleSheet = string.Join( " ",
                page.Css,
                flow.StyleUses.ProfileRules( fonts.Css ),
                fonts.LegacySizeCss,
                fonts.InlineMonospaceCss,
                flow.StyleUses.ProfileRules( paragraphs.Css ),
                flow.StyleUses.ProfileRules( breaks.Css ),
                flow.StyleUses.ProfileRules( columns.Css ),
                PrintFlow.Style,
                PrintOutputStructure.Css,
                PrintOutputFakeMargins.Css,
                PrintFlow.TitlePageStyle,
                PrintFootnotes.Style,
                PrintFootnotes.CollectedStyle,
                PrintHiddenNotes.Style,
                PrintContentsPages.Style,
                PrintIndexPages.Style,
                pdfSettings.Style,
                flow.StyleUses.Stylesheet( styles.PrintOnlyRules, null ) )
        };
        page.Apply( options );

        var context = await BookRenderContext.CreateAsync( book, flow, styles, fonts.GenericFonts, bundledFonts );
        var laidOut = await LabelGeneratedPagesAsync( new( book, styles, additions, running, context, options ), flow, findings, cancellationToken );
        flow = laidOut.Flow;
        using var document = laidOut.Document;
        var pages = Pages( document, flow.Anchors, cancellationToken );
        findings.AddRange( PrintMatterOutput.MetadataFindings( output, pdfSettings ) );
        var runningSource = new PrintRunningLayer.Source( running, page, output, laidOut.Listed, context, fonts.Css, language )
        {
            BlankPages = PrintRunningLayer.BlankPageIndexes( pages ),
            OpensWithCover = flow.OpensWithCover,
            PageBreaks = PrintContentsPages.Locate( document, flow.PageBreaks, flow.ElementOrder )
        };
        using var layer = await PrintRunningLayer.LayOutAsync( runningSource, pages.Length, findings );
        var runningPages = layer.Pages;
        pages = [ .. pages.Select( ( laidOutPage, index ) => laidOutPage with
        {
            Running = runningPages[ index ]
        } ) ];
        var listed = Labelled( laidOut.Listed, runningPages );
        var indexed = Labelled( laidOut.Indexed, runningPages );
        var position = 0;
        var indexLines = flow.Index.Entries.Select( target =>
        {
            var occurrences = indexed.Slice( position, target.ElementIds.Length );
            position += target.ElementIds.Length;
            return new PrintIndexLine( target.Term, occurrences );
        } ).ToImmutableArray();
        var readingStart = PrintContentsPages.Locate( document, flow.ReadingStart, flow.ElementOrder ).FirstOrDefault();
        var identity = new PrintPdfIdentity( output, pdfSettings );
        var pdf = await WritePdfAsync( document, context, new( identity, contents.PdfOutline ? listed : [], layer, running.NumbersDifferFromPages, readingStart ), cancellationToken );
        findings.AddRange( PrintFootnotes.PlacementFindings( flow.Footnotes, document, pdf ) );
        findings.AddRange( pdfSettings.NotApplied.Select( key => new PrintFinding( PrintFindingKind.PdfSettingNotApplied, ErrorText.Format( PrintText.PrintPdfSettingNotApplied, key ) ) ) );
        if ( pdfSettings.Format == PrintPdfFormat.PdfUa1 && !ClaimsAccessibility( identity ) )
        {
            findings.Add( new( PrintFindingKind.PdfAccessibilityNotClaimed, PrintText.PrintAccessibilityNeedsLanguage ) );
        }

        findings.AddRange( EngineFindings( document, context, pages ) );
        findings.AddRange( FormulaFindings( document, flow.Formulas, cancellationToken ) );
        findings.AddRange( styles.Findings() );
        findings.AddRange( FontFindings( fonts, context ) );
        var used = context.UsedFonts();
        findings.AddRange( FontFileFindings( context, used ) );
        return new( new( pages, findings.ToImmutable() )
        {
            Contents = listed,
            Index = indexLines,
            Fonts = used
        }, pdf )
        {
            Stages = pdfSettings.RetainsStages ? Stages( flow.Xhtml, options.UserStyleSheet, pages, pdfSettings.IndentsStages ) : null,
            PdfIdentity = identity,
            Paper = page.Paper,
            PreparationChanges = preparationChanges
        };
    }

    /// <summary>
    /// The stages of the conversion that <c>debugStages</c> keeps (#596): the prepared markup, indented where <c>pdfPretty</c>
    /// asks, the print stylesheet of the profile and the laid-out lines of every page.
    /// </summary>
    private static PrintStages Stages( string markup, string stylesheet, ImmutableArray<PrintPage> pages, bool indented ) => new( indented ? PrintDiagnostics.Indented( markup ) : markup,
        stylesheet,
        [
            .. pages.Select( page => new PrintStagePage( page.Index,
                page.WidthPoints,
                page.HeightPoints,
                [ .. page.TextRuns.Select( run => new PrintStageLine( run.Text, run.Bounds.Left, run.Bounds.Top, run.Bounds.Width, run.Bounds.Height ) ) ] ) )
        ] );

    /// <summary>
    /// Whether the PDF claims PDF/UA-1 (#596): the profile states it, and the output has the title and language the claim
    /// requires. Without them the file is still tagged, and the print reports why it does not claim more.
    /// </summary>
    private static bool ClaimsAccessibility( PrintPdfIdentity identity ) =>
        identity is { Settings.Format: PrintPdfFormat.PdfUa1, Metadata: { Title.Length: > 0, Language.Length: > 0 } };

    /// <summary>
    /// A font file of the book that could not be loaded (#688), and what the licenses of the fonts say against the PDF's subset
    /// embedding (#592): a font file of the book that was left out for it, one whose rights cannot be read, and an installed face the
    /// print set text in although its license forbids it.
    /// </summary>
    private static IEnumerable<PrintFinding> FontFileFindings( BookRenderContext context, ImmutableArray<PrintFontUse> used )
    {
        foreach ( var path in context.FontsNotLoaded )
        {
            yield return new( PrintFindingKind.BookFontNotLoaded, ErrorText.Format( PrintText.PrintBookFontNotLoaded, path ) );
        }

        foreach ( var ( path, rights ) in context.BookFonts )
        {
            if ( rights is not { } stated )
            {
                yield return new( PrintFindingKind.FontEmbeddingRightsUnknown, ErrorText.Format( PrintText.PrintBookFontRightsUnknown, path ) );
            }
            else if ( !stated.PermitsPdfSubsetEmbedding )
            {
                yield return new( PrintFindingKind.FontLicenseForbidsEmbedding, ErrorText.Format( PrintText.PrintBookFontNotEmbedded, PrintFontCatalog.RightsMessage( path, stated ) ) );
            }
        }

        foreach ( var font in used )
        {
            if ( font.Rights is { PermitsPdfSubsetEmbedding: false } rights )
            {
                yield return new( PrintFindingKind.FontLicenseForbidsEmbedding, ErrorText.Format( PrintText.PrintInstalledFontAgainstLicense, PrintFontCatalog.RightsMessage( font.Face, rights ) ) );
            }
        }
    }

    /// <summary>The located lines with the final label of the page each landed on.</summary>
    private static ImmutableArray<PrintContentsLine> Labelled( ImmutableArray<PrintContentsLine> lines, ImmutableArray<PrintRunningPage> pages ) => [ .. lines.Select( line => line with
    {
        PageLabel = line.PageIndex is { } index ? pages[ index ].Label : ""
    } ) ];

    /// <summary>What a layout of the flow is made with, so that the flow can be built and laid out again with other page labels in its contents.</summary>
    private sealed record LayoutInput( BookSnapshot Book, PrintStyles Styles, PrintFlow.Additions Additions, PrintRunningSettings Running, BookRenderContext Context, HtmlDocumentOptions Options );

    /// <summary>A laid-out flow with where each entry of its contents and each occurrence its printed index names landed.</summary>
    private sealed record LaidOutFlow( PrintFlow Flow, HtmlDocument Document, ImmutableArray<PrintContentsLine> Listed, ImmutableArray<PrintContentsLine> Indexed );

    /// <summary>
    /// The most times the flow is built and laid out again with the page labels its printed contents (#589) and printed
    /// index (#595) show. Each round prints the labels of the pages the previous one found; the labels are mostly as wide
    /// as the numbers they replace, so a second round normally confirms the first.
    /// </summary>
    private const int MaximumPageLabelRounds = 3;

    /// <summary>
    /// Lays the flow out and, where its generated pages must show the final page labels, builds and lays it out again
    /// with the label of each final page until the labels stand, at most <see cref="MaximumPageLabelRounds"/> more times;
    /// labels that still move are a finding. The printed contents need labels where they are not the engine's page numbers
    /// (#589); the printed index always does (#595), because it names each page of an entry once. Only the last layout is kept.
    /// </summary>
    private static async Task<LaidOutFlow> LabelGeneratedPagesAsync( LayoutInput input, PrintFlow flow, ImmutableArray<PrintFinding>.Builder findings, CancellationToken cancellationToken )
    {
        var laidOut = await LayOutAsync( input, flow, cancellationToken );
        var contentsLabelled = input.Running.NumbersDifferFromPages && input.Additions.ContentsSettings.Placement != PrintContentsPlacement.None && !flow.Contents.IsEmpty;
        if ( !contentsLabelled && flow.Index.Entries.IsEmpty )
            return laidOut;

        var printed = PrintFlow.PrintPageLabels.Engine;
        var labels = printed;
        try
        {
            for ( var round = 0; round <= MaximumPageLabelRounds; round ++ )
            {
                labels = new( contentsLabelled ? Labels( laidOut.Listed ) : [], Labels( laidOut.Indexed ) );
                if ( labels.SameAs( printed ) )
                    return laidOut;

                if ( round == MaximumPageLabelRounds )
                    break;

                printed = labels;
                var relabelled = PrintFlow.Build( input.Book, input.Styles, input.Additions with
                {
                    PageLabels = labels
                }, cancellationToken );
                laidOut.Document.Dispose();
                laidOut = await LayOutAsync( input, relabelled, cancellationToken );
            }
        }
        catch
        {
            laidOut.Document.Dispose();
            throw;
        }

        if ( !labels.Contents.SequenceEqual( printed.Contents ) )
        {
            findings.Add( new( PrintFindingKind.ContentsPageLabelsUnsettled, PrintText.PrintContentsPageLabelsUnsettled ) );
        }

        if ( !labels.Index.SequenceEqual( printed.Index ) )
        {
            findings.Add( new( PrintFindingKind.IndexPageLabelsUnsettled, PrintText.PrintIndexPageLabelsUnsettled ) );
        }

        return laidOut;

        ImmutableArray<string> Labels( ImmutableArray<PrintContentsLine> lines ) => [ .. lines.Select( line => line.PageIndex is { } index ? PrintRunningMatter.Label( input.Running, index ) : "" ) ];
    }

    private static async Task<LaidOutFlow> LayOutAsync( LayoutInput input, PrintFlow flow, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var document = await HtmlDocument.LoadAsync( flow.Xhtml, input.Context, input.Options );
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using ( var measuring = PdfCanvas.CreateMeasuring( input.Context, document.ContentArea ) )
            {
                await document.LayoutAsync( measuring );
            }

            return new( flow, document, PrintContentsPages.Locate( document, flow.Contents, flow.ElementOrder ),
                PrintIndexPages.Locate( document, flow.Index ) );
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    /// <summary>What the font settings ask for that this print could not do: families that are not installed, an unreadable size scale, embedding switched off.</summary>
    private static IEnumerable<PrintFinding> FontFindings( PrintFontStyle fonts, BookRenderContext context )
    {
        foreach ( var family in fonts.StatedFamilies.Where( family => !context.IsRegisteredFontFamily( family ) ) )
        {
            yield return new( PrintFindingKind.FontNotAvailable, ErrorText.Format( PrintModelText.PrintFontFamilyNotAvailable, family ) );
        }

        if ( fonts.SizeScaleNotValid )
        {
            yield return new( PrintFindingKind.FontSizeScaleNotValid, ErrorText.Format( PrintText.PrintFontSizeScaleNotValid, PrintFontScale.Keywords.Length ) );
        }

        if ( fonts.EmbeddingNotAdjustable )
        {
            yield return new( PrintFindingKind.FontEmbeddingNotAdjustable, PrintText.PrintFontEmbeddingNotAdjustable );
        }
    }

    private static ImmutableArray<PrintPage> Pages( HtmlDocument document, PrintAnchors anchors, CancellationToken cancellationToken )
    {
        var cursor = anchors.Read();
        var pages = ImmutableArray.CreateBuilder<PrintPage>( document.Pages.Count );
        // Grouped once: asked page by page, the engine goes through every line of the book for each page (#417).
        var runsByPage = document.TextRuns.ToLookup( run => run.PageIndex );
        foreach ( var page in document.Pages )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runs = runsByPage[ page.Index ]
                .Select( run => new PrintTextRun( run.Text,
                    new( run.Bounds.X, run.Bounds.Y, run.Bounds.Width, run.Bounds.Height ),
                    run.Baseline,
                    cursor.Next( run.ElementId ) ) )
                .ToImmutableArray();
            pages.Add( new( page.Index, page.WidthPoints, page.HeightPoints, runs )
            {
                TextArea = new( page.PageArea.X, page.PageArea.Y, page.PageArea.Width, page.PageArea.Height )
            } );
        }
        return pages.MoveToImmutable();
    }

    /// <summary>What a PDF is written with: what it says of itself, the entries of its outline, of which those that lead nowhere are left out, the running matter painted over its pages, whether each page states its label, and where reading starts, which the file opens at.</summary>
    private sealed record PdfContent( PrintPdfIdentity Identity, ImmutableArray<PrintContentsLine> Outline, PrintRunningLayer Running, bool WritesPageLabels,
        PrintContentsLine? ReadingStart );

    private static async Task<ImmutableArray<byte>> WritePdfAsync( HtmlDocument document, BookRenderContext context, PdfContent content, CancellationToken cancellationToken )
    {
        var ( identity, outline, running, writesPageLabels, readingStart ) = content;
        var settings = identity.Settings;
        var options = PrintPdfOptions.OfPages( identity );

        // An image drawn smaller than its pixels is resampled to the resolution the profile states (#596); zero keeps it as the book has it.
        options.DownscaleImages = settings.ImageResolution > 0;
        options.MaximumDownscaleMultiplier = settings.ImageResolution > 0 ? settings.ImageResolution / EngineImagePixelsPerInch : 1;
        options.DownscaleQuality = settings.ImageQuality;
        if ( ClaimsAccessibility( identity ) )
        {
            options.UAConformance = PdfUAConformance.UA1;
        }

        using var composer = new PdfComposer( context, options );

        // A tagged file records the structure of the book as its pages are painted (#596); the running matter is decoration, an artifact outside it.
        var tags = settings.Tagged ? composer.CreateTagRecorder( requireAlternateText: options.UAConformance != PdfUAConformance.None ) : null;
        document.StructureTagSink = tags is null ? null : new PrintStructureTags( tags );
        foreach ( var page in document.Pages )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = composer.AddPage( page.WidthPoints, page.HeightPoints );
            if ( page.HasPrintBoxes )
            {
                // The file has the bleed for the print shop (#688), while a viewer and a printer still see the page at its trim.
                target.SetPrintBoxes( page.BleedPoints, page.MarksPoints, showPageOnly: true );
            }

            tags?.BeginPage( target );
            await document.PaintPageAsync( page.Index, target.Canvas );
            using ( tags?.OpenArtifact( target.Canvas ) )
            {
                await running.PaintAsync( page.Index, target.Canvas );
            }

            target.Finish();
        }

        // The structure tree is complete before the links, which the recorder ties to the elements they cover.
        tags?.Finish();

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

        // The file opens where reading starts (startXpath, #690), at the line the outline would lead to for an entry there.
        if ( readingStart is { PageIndex: { } startPage } )
        {
            composer.SetOpenDestination( startPage, readingStart.TopPoints );
        }

        composer.AddBookmarks( outline
            .Where( entry => entry.PageIndex is not null )
            .Select( entry => new PdfBookmark( entry.Level, entry.Label, true )
            {
                PageIndex = entry.PageIndex,
                TopPoints = entry.TopPoints
            } ) );

        using var output = new MemoryStream();
        await composer.SaveAsync( output, cancellationToken );
        return [ .. output.ToArray() ];
    }

    /// <summary>
    /// The documents with a formula that runs past an edge of its page (#417). The engine reports the words a page cuts off but not the
    /// signs of a formula; it does know where it set the formula. Every page has the same width. The engine's accessibility tree gives the
    /// places of all formulas in one pass; a formula the book keeps out of that tree, such as one with <c>aria-hidden</c>, is asked for alone.
    /// </summary>
    private static IEnumerable<PrintFinding> FormulaFindings( HtmlDocument document, ImmutableArray<PrintFormula> formulas, CancellationToken cancellationToken )
    {
        const double tolerance = 0.5;
        if ( formulas.IsEmpty )
            return [];

        var places = document.GetAccessibilityTree().Nodes
            .Where( node => node.ElementId is not null )
            .ToLookup( node => node.ElementId!, StringComparer.OrdinalIgnoreCase );
        return formulas
            .GroupBy( formula => formula.DocumentPath, StringComparer.Ordinal )
            .Where( chapter => chapter.Any( IsCutOff ) )
            .Select( chapter => chapter.Key )
            .Select( path => new PrintFinding( PrintFindingKind.ContentCutOff, ErrorText.Format( PrintText.PrintFormulaCutOff, path ), path ) );

        bool IsCutOff( PrintFormula formula )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return places.Contains( formula.ElementId )
                ? places[ formula.ElementId ].SelectMany( node => node.Bounds ).Any( place => PassesEdge( place.Bounds ) )
                : document.GetElementBounds( formula.ElementId ) is { } bounds && PassesEdge( bounds );
        }

        bool PassesEdge( Rect bounds ) => bounds.X < - tolerance || bounds.X + bounds.Width > document.Pages[ 0 ].WidthPoints + tolerance;
    }

    /// <summary>What the engine reports after painting: characters without a glyph, resources it could not load, images it could not draw and clipped text.</summary>
    private static IEnumerable<PrintFinding> EngineFindings( HtmlDocument document, BookRenderContext context, ImmutableArray<PrintPage> pages )
    {
        foreach ( var codePoint in context.MissingCodePoints )
        {
            var character = char.ConvertFromUtf32( codePoint );
            var where = pages.SelectMany( page => page.TextRuns.Select( run => ( page.Index, run ) ) ).FirstOrDefault( line => line.run.Text.Contains( character, StringComparison.Ordinal ) );
            yield return new( PrintFindingKind.MissingGlyph,
                ErrorText.Format( PrintText.NoFontHasAGlyphForACharacter, character, codePoint.ToString( "X4", CultureInfo.InvariantCulture ) ),
                where.run?.Source?.Path,
                where.run is null ? null : where.Index );
        }
        foreach ( var address in context.UnavailableResources )
        {
            yield return new( PrintFindingKind.UnavailableResource, ErrorText.Format( PrintText.ThePrintLayoutCannotLoadAResource, address ) );
        }
        foreach ( var failure in document.ImageLoadFailures )
        {
            yield return new( PrintFindingKind.ImageNotDrawn, ErrorText.Format( PrintText.ThePrintLayoutCannotDrawAnImage, BookRenderContext.Describe( failure.Url ) ) );
        }
        foreach ( var clipped in document.ClippedText )
        {
            yield return new( PrintFindingKind.ClippedText, ErrorText.Format( PrintText.ThePrintLayoutClipsText, clipped.Text ) );
        }
    }
}
