using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    /// <summary>The revision of the #608 fixture: a heading before the first reference, a passage in both editions, an A-only and a B-only passage.</summary>
    private const string LocatorSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Kritik</title></head><body>" +
        "<h1>Kritik der reinen Vernunft</h1>" +
        "<p id='k1'>The transcendental aesthetic is the science of all principles of sensibility.</p>" +
        "<p id='k2'>Of the paralogisms of pure reason in the first edition only.</p>" +
        "<p id='k3'>Refutation of idealism only in the second edition.</p></body></html>";

    private static readonly ReferenceScheme LocatorKantA = new( "kant-a", 1, "Kant A", "kant", [ new( "page", ReferenceLevelKind.Number, "A" ) ], "kant-1781" );

    private static readonly ReferenceScheme LocatorKantB = new( "kant-b", 1, "Kant B", "kant", [ new( "page", ReferenceLevelKind.Number, "B" ) ], "kant-1787" );

    /// <summary>A19/B33 on the passage in both editions, A341 on the A-only, B274 on the B-only passage and B275 known but not placed.</summary>
    private static ReferenceSystemLibrary LocatorLibrary() => new()
    {
        Works = [ new( "kant", "Kritik der reinen Vernunft" ) ],
        Sources = [ new( "kant-1781", "kant", "Erste Auflage" ), new( "kant-1787", "kant", "Zweite Auflage" ) ],
        Schemes = [ LocatorKantA, LocatorKantB ],
        Coordinates =
        [
            Placed( LocatorKantA, "19", "k1", "The transcendental" ),
            Placed( LocatorKantB, "33", "k1", "The transcendental" ),
            Placed( LocatorKantA, "341", "k2", "Of the paralogisms" ),
            Placed( LocatorKantB, "274", "k3", "Refutation of idealism" ),
            new( Guid.NewGuid(), LocatorKantB.Id, new( [ "275" ] ) )
        ]
    };

    private static ReferenceCoordinate Placed( ReferenceScheme scheme, string label, string id, string text ) =>
        new( Guid.NewGuid(), scheme.Id, new( [ label ] ), new( "book.xhtml", id, text ) );

    /// <summary>The fixture revision with its reference systems and, when given, the source text selected in Code.</summary>
    private StudioWindow OpenLocatorRevision( string? selected = null )
    {
        var studio = OpenRevisionSource( LocatorSource );
        studio.Session.ChangeReferences( studio.Session.Project.References, LocatorLibrary() );
        FocusRevisionCode( studio );
        if ( selected is not null )
        {
            SelectRevisionCode( studio, "book.xhtml", LocatorSource.IndexOf( selected, StringComparison.Ordinal ), selected.Length );
        }

        return studio;
    }

    /// <summary>The workbench the command offers, captured from a dialog answer.</summary>
    private static ReferenceLocatorWorkbench OfferedLocators( StudioWindow studio, Func<ReferenceLocatorWorkbench, ReferenceLocatorChoice?>? answer = null ) =>
        OfferedWorkbench( studio, "reference-locators", ( dialogs, script ) => dialogs.ReferenceLocators = script, answer );

    // Shared by the #608 locator and #609 edition comparison checks, required by the duplicate-code gate (tools/BookProof.CodeMetrics) once
    // #609 repeated the #608 steps: the workbench a dialog command offers, captured from the scripted answer, which then answers for it.
    private static TWorkbench OfferedWorkbench<TWorkbench, TChoice>( StudioWindow studio, string command, Action<ScriptedDialogs, Func<TWorkbench, Task<TChoice?>>> install,
        Func<TWorkbench, TChoice?>? answer ) where TWorkbench : class where TChoice : class
    {
        TWorkbench? offered = null;
        install( studio.DialogAnswers,
            workbench =>
        {
            offered = workbench;
            return Task.FromResult( answer?.Invoke( workbench ) );
        } );
        Execute( studio, command );
        return offered ?? throw new InvalidOperationException( $"The {command} command offered no workbench" );
    }

    // #608 and #659 (9db97e3e, 367149f9). A marker removed before the destination is chosen
    // invalidates the requested export. A fresh choice can export the updated edition.
    [ AvaloniaFact( DisplayName = "Reference locator export refuses a changed library in the save picker" ) ]
    public void ReferenceLocatorExportPicker()
    {
        var studio = OpenLocatorRevision();
        var session = studio.Session;
        var library = session.Project.References;
        var path = Path.Combine( TempDirectory, "locator-picker.epub" );
        var updated = library with
        {
            Coordinates = library.Coordinates.RemoveAt( 0 )
        };
        studio.Files.SavePath = ( _, _ ) =>
        {
            session.ChangeReferences( library, updated );
            return Task.FromResult<string?>( path );
        };

        OfferedLocators( studio, Export );
        Assert.True( ReferenceEquals( updated, session.Project.References ) );
        Assert.False( File.Exists( path ), "A pending export wrote a different set of markers" );
        Assert.True( studio.GlobalStatus.Text == ReferenceUiText.ReferenceLocatorsContextChanged );

        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        OfferedLocators( studio, Export );
        var reading = Book.LoadAsync( path );
        Pump( reading );
        Assert.Single( ReferenceExport.Read( reading.GetAwaiter().GetResult() ) );
        studio.CloseTestSession();
        return;

        static ReferenceLocatorChoice Export( ReferenceLocatorWorkbench _ ) => new( ExportScheme: LocatorKantA.Id, PageList: true );
    }

    // Shared by the desktop (#608 "preserve readable markers ... on export"; "Tests: offline export/reopen") and path-less (#686)
    // export checks, required by the duplicate-code gate once #686 repeated the #608 assertions: the export of the A scheme with
    // its page list is reported, the copy reads its two markers and its page list back with the readable marker in the text, and
    // the revision and its history stay as they were.
    private static void CheckKantAExport( StudioWindow studio, Book exported, int history )
    {
        var session = studio.Session;
        Assert.True( studio.GlobalStatus.Text!.StartsWith( UiText.Format( ReferenceUiText.ReferenceExportDone, 2, "Kant A", 2 ), StringComparison.Ordinal ), "The export was not reported: " + studio.GlobalStatus.Text );
        Assert.True( ReferenceExport.Read( exported ).Select( marker => ( marker.Label, marker.PageBreak ) ).SequenceEqual( [ ( "A19", true ), ( "A341", true ) ] ) &&
            SourcePages.Read( exported ).Pages.Select( page => page.Label ).SequenceEqual( [ "A19", "A341" ] ) &&
            exported.Documents[ 0 ].Dom.Body!.TextContent.Contains( "[A341]Of the paralogisms", StringComparison.Ordinal ),
            "The exported copy does not read its markers back" );
        Assert.True( session.Project.After!.GetDocumentSource( "book.xhtml" ) == LocatorSource && session.HistoryCount == history && ReferenceExport.Read( session.Project.After ).IsEmpty,
            "Exporting changed the revision or its history" );
    }

    // Issue #686 ("reference export from the browser build"; the record of #608 says "The browser build does not offer the export
    // yet") with the condition agreed on #675 (comment 7893996397): "browser export cancellation". Where the application saves to no
    // path, as in the browser, the chosen export goes into the file the save picker gives, through the same checks and with the same
    // report as on the desktop; a cancelled save and a save chosen after the references changed write nothing, the file is released
    // every time, and the revision and its history stay as they were. Export EPUB takes the same picker.
    [ AvaloniaFact( DisplayName = "Reference locator export writes into the save picker's file where there is no path, and a cancelled or outdated save writes nothing" ) ]
    public void ReferenceLocatorBrowserExport()
    {
        var studio = OpenLocatorRevision();
        var session = studio.Session;
        var history = session.HistoryCount;
        var status = studio.GlobalStatus.Text;
        studio.Files.SavePath = ( _, _ ) => throw new InvalidOperationException( "An export without paths asked for a path" );

        string? suggested = null;
        studio.Files.SaveEpubFile = name =>
        {
            suggested = name;
            return Task.FromResult<IPickedFile?>( null );
        };
        OfferedLocators( studio, Export );
        Assert.True( suggested is not null && suggested.EndsWith( EpubFormat.Extension, StringComparison.Ordinal ) && studio.GlobalStatus.Text == status && session.HistoryCount == history,
            $"A cancelled save was not left alone: suggested '{suggested}', status '{studio.GlobalStatus.Text}'" );

        var library = session.Project.References;
        MemoryPickedFile outdated = new( "outdated.epub" );
        studio.Files.SaveEpubFile = _ =>
        {
            session.ChangeReferences( library, library with
            {
                Coordinates = library.Coordinates.RemoveAt( 0 )
            } );
            return Task.FromResult<IPickedFile?>( outdated );
        };
        OfferedLocators( studio, Export );
        Assert.True( outdated is { Writes: 0, Disposed: true } && studio.GlobalStatus.Text == ReferenceUiText.ReferenceLocatorsContextChanged,
            $"A save chosen after the references changed was written or kept: {outdated.Writes} writes, status '{studio.GlobalStatus.Text}'" );
        Execute( studio, "undo" );
        Assert.True( ReferenceEquals( library, session.Project.References ) );
        history = session.HistoryCount;

        MemoryPickedFile copy = new( "references.epub" );
        studio.Files.SaveEpubFile = _ => Task.FromResult<IPickedFile?>( copy );
        OfferedLocators( studio, Export );
        Assert.True( copy is { Writes: 1, Disposed: true }, $"The copy was not written once and released: {copy.Writes} writes" );
        CheckKantAExport( studio, LoadedFrom( copy ), history );

        MemoryPickedFile book = new( "book.epub" );
        studio.Files.SaveEpubFile = _ => Task.FromResult<IPickedFile?>( book );
        Execute( studio, "export" );
        Assert.True( book is { Writes: 1, Disposed: true } && LoadedFrom( book ).GetDocumentSource( "book.xhtml" ) == LocatorSource && ReferenceExport.Read( LoadedFrom( book ) ).IsEmpty,
            "Export EPUB did not write the revision itself into the picker's file" );
        studio.CloseTestSession();
        return;

        static ReferenceLocatorChoice Export( ReferenceLocatorWorkbench _ ) => new( ExportScheme: LocatorKantA.Id, PageList: true );

        static Book LoadedFrom( MemoryPickedFile file )
        {
            var reading = Book.LoadBytesAsync( file.Name, file.Bytes );
            Pump( reading );
            return reading.GetAwaiter().GetResult();
        }
    }

    // #608, #659 and UI-09: a reference export must not overwrite the shared snapshot warning with
    // marker counts when a later edit arrives before the write reports completion.
    [ AvaloniaFact( DisplayName = "Reference locator export keeps the newer draft warning and the original copy" ) ]
    public void ReferenceLocatorExportSnapshot()
    {
        var studio = OpenLocatorRevision();
        var session = studio.Session;
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        const string later = "Later wording";
        var changed = buffer.Draft.Replace( "Refutation", later, StringComparison.Ordinal );
        studio.Files.RevisionBytesWritten = () => session.UpdateDraft( buffer, changed );
        var path = Path.Combine( TempDirectory, "locator-snapshot.epub" );
        Pump( studio.ExportReferencesToAsync( path, LocatorKantA.Id, true ) );
        Assert.True( studio.GlobalStatus.Text == ShellText.ReviewedEPUBSnapshotExportedNewerChangesRemainUnsaved &&
               buffer.Modified && buffer.Draft == changed, "The marker summary hid the newer draft warning: " + studio.GlobalStatus.Text );
        var reading = Book.LoadAsync( path );
        Pump( reading );
        var copy = reading.GetAwaiter().GetResult();
        Assert.True( ReferenceExport.Read( copy ).Length == 2 && !copy.GetDocumentSource( buffer.Path ).Contains( later, StringComparison.Ordinal ),
            "The exported copy lost its markers or included the later draft" );
    }

    // Issue #686 ("persisted status choice"; the record of #608 says "the status bar choice is not saved with the project"): the choice
    // made in the dialog is kept in the project without an Undo step, so a saved and reopened project names the references at the
    // caret without the dialog, and a project saved before the choice names none.
    [ AvaloniaFact( DisplayName = "Reference locators keep the status bar choice with the saved project" ) ]
    public void ReferenceStatusChoiceChecks()
    {
        var studio = OpenLocatorRevision( "transcendental aesthetic" );
        var history = studio.Session.HistoryCount;
        var unchosen = Path.Combine( TempDirectory, "reference-status-unchosen.bookproof" );
        Pump( studio.SaveProjectToAsync( unchosen ) );
        OfferedLocators( studio, offered =>
        {
            offered.ShowStatus = true;
            return null;
        } );
        Assert.True( ReferenceViewChoices.StatusVisible( studio.Session.Project ) && studio.Session.HistoryCount == history, "Choosing the status display was not kept in the project or added an Undo step" );
        var chosen = Path.Combine( TempDirectory, "reference-status-chosen.bookproof" );
        Pump( studio.SaveProjectToAsync( chosen ) );

        var references = UiText.Format( NavigationText.CanonicalReferencePosition, "A341 · B274" );
        Assert.True( !StatusAtIdealism( unchosen ).Contains( references, StringComparison.Ordinal ) && !ReferenceViewChoices.StatusVisible( studio.Session.Project ),
            "A project saved before the choice shows references in the status bar: " + studio.PositionStatus.Text );
        Assert.True( StatusAtIdealism( chosen ).Contains( references, StringComparison.Ordinal ) && ReferenceViewChoices.StatusVisible( studio.Session.Project ),
            "The reopened project did not show the chosen references in the status bar: " + studio.PositionStatus.Text );
        studio.CloseTestSession();
        return;

        string StatusAtIdealism( string project )
        {
            Pump( studio.LoadProjectLiveAsync( project ) );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Select( LocatorSource.IndexOf( "idealism", StringComparison.Ordinal ), 0 );
            Dispatcher.UIThread.RunJobs();
            Settle( studio );
            return studio.PositionStatus.Text ?? "";
        }
    }

    // Issue #608 ("Find exact/range locators (including A51/B75), display optional inline/status reference markers, copy a selected
    // quotation with the chosen edition/scheme locator, preserve readable markers ... on export"; "Tests: offline export/reopen, multiple
    // schemes, missing/ambiguous reference, exact text selection"): the native dialog reads the selection's references, copies the exact
    // selected text with its A and B locators, finds a label, a range, an unplaced and a missing label, the command shows a found
    // locator in Code, the optional status bar names the references at the caret beside the printed page, and an export writes an
    // EPUB copy with readable page-break markers and a page list while the revision and its history stay as they were.
    [ AvaloniaFact( DisplayName = "Reference locators find labels and ranges, copy a quotation with its locators, show references in the status bar and export them" ) ]
    public void ReferenceLocatorChecks()
    {
        var empty = OpenRevisionSource( LocatorSource );
        Assert.True( empty.SearchCommandsFor( UiText.ReferenceLocatorsTitle ).Single( match => match.Id == "reference-locators" ).DisabledReason == ReferenceUiText.ReferenceLocatorsNoSchemes,
            "Reference locators were offered without a reference scheme" );
        empty.CloseTestSession();

        var studio = OpenLocatorRevision( "transcendental aesthetic" );
        var session = studio.Session;
        var history = session.HistoryCount;
        var clipboard = ( ScriptedClipboard ) studio.ClipboardService;
        clipboard.Written.Clear();
        var workbench = OfferedLocators( studio );
        var dialog = new DialogViewWindow( new ReferenceLocatorDialog( UiText.ReferenceLocatorsTitle, workbench ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var summary = Find<TextBlock>( dialog, "ReferenceLocatorSummary" );
        var quotation = Find<TextBlock>( dialog, "ReferenceLocatorQuotation" );
        var both = UiText.Format( ReferenceUiText.ReferenceQuotationFormat, "transcendental aesthetic", "A19; B33" );
        Assert.True( summary.Text == UiText.Format( ReferenceUiText.ReferenceLocatorAtSelection, "A19 · B33" ) && quotation.Text == both,
            $"The dialog did not show the selection's references and quotation: {summary.Text} / {quotation.Text}" );

        Find<ComboBox>( dialog, "ReferenceLocatorScheme" ).SelectedIndex = 1;
        Click( "ReferenceLocatorCopy" );
        Pump( () => ViewOf<ReferenceLocatorDialog>( dialog ).Copying );
        var copied = UiText.Format( ReferenceUiText.ReferenceQuotationFormat, "transcendental aesthetic", "A19" );
        Assert.True( clipboard.Written.SequenceEqual( [ copied ] ) && Find<TextBlock>( dialog, "ReferenceLocatorStatus" ).Text == UiText.Format( ReferenceUiText.ReferenceQuotationCopied, copied ),
            "The quotation was not copied with the chosen scheme's locator" );

        Assert.True( Search( "A341" ).SequenceEqual( [ UiText.Format( ReferenceUiText.ReferenceLocatorFound, "Kant A", "A341", "Of the paralogisms", "book.xhtml" ) ] ), "A341 was not found" );
        Find<ComboBox>( dialog, "ReferenceLocatorScheme" ).SelectedIndex = 0;
        Assert.True( Search( "B33–274" ).SequenceEqual( [ UiText.Format( ReferenceUiText.ReferenceLocatorFound, "Kant B", "B33–274", "The transcendental", "book.xhtml" ) ] ) &&
            summary.Text == UiText.Format( ReferenceUiText.ReferenceLocatorSummary, 1, 0, 0, 0, 0 ),
            "The B range was not found in all schemes" );
        Assert.True( Search( "B275" ).SequenceEqual( [ UiText.Format( ReferenceUiText.ReferenceLocatorUnresolved, "Kant B", "B275", 1 ) ] ) &&
            Search( "A999" ).SequenceEqual( [ UiText.Format( ReferenceUiText.ReferenceLocatorMissing, "Kant A", "A999" ) ] ) && !Find<Button>( dialog, "ReferenceLocatorShow" ).IsEnabled,
            "An unplaced or missing label was not reported or could be shown" );
        Assert.True( Search( "zz" ).Length == 0 && summary.Text == UiText.Format( ReferenceUiText.ReferenceLocatorNoScheme, "zz" ), "Text no scheme reads was looked up" );
        dialog.Close();
        Assert.True( session.HistoryCount == history && clipboard.Written.Count == 1, "Searching or previewing changed the project" );

        // The command shows a found locator's text in Code and reports it.
        OfferedLocators( studio,
            offered =>
        {
            var found = offered.SearchAsync( "A341", LocatorKantA.Id );
            Pump( found );
            return found.GetAwaiter().GetResult().Rows.Single() is { Start: { } start } row ? new( start, row.End, "A341" ) : null;
        } );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( editor.SelectedText.StartsWith( "Of the paralogisms", StringComparison.Ordinal ) && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.ReferenceLocatorShown, "A341", "book.xhtml" ),
            $"The found locator was not shown in Code: '{editor.SelectedText}' {studio.GlobalStatus.Text}" );

        // The optional status display names the canonical references at the caret, apart from the printed page.
        OfferedLocators( studio, offered =>
        {
            offered.ShowStatus = true;
            return null;
        } );
        editor.Select( LocatorSource.IndexOf( "idealism", StringComparison.Ordinal ), 0 );
        Dispatcher.UIThread.RunJobs();
        Settle( studio );
        Assert.True( ReferenceViewChoices.StatusVisible( studio.Session.Project ) && studio.PositionStatus.Text!.Contains( UiText.Format( NavigationText.CanonicalReferencePosition, "A341 · B274" ), StringComparison.Ordinal ) &&
            studio.PositionStatus.Text.Contains( UiText.Format( ControlsText.PdfPositionLabel, NavigationText.PrintedLabelUnknown ), StringComparison.Ordinal ),
            "The status bar did not show the canonical references beside the printed page: " + studio.PositionStatus.Text );

        // An export writes a separate copy with readable markers and the A pagination as its page list; the revision stays as it was.
        var destination = Path.Combine( TempDirectory, "references.epub" );
        Pump( studio.ExportReferencesToAsync( destination, LocatorKantA.Id, true ) );
        var reading = Book.LoadAsync( destination );
        Pump( reading );
        CheckKantAExport( studio, reading.GetAwaiter().GetResult(), history );
        studio.CloseTestSession();
        return;

        string[] Search( string text )
        {
            Find<TextBox>( dialog, "ReferenceLocatorText" ).Text = text;
            Click( "ReferenceLocatorFind" );
            Pump( () => ViewOf<ReferenceLocatorDialog>( dialog ).Searching );
            return [ .. Find<ListBox>( dialog, "ReferenceLocatorResults" ).Items.Select( row => row!.ToString()! ) ];
        }

        void Click( string name ) => Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
    }

    // Issue #608 (native GUI entry, captures await a person's approval): the reference locators dialog with a selection quoted in both
    // editions and a range found, rendered in every application theme.
    internal void CaptureReferenceLocators( GuiCaptureReport report )
    {
        var studio = OpenLocatorRevision( "transcendental aesthetic" );
        var workbench = OfferedLocators( studio );
        CaptureDialogInEachTheme( studio,
            report,
            "reference-locators",
            () =>
        {
            var dialog = new DialogViewWindow( new ReferenceLocatorDialog( UiText.ReferenceLocatorsTitle, workbench ) );
            return ShowSearched( studio, dialog, "ReferenceLocatorText", "A19–341", "ReferenceLocatorFind", () => ViewOf<ReferenceLocatorDialog>( dialog ).Searching );
        } );
    }
}
