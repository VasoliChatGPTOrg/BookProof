using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// #581 (TD-28). The commands that lead to cited and canonical places, as the window ran them before they moved into the module.
public sealed partial class ReferenceSuite
{
    // #467 and #659. The place that the Sources pane names opens with its cited text selected, or as its element when markup splits the
    // text. A citation whose text is gone, or that was unlinked meanwhile, opens nothing and says so.
    [ Fact( DisplayName = "Reference usage opens the chosen place and reports it" ) ]
    public async Task UsageCommand()
    {
        var ( session, library ) = await StyledCitationSession();
        CommandWorkspace workspace = new( session );
        var commands = Navigation( workspace );
        await commands.OpenPlaceAsync( library.Occurrences[ 1 ].Id.ToString() );
        Assert.Equal( [ "reveal Revision (Nikolić 2020)", Reported( ReferenceUiText.ReferenceUsageOpened, "a.xhtml" ) ], workspace.Shown() );

        await RemoveParagraphAsync( session, "a.xhtml", "Drugo (Nikolić 2020)" );
        foreach ( var place in new[] { library.Occurrences[ 1 ].Id, Guid.NewGuid() } )
        {
            await commands.OpenPlaceAsync( place.ToString() );
            Assert.Equal( [ "report " + ReferenceUiText.ReferenceUsageContextChanged ], workspace.Shown() );
        }

        const string split = "<p id='a1'>Prvo (Žić <i>2024</i>)</p>";
        workspace.Session = new( new()
        {
            After = await ChapterBook( ( "a.xhtml", split ) )
        } );
        workspace.Session.ChangeCitations( workspace.Session.Project.Citations, library with
        {
            Occurrences = [ library.Occurrences[ 2 ] ]
        } );
        await commands.OpenPlaceAsync( library.Occurrences[ 2 ].Id.ToString() );
        Assert.Equal( [ "reveal Revision " + split, Reported( ReferenceUiText.ReferenceUsageOpened, "a.xhtml" ) ], workspace.Shown() );
    }

    // #467 ("notes/index/bibliography", "Exact anchor selection and navigation") and #392. The generated bibliography opens as its own
    // section, so an edit that is not applied yet does not move the place. A book without one opens nothing.
    [ Fact( DisplayName = "Reference usage opens the generated bibliography by its section, and only for the revision it was found in" ) ]
    public async Task BibliographyPlaceCommand()
    {
        var ( session, _ ) = await StyledCitationSession();
        CommandWorkspace workspace = new( session );
        var commands = Navigation( workspace );
        await commands.OpenPlaceAsync( ReferenceCommandBindings.BibliographyPlace );
        Assert.Equal( [ "report " + ReferenceUiText.ReferenceUsageNoBibliography ], workspace.Shown() );

        var path = await PlaceSourcesAsync( session );
        var element = BibliographyGeneration.PlaceIn( session.Project.After!, TestContext.Current.CancellationToken )?.ElementId;
        Assert.Contains( $"id=\"{element}\"", session.Project.After!.GetDocumentSource( path ), StringComparison.Ordinal );
        await commands.OpenPlaceAsync( ReferenceCommandBindings.BibliographyPlace );
        Assert.Equal( [ $"open {path}#{element}", Reported( ReferenceUiText.ReferenceUsageBibliographyOpened, path ) ], workspace.Shown() );

        workspace.Meanwhile = () => workspace.Session = new( session.Project );
        await commands.OpenPlaceAsync( ReferenceCommandBindings.BibliographyPlace );
        Assert.Equal( [ $"open {path}#{element}" ], workspace.Shown() );
    }

    // #607, #686 and #659. The dialog needs the scan's text layer, so it opens only when that has been read for the project still
    // shown. It gets the caret of either side, and the chosen label shows its page before its text.
    [ Fact( DisplayName = "Source coordinates open once the scan is read and show the chosen label on its page and in its text" ) ]
    public async Task CoordinateCommand()
    {
        var ( session, _, target ) = await CoordinateNavigation();
        CommandWorkspace workspace = new( session );
        await Navigation( workspace ).ShowSourceCoordinatesAsync();
        Assert.Equal( [ "scan" ], workspace.Shown() );

        workspace.Scan = PrivateScan;
        workspace.Meanwhile = () => workspace.Session = new( session.Project );
        await Navigation( workspace ).ShowSourceCoordinatesAsync();
        Assert.Equal( [ "scan" ], workspace.Shown() );

        workspace.Meanwhile = null;
        workspace.Session = session;
        var chapter = session.Open( BookSide.Revision, LocatorChapterTwo );
        workspace.Select( chapter.Path, 3, 5 );
        await Navigation( workspace,
            shown =>
        {
            var workbench = Assert.IsType<SourceCoordinateWorkbench>( shown );
            Assert.Equal( new( BookSide.Revision, LocatorChapterTwo, chapter.Draft, 5 ), workbench.Caret );
            Assert.True( workbench is { Ocr.Languages: "deu", TextRegions: not null, ScanName: "edition.pdf" } );
            return target.Id;
        } ).ShowSourceCoordinatesAsync();
        Assert.Equal( [ "scan", "commands", "evidence 3", "reveal Revision Erster Absatz", Reported( ReferenceUiText.SourceCoordinatesShown, KantA.Format( target.Label ), 3 ) ],
            workspace.Shown() );
    }

    // #608, #686 and #659. The two view choices of the dialog are kept without an Undo step, and only a changed one redraws.
    [ Fact( DisplayName = "The locator dialog keeps its view choices and shows the chosen place" ) ]
    public async Task LocatorCommand()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
        var chapter = session.Open( BookSide.Revision, LocatorChapterOne );
        var start = OffsetOf( chapter.Draft, "Zweiter Absatz" );
        workspace.Select( chapter.Path, start, start + "Zweiter".Length );
        await Navigation( workspace,
            shown =>
        {
            var workbench = Assert.IsType<ReferenceLocatorWorkbench>( shown );
            Assert.Equal( ( true, false, false ), ( workbench.Prepared, workbench.ShowStatus, workbench.ShowInline ) );
            Assert.Contains( "Zweiter", workbench.Quotation( KantA.Id ).Text, StringComparison.Ordinal );
            ( workbench.ShowStatus, workbench.ShowInline ) = ( true, true );
            return new ReferenceLocatorChoice( new( 0, LocatorChapterOne, start ), new( 0, LocatorChapterOne, start + "Zweiter Absatz".Length ), "A20" );
        } ).ShowLocatorsAsync();
        Assert.Equal( [ "position", "marks", "reveal Revision Zweiter Absatz", Reported( ReferenceUiText.ReferenceLocatorShown, "A20", LocatorChapterOne ) ], workspace.Shown() );
        Assert.True( ReferenceViewChoices.StatusVisible( session.Project ) && ReferenceViewChoices.InlineVisible( session.Project ) );
        Assert.Equal( ( history, version ), ( session.HistoryCount, session.ChangeVersion ) );

        await Navigation( workspace, _ => null ).ShowLocatorsAsync();
        Assert.Equal( [ "position" ], workspace.Shown() );
    }

    // #608, #659 and #686. A choice made for a project that is not shown any more must reach neither project, and a project section
    // of a later version keeps its content and says that the choice was not kept.
    [ Fact( DisplayName = "Locator choices stay with the project they were made for and say when they cannot be kept" ) ]
    public async Task LocatorChoiceOwnership()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        EditingSession replacement = new( new() );
        await Navigation( workspace, shown =>
        {
            ( ( ReferenceLocatorWorkbench ) shown ).ShowStatus = true;
            workspace.Session = replacement;
            return null;
        } ).ShowLocatorsAsync();
        Assert.Empty( workspace.Shown() );
        Assert.False( ReferenceViewChoices.StatusVisible( session.Project ) || ReferenceViewChoices.StatusVisible( replacement.Project ) );

        workspace.Session = session;
        Assert.True( session.Project.TryWriteModule( ReferenceViewSection, 0, new( 2, JsonElement.Parse( "{}" ) ) ) );
        await Navigation( workspace, shown =>
        {
            ( ( ReferenceLocatorWorkbench ) shown ).ShowInline = true;
            return null;
        } ).ShowLocatorsAsync();
        Assert.Equal( [ "position", "marks", "report " + ReferenceUiText.ReferenceLocatorInlineNotStored ], workspace.Shown() );
    }

    // #608 and #686. The copy carries the markers of the chosen system, and the file a save picker gave is released when the write
    // is over, also when it failed. A dismissed picker writes nothing.
    [ Fact( DisplayName = "A reference export writes one copy into the chosen file and always releases the file" ) ]
    public async Task ExportCommand()
    {
        var session = await LocatorSession();
        CommandWorkspace workspace = new( session );
        var commands = Navigation( workspace, _ => new ReferenceLocatorChoice( ExportScheme: KantA.Id, PageList: true ) );
        await commands.ShowLocatorsAsync();
        Assert.Equal( [ "position" ], workspace.Shown() );

        PickedCopy file = new();
        workspace.Export = new( "copy.epub",
            async ( copy, report ) =>
        {
            Assert.Null( report() );
            var exported = await Book.LoadBytesAsync( "copy.epub", await copy( session.Project.After! ), ct: TestContext.Current.CancellationToken );
            Assert.All( ReferenceExport.Read( exported ), marker => Assert.Equal( KantA.Id, marker.Scheme ) );
            Assert.False( file.Released );
            workspace.Report( Assert.IsType<string>( report() ) );
        },
            file );
        await commands.ShowLocatorsAsync();
        Assert.True( workspace.Shown() is [ "position", var written ] && written.Contains( KantA.Name, StringComparison.Ordinal ) );
        Assert.True( file.Released );

        PickedCopy unwritable = new();
        workspace.Export = new( "copy.epub", ( _, _ ) => Task.FromException( new IOException( "disk full" ) ), unwritable );
        Assert.Equal( "disk full", ( await Assert.ThrowsAsync<IOException>( commands.ShowLocatorsAsync ) ).Message );
        Assert.True( unwritable.Released );
    }

    // #609 and #659. The comparison can change the correspondences, so the commands refresh even when it closes without a match to
    // show. The panes keep their places, and the status lines follow only while the workspace shows the same project.
    [ Fact( DisplayName = "Edition comparison shows each match in its own pane and reports once for the same project" ) ]
    public async Task ComparisonCommand()
    {
        var session = await ComparedSession();
        var choice = await CompareFirstPassage( session );
        CommandWorkspace workspace = new( session )
        {
            Scan = ComparedScan
        };
        await Navigation( workspace, _ => null ).CompareEditionsAsync();
        Assert.Equal( [ "commands" ], workspace.Shown() );

        var commands = Navigation( workspace, _ => choice );
        await commands.CompareEditionsAsync();
        var shown = workspace.Shown();
        Assert.Equal( [ "commands", "page 3", "document", "position" ], shown.Where( line => !line.StartsWith( "select", StringComparison.Ordinal ) ).SkipLast( 1 ) );
        Assert.Equal( 2, shown.Count( line => line.StartsWith( "select", StringComparison.Ordinal ) && line.Contains( "Die transzendentale", StringComparison.Ordinal ) ) );
        Assert.Contains( "A19", shown[ ^ 1 ], StringComparison.Ordinal );

        workspace.Meanwhile = () => workspace.Closed = true;
        await commands.CompareEditionsAsync();
        Assert.Equal( "page 3", workspace.Shown()[ ^ 1 ] );
    }

    /// <summary>Takes the paragraph with this text out of the book as an edit in Code does, so its citation loses its place.</summary>
    private static async Task RemoveParagraphAsync( EditingSession session, string path, string text )
    {
        var buffer = session.Open( BookSide.Revision, path );
        var ( start, end ) = ( buffer.Draft.LastIndexOf( "<p", OffsetOf( buffer.Draft, text ), StringComparison.Ordinal ), OffsetOf( buffer.Draft, text + "</p>" ) + text.Length + "</p>".Length );
        session.UpdateDraft( buffer, buffer.Draft.Remove( start, end - start ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
    }

    /// <summary>Places the generated bibliography after the last chapter and returns its document.</summary>
    private static Task<string> PlaceSourcesAsync( EditingSession session )
    {
        BibliographySettings settings = new( "Izvori", Placement: BibliographyPlacement.EndOfBook );
        return session.PlaceBibliographyAsync( SettingsBibliography( session, settings ), settings.Placement, ct: TestContext.Current.CancellationToken );
    }

    private static ReferenceNavigationCommands<object> Navigation( CommandWorkspace workspace, Func<object, object?>? answer = null ) =>
        new( workspace, answer is null ? ScriptedDialogs.None : new( answer ), new( workspace ) );

    private sealed class PickedCopy : IDisposable
    {
        public bool Released { get; private set; }

        public void Dispose() => Released = true;
    }
}
