namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private int _passed, _failed;
    private static readonly string SamplesDirectory = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );

    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( SamplesDirectory, name ) );

    private const string FootnoteMarkup = "<aside id='n1' epub:type='footnote'><a href='#r1'>1</a><p>Tekst fusnote.</p></aside>";
    private const string NoteReferenceMarkup = "<a id='r1' href='#n1' epub:type='noteref'>[1]</a>";

    internal async Task<int> Run( string[] args )
    {
        await WorkspaceAndSource().ConfigureAwait( false );
        await ValidationStateChecks().ConfigureAwait( false );
        await MarkupAndErrors().ConfigureAwait( false );
        await Generators().ConfigureAwait( false );
        await Projections().ConfigureAwait( false );
        await Editing().ConfigureAwait( false );
        await ResourceEditing().ConfigureAwait( false );
        await InlineFormatting().ConfigureAwait( false );
        await ParagraphFormattingChecks().ConfigureAwait( false );
        await ListEditing().ConfigureAwait( false );
        await LinkEditing().ConfigureAwait( false );
        await ImageEditing().ConfigureAwait( false );
        await TableEditing().ConfigureAwait( false );
        await TableRemoval().ConfigureAwait( false );
        await FootnoteEditing().ConfigureAwait( false );
        await PageMarkerEditing().ConfigureAwait( false );
        await PasteEditing().ConfigureAwait( false );
        await CharacterFormatting().ConfigureAwait( false );
        await TextTransforms().ConfigureAwait( false );
        await TextNormalizationChecks().ConfigureAwait( false );
        await TypographyEditing().ConfigureAwait( false );
        await TransactionalHistory().ConfigureAwait( false );
        await PendingChangeStates().ConfigureAwait( false );
        await Persistence().ConfigureAwait( false );
        await CitationChecks().ConfigureAwait( false );
        await CitationLinkChecks().ConfigureAwait( false );
        await ReferenceUsageChecks().ConfigureAwait( false );
        await CitationInsertionChecks().ConfigureAwait( false );
        await AccessibilityAuditChecks().ConfigureAwait( false );
        await SourceLintChecks().ConfigureAwait( false );
        await ReadingAnnotationChecks().ConfigureAwait( false );
        await ReadingInkChecks().ConfigureAwait( false );
        await VocabularyCompletionChecks().ConfigureAwait( false );
        await ReferenceProviderChecks().ConfigureAwait( false );
        await ZoteroWebProviderChecks().ConfigureAwait( false );
        await ReferenceImportChecks().ConfigureAwait( false );
        await CslProcessorChecks().ConfigureAwait( false );
        await CitationStyleChecks().ConfigureAwait( false );
        await BibliographyChecks().ConfigureAwait( false );
        await CitationRefreshChecks().ConfigureAwait( false );
        await Recovery().ConfigureAwait( false );
        await ProfileChanges().ConfigureAwait( false );
        await ResourceReplacements().ConfigureAwait( false );
        await MetadataEditing().ConfigureAwait( false );
        await TableOfContentsEditing().ConfigureAwait( false );
        await ReadingContents().ConfigureAwait( false );
        await StructureDetectionChecks().ConfigureAwait( false );
        await NotesOfABook().ConfigureAwait( false );
        await AttributeEditing().ConfigureAwait( false );
        await FileOperations().ConfigureAwait( false );
        await DomStructure().ConfigureAwait( false );
        await CssCascade().ConfigureAwait( false );
        await RelativeCssUnits().ConfigureAwait( false );
        await FontFamilyChecks().ConfigureAwait( false );
        await CharacterStyleChecks().ConfigureAwait( false );
        await DirectFormattingChecks().ConfigureAwait( false );
        await StylePromotionChecks().ConfigureAwait( false );
        await BookThemeChecks().ConfigureAwait( false );
        await StyleOptimizationChecks().ConfigureAwait( false );
        await SuppressionScopeChecks().ConfigureAwait( false );
        await CultureIndependenceChecks().ConfigureAwait( false );
        await ParagraphCommandChecks().ConfigureAwait( false );
        await DraftPolicyChecks().ConfigureAwait( false );
        await LargeBookChecks().ConfigureAwait( false );
        await ChangeLocations().ConfigureAwait( false );
        await SourceComparisons().ConfigureAwait( false );
        await ChangeClassification().ConfigureAwait( false );
        await DiffGranularityChecks().ConfigureAwait( false );
        await ReviewReportChecks().ConfigureAwait( false );
        await FootnoteRemovalChecks().ConfigureAwait( false );
        await FootnoteNumberingChecks().ConfigureAwait( false );
        await TableSpanChecks().ConfigureAwait( false );
        await PageListChecks().ConfigureAwait( false );
        await BookCoverChecks().ConfigureAwait( false );
        await ManifestChecks().ConfigureAwait( false );
        await DesignRenameChecks().ConfigureAwait( false );
        await BookDesignFileChecks().ConfigureAwait( false );
        await CustomWorkspaceChecks().ConfigureAwait( false );
        await PrintProfileChecks().ConfigureAwait( false );
        await PrintPrecedenceChecks().ConfigureAwait( false );
        await PrintInspectorChecks().ConfigureAwait( false );
        await PrintLayoutChecks().ConfigureAwait( false );
        await PrintStyleChecks().ConfigureAwait( false );
        await PrintParagraphChecks().ConfigureAwait( false );
        await PrintBreakChecks().ConfigureAwait( false );
        await PrintFontChecks().ConfigureAwait( false );
        await PrintMatterChecks().ConfigureAwait( false );
        await PrintNoteChecks().ConfigureAwait( false );
        await PrintContentsChecks().ConfigureAwait( false );
        await PrintPdfChecks().ConfigureAwait( false );
        await PrintRunningChecks().ConfigureAwait( false );
        await PrintSheetChecks().ConfigureAwait( false );
        await AutomationChecks().ConfigureAwait( false );
        await PrintPreviewChecks().ConfigureAwait( false );
        await PrintRibbonChecks().ConfigureAwait( false );
        await PaperCatalogChecks().ConfigureAwait( false );
        await TransformRuleChecks().ConfigureAwait( false );
        await CssTransformChecks().ConfigureAwait( false );
        await StyleInventoryChecks().ConfigureAwait( false );
        await PublicationReadinessChecks().ConfigureAwait( false );
        await BookStructureChecks().ConfigureAwait( false );
        await LexicalDictionaryChecks().ConfigureAwait( false );
        await HtmlTransformChecks().ConfigureAwait( false );
        await ClipboardTableChecks().ConfigureAwait( false );
        await EndnoteChecks().ConfigureAwait( false );
        await CrossReferenceChecks().ConfigureAwait( false );
        await IndexEntryChecks().ConfigureAwait( false );
        await BookPaletteChecks().ConfigureAwait( false );
        await DesignOriginChecks().ConfigureAwait( false );
        await TypographyFindingChecks().ConfigureAwait( false );
        await OcrHeuristicChecks().ConfigureAwait( false );
        await OcrHeuristicReviewChecks().ConfigureAwait( false );
        await BookmarkChecks().ConfigureAwait( false );
        await WorkspaceCatalogChecks().ConfigureAwait( false );
        await FootnoteComparison().ConfigureAwait( false );
        await StyleUsageChecks().ConfigureAwait( false );
        await ReviewActions().ConfigureAwait( false );
        await ReviewBatches().ConfigureAwait( false );
        await ReviewDecisions().ConfigureAwait( false );
        await SplitComparison().ConfigureAwait( false );
        await NavigationAndValidation().ConfigureAwait( false );
        await SourceTransforms().ConfigureAwait( false );
        await SearchAndHistory().ConfigureAwait( false );
        await ReportsAndPdf().ConfigureAwait( false );
        if ( args.Length > 0 )
        {
            await Test( "Real Kant EPUB: 80 note references, 80 bodies, 393 page markers; lossless no-edit export",
                async () =>
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var book = await Book.LoadAsync( args[ 0 ] ).ConfigureAwait( false );
                    var inspection = Inspector.Inspect( book, new ValidationProfile() );
                    Check( inspection.Count( x => x.Category == "Footnotes" ) == 80 );
                    Check( inspection.Count( x => x.Category == "Pages" ) == 393 );
                    Check( !inspection.Any( x => x.Name == "Broken footnote reference" ) );
                    Check( ComparisonEngine.Compare( book, book, new CompareOptions( Scope: TextScope.All ) ).Changes.Count == 0 );
                    var bytes = await book.ExportBytesAsync().ConfigureAwait( false );
                    var reload = await Book.LoadBytesAsync( "roundtrip.epub", bytes ).ConfigureAwait( false );
                    Check( book.Resources.All( x => reload.Resources.TryGetValue( x.Key, out var y ) && x.Value.SequenceEqual( y ) ), "Changed an unedited resource" );
                    Console.WriteLine( $"  Real book: {book.Documents.Count} spine documents; {watch.ElapsedMilliseconds:N0} ms." );
                } ).ConfigureAwait( false );
        }

        Console.WriteLine( $"\n{_passed} passed; {_failed} failed." );
        return _failed == 0 ? 0 : 1;
    }

    async Task Test( string name, Func<Task> body )
    {
        try
        {
            await body().ConfigureAwait( false );
            Console.WriteLine( "PASS " + name );
            _passed ++;
        }
        catch ( Exception e )
        {
            Console.WriteLine( "FAIL " + name + ": " + e );
            _failed ++;
        }
    }

    static void Check( bool condition, string message = "Assertion failed" )
    {
        if ( !condition )
        {
            throw new CheckFailedException( message );
        }
    }

    /// <summary>
    /// Parses the source, so markup that is not well-formed XML fails the test, and checks that its root is the html element.
    /// Issue #500 (TD-53): it replaces the parse calls whose result the tests dropped.
    /// </summary>
    void CheckXhtmlDocument( string source ) => Check( XDocument.Parse( source ).Root?.Name.LocalName == HtmlTags.Html, "The source is not an XHTML document" );

    static Task<Book> Html( string body, string head = "", string name = "test.html" ) => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( $"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>" ) );

    private static string XhtmlSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title></title></head><body>" + body + "</body></html>";

    private static async Task<EditingSession> SourceSession()
    {
        var book = await Sample( "revision.epub" ).ConfigureAwait( false );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlSource( "<p id='target'>Alpha</p>" ) ).ConfigureAwait( false );
        book.Resources[ "chapters/next.xhtml" ] = [ .. Encoding.UTF8.GetBytes( XhtmlSource( "<p id='other'>Other</p>" ) ) ];
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return session;
    }

    private static void SourceRejected( Action edit )
    {
        try
        {
            edit();
        }
        catch ( Exception error ) when ( error is InvalidDataException or System.Xml.XmlException )
        {
            return;
        }
        Check( false, "The invalid source operation should have been rejected" );
    }

    private static void Canceled( Action operation )
    {
        try
        {
            operation();
        }
        catch ( OperationCanceledException )
        {
            return;
        }
        Check( false, "The operation should have stopped for its canceled token" );
    }

    static Comparison Compare( Book a, Book b, TextScope scope = TextScope.MainText ) => ComparisonEngine.Compare( a, b, new CompareOptions( Scope: scope ) );
}
