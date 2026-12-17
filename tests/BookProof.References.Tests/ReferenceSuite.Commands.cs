using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #394, #646 and #659. The Original and PDF are read-only even before the first buffer opens.
    [ Fact( DisplayName = "Refresh requires the active revision without allocating a source buffer or assuming a provider" ) ]
    public async Task ActiveRevision()
    {
        var session = new EditingSession();
        var commands = new OfflineCommands( session );
        Assert.True( commands.Unavailable( "refresh-citations" ) == "sr OpenARevisionEPUBFirst" );
        session.SetBook( BookSide.Revision, await CitationBook() );
        Assert.True( commands.Unavailable( "refresh-citations" ) is null );
        session.SetBook( BookSide.Original, await CitationBook() );
        Assert.True( commands.Unavailable( "refresh-citations" ) == ReferenceUiText.RefreshCitationsRevisionOnly );
        session.Workspace.ActiveSide = BookSide.Revision;
        commands.Pdf = true;
        Assert.True( commands.Unavailable( "refresh-citations" ) == ReferenceUiText.RefreshCitationsRevisionOnly );
        Assert.True( session.Buffers.Count == 0 );
        commands.Current = null;
        foreach ( var id in commands.Ids )
        {
            Assert.True( commands.Unavailable( id ) == "sr WorkspaceNotIncluded", id );
        }
    }

    // #386, #388, #393, #467 and #646. Use real project records and respect both caret and whole-book placement.
    [ Fact( DisplayName = "Offline references keep live selection and library guards and await the chosen command" ) ]
    public async Task OfflineCommandAvailability()
    {
        var ( session, library ) = await StyledCitationSession();
        var commands = new OfflineCommands( session );
        Assert.True( commands.Ids.Count == 13 && !commands.Ids.Contains( "citation-library" ) );
        Assert.True( commands.Unavailable( "import-references" ) is null );
        Assert.True( new OfflineCommands( session, true ).Unavailable( "import-references" ) == ReferenceUiText.ReferenceImportDesktopOnly );
        Assert.True( commands.Unavailable( "reference-usage" ) is null );
        Assert.True( commands.Unavailable( "add-citation" ) is null );
        Assert.True( commands.Unavailable( "source-coordinates" ) == "pdf" );
        Assert.True( commands.Unavailable( "compare-editions" ) == ReferenceUiText.ReferenceLocatorsNoSchemes );
        commands.EditorError = "selection";
        Assert.True( commands.Unavailable( "edit-citation" ) == "selection" && commands.Unavailable( "link-citation" ) == "selection" );
        Assert.True( commands.Unavailable( "insert-bibliography" ) == "selection" && commands.Unavailable( "unlink-citations" ) is null );
        session.ChangeCitations( library, library with
        {
            Bibliography = new( "Sources", Placement: BibliographyPlacement.EndOfBook )
        } );
        Assert.True( commands.Unavailable( "insert-bibliography" ) is null );
        var pending = commands.Run( "insert-bibliography" );
        Assert.True( !pending.IsCompleted && commands.Calls is [ "bibliography" ] );
        commands.Ready.SetResult();
        await pending;
        commands.EditorError = null;
        commands.Current = new EditingSession();
        commands.Current.SetBook( BookSide.Revision, await CitationBook() );
        Assert.True( commands.Unavailable( "reference-usage" ) == ReferenceUiText.ImportABibliographicLibraryFirst );
        Assert.True( commands.Unavailable( "add-citation" ) == ReferenceUiText.ImportABibliographicLibraryFirst );
        Assert.True( commands.Unavailable( "edit-citation" ) == ReferenceUiText.NoLinkedCitations );
        Assert.True( commands.Unavailable( "insert-bibliography" ) == ReferenceUiText.BibliographyNeedsRecords );
    }

    private sealed class OfflineCommands
    {
        private readonly Dictionary<string, ( Func<Task> Execute, Func<string?> Unavailable )> _bindings = new( StringComparer.Ordinal );

        internal EditingSession? Current { get; set; }
        internal bool Pdf { get; set; }
        internal string? EditorError { get; set; }
        internal List<string> Calls { get; } = [];
        internal TaskCompletionSource Ready { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        internal IReadOnlyCollection<string> Ids => _bindings.Keys;

        internal OfflineCommands( EditingSession session, bool browser = false )
        {
            Current = session;
            ReferenceCommandBindings commands = new( () => Current, () => EditorError, () => "pdf", () => Pdf, browser, key => "sr " + key );
            commands.RegisterLibrary( Register, Call( "import" ), Call( "add" ), Call( "link" ) );
            commands.RegisterTools( Register,
                new( Call( "usage" ), Call( "coordinates" ), Call( "locators" ), Call( "compare" ) ),
                new( Call( "unlink" ), Call( "edit" ), Call( "style" ), Call( "bibliography" ), Call( "settings" ), Call( "refresh" ) ) );
        }

        internal string? Unavailable( string id ) => _bindings[ id ].Unavailable();

        internal Task Run( string id ) => _bindings[ id ].Execute();

        private void Register( string id, Func<Task> action, Func<string?> unavailable ) => _bindings.Add( id, ( action, unavailable ) );

        private Func<Task> Call( string name ) => () =>
        {
            Calls.Add( name );
            return Ready.Task;
        };
    }
}
