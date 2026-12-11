using System.Diagnostics;
using System.Xml;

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
        await WorkspaceAndSource();
        await ModuleChecks();
        await ValidationStateChecks();
        await FindingsRegistryChecks();
        await MarkupAndErrors();
        await Generators();
        await Projections();
        await Editing();
        await ResourceEditing();
        await InlineFormatting();
        await ParagraphFormattingChecks();
        await ListEditing();
        await LinkEditing();
        await ImageEditing();
        await TableEditing();
        await TableRemoval();
        await FootnoteEditing();
        await PageMarkerEditing();
        await PasteEditing();
        await CharacterFormatting();
        await TextTransforms();
        await TextNormalizationChecks();
        await SerbianCatalogChecks();
        await TypographyEditing();
        await TransactionalHistory();
        await PendingChangeStates();
        await Persistence();
        await CitationChecks();
        await ReferenceCoordinateChecks();
        await ReferenceCaptureChecks();
        await ReferenceNavigationChecks();
        await ReferenceComparisonChecks();
        await CitationLinkChecks();
        await ReferenceUsageChecks();
        await CitationInsertionChecks();
        await AccessibilityAuditChecks();
        await SourceLintChecks();
        await ReadingAnnotationChecks();
        await ReadingInkChecks();
        await VocabularyCompletionChecks();
        await ReferenceProviderChecks();
        await ZoteroWebProviderChecks();
        await CredentialStoreChecks();
        await ReferenceImportChecks();
        await CslProcessorChecks();
        await CslDisambiguationChecks();
        await CitationStyleChecks();
        await BibliographyChecks();
        await BibliographySettingsChecks();
        await CitationRefreshChecks();
        await CitationNoteChecks();
        await Recovery();
        await ProfileChanges();
        await ResourceReplacements();
        await MetadataEditing();
        await TableOfContentsEditing();
        await ReadingContents();
        await StructureDetectionChecks();
        await NotesOfABook();
        await AttributeEditing();
        await FileOperations();
        await DomStructure();
        await CssCascade();
        await RelativeCssUnits();
        await FontFamilyChecks();
        await CharacterStyleChecks();
        await DirectFormattingChecks();
        await StylePromotionChecks();
        await BookThemeChecks();
        await StyleOptimizationChecks();
        await SuppressionScopeChecks();
        await CultureIndependenceChecks();
        await ParagraphCommandChecks();
        await DraftPolicyChecks();
        await LargeBookChecks();
        await ChangeLocations();
        await SourceComparisons();
        await ChangeClassification();
        await DiffGranularityChecks();
        await ReviewReportChecks();
        await FootnoteRemovalChecks();
        await FootnoteNumberingChecks();
        await TableSpanChecks();
        await PageListChecks();
        await BookCoverChecks();
        await ManifestChecks();
        await DesignRenameChecks();
        await BookDesignFileChecks();
        await CustomWorkspaceChecks();
        await PrintProfileChecks();
        await PrintPrecedenceChecks();
        await PrintInspectorChecks();
        await PrintLayoutChecks();
        await PrintStyleChecks();
        await PrintPreparationChecks();
        await PrintParagraphChecks();
        await PrintLineHeightChecks();
        await PrintBreakChecks();
        await PrintColumnChecks();
        await PrintFontChecks();
        await PrintFontRightsChecks();
        await PrintMatterChecks();
        await PrintCoverChecks();
        await PrintNoteChecks();
        await PrintContentsChecks();
        await PrintIndexChecks();
        await PrintPdfChecks();
        await PrintPdfDiagnosticsChecks();
        await PrintRunningChecks();
        await PrintPageMapChecks();
        await PrintSheetChecks();
        await PrintImpositionChecks();
        await AutomationChecks();
        await PrintPreviewChecks();
        await PrintComparisonChecks();
        await PrintRibbonChecks();
        await PaperCatalogChecks();
        await TransformRuleChecks();
        await CssTransformChecks();
        await StyleInventoryChecks();
        await PublicationReadinessChecks();
        await BookStructureChecks();
        await LexicalDictionaryChecks();
        await HtmlTransformChecks();
        await HtmlMoveChecks();
        await ClipboardTableChecks();
        await EndnoteChecks();
        await CrossReferenceChecks();
        await IndexEntryChecks();
        await BookPaletteChecks();
        await DesignOriginChecks();
        await TypographyFindingChecks();
        await OcrHeuristicChecks();
        await OcrHeuristicReviewChecks();
        await StructureReviewChecks();
        await BookmarkChecks();
        await WorkspaceCatalogChecks();
        await FootnoteComparison();
        await StyleUsageChecks();
        await ReviewActions();
        await ReviewBatches();
        await ReviewDecisions();
        await SplitComparison();
        await DocumentSplitChecks();
        await TextDirectionChecks();
        await NavigationAndValidation();
        await SourceTransforms();
        await SearchAndHistory();
        await ReportsAndPdf();
        if ( args.Length > 0 )
        {
            await Test( "Real Kant EPUB: 80 note references, 80 bodies, 393 page markers; lossless no-edit export",
                async () =>
                {
                    var watch = Stopwatch.StartNew();
                    var book = await Book.LoadAsync( args[ 0 ] );
                    var inspection = Inspector.Inspect( book, new ValidationProfile() );
                    Check( inspection.Count( x => x.Category == "Footnotes" ) == 80 );
                    Check( inspection.Count( x => x.Category == "Pages" ) == 393 );
                    Check( inspection.All( x => x.Name != "Broken footnote reference" ) );
                    Check( ComparisonEngine.Compare( book, book, new CompareOptions( Scope: TextScope.All ) ).Changes.Count == 0 );
                    var bytes = await book.ExportBytesAsync();
                    var reload = await Book.LoadBytesAsync( "roundtrip.epub", bytes );
                    Check( book.Resources.All( x => reload.Resources.TryGetValue( x.Key, out var y ) && x.Value.SequenceEqual( y ) ), "Changed an unedited resource" );
                    Console.WriteLine( $"  Real book: {book.Documents.Count} spine documents; {watch.ElapsedMilliseconds:N0} ms." );
                } );
        }

        Console.WriteLine( $"\n{_passed} passed; {_failed} failed." );
        return _failed == 0 ? 0 : 1;
    }

    private async Task Test( string name, Func<Task> body )
    {
        try
        {
            await body();
            Console.WriteLine( "PASS " + name );
            _passed ++;
        }
        catch ( Exception e )
        {
            Console.WriteLine( "FAIL " + name + ": " + e );
            _failed ++;
        }
    }

    private static void Check( bool condition, string message = "Assertion failed" )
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
    private static void CheckXhtmlDocument( string source ) => Check( XDocument.Parse( source ).Root?.Name.LocalName == HtmlTags.Html, "The source is not an XHTML document" );

    private static Task<Book> Html( string body, string head = "", string name = "test.html" ) => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( $"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>" ) );

    private static string XhtmlSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title></title></head><body>" + body + "</body></html>";

    // Shared by the font class and structural source command tests: one owner for the ordinal offset of a text in a
    // source, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static int OffsetOf( string source, string text ) => source.IndexOf( text, StringComparison.Ordinal );

    // Shared by the source comparison and split comparison tests: one owner for checking which files a source comparison
    // lists as before/after pairs, with the listed paths appended to the test's own failure message. Same gate and owner
    // request as above.
    private static void CheckComparedFiles( IReadOnlyList<SourceFileComparison> files, ( string? Before, string? After )[] expected, string message ) =>
        Check( files.Select( file => ( file.BeforePath, file.AfterPath ) ).SequenceEqual( expected ),
            message + string.Join( ", ", files.Select( file => file.Path ) ) );

    private static async Task<EditingSession> SourceSession()
    {
        var book = await Sample( "revision.epub" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlSource( "<p id='target'>Alpha</p>" ) );
        book.Resources[ "chapters/next.xhtml" ] = [ .. Encoding.UTF8.GetBytes( XhtmlSource( "<p id='other'>Other</p>" ) ) ];
        return RevisionSession( book );
    }

    // Shared by SourceSession and the draft and replacement preview tests: one owner for an editing session whose only
    // book is the given revision, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static EditingSession RevisionSession( Book book )
    {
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
        catch ( Exception error ) when ( error is InvalidDataException or XmlException )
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

    private static Comparison Compare( Book a, Book b, TextScope scope = TextScope.MainText ) => ComparisonEngine.Compare( a, b, new CompareOptions( Scope: scope ) );
}
