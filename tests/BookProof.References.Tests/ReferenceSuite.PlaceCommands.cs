using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// Issue #467 ("current caret and existing citation actions", "preserve original text on unlink", "Test ... citation editing/Undo").
// The Sources pane names a record or a citation by its ID and starts the citation commands of #388, #389 and #395 for it.
public sealed partial class ReferenceSuite
{
    // The citation that is edited is the one the pane names, wherever the caret is. Its link is one Undo step and no text changes.
    [ Fact( DisplayName = "A citation named by its ID is edited and unlinked away from the caret, each as one Undo step that keeps the text" ) ]
    public async Task CommandsByCitation()
    {
        var ( session, library ) = await StyledCitationSession();
        var ( book, history, edited ) = ( session.Project.After, session.HistoryCount, library.Occurrences[ 0 ] );
        var caret = session.Open( BookSide.Revision, "a.xhtml" );
        CommandWorkspace workspace = new( session );
        workspace.Select( caret.Path, 0, 0 );
        CitationItem[]? answer = null;
        List<object> shown = [];
        CitationCommands<object> commands = new( workspace, new ScriptedDialogs( occurrence =>
        {
            shown.Add( occurrence );
            return answer;
        } ), new( new LocalStore() ) );
        await commands.EditAsync( edited.Id );
        Assert.Equal( ( history, 0 ), ( session.HistoryCount, workspace.Shown().Length ) );

        answer = [ new( ZicRecord, "page", "44" ) ];
        await commands.EditAsync( edited.Id );
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationEdited, edited.Anchor.Text, 1 ) ], workspace.Shown() );
        Assert.Equal( edited with
        {
            Items = [ .. answer ]
        }, session.Project.Citations.Occurrences[ 0 ] );
        await UndoAssociationsAsync( session, library );
        Assert.Equal( [ edited, edited ], shown );

        await commands.UnlinkAsync( edited.Id );
        Assert.Equal( [ "commands", Reported( ReferenceUiText.CitationsUnlinked, 1 ) ], workspace.Shown() );
        Assert.Equal( library.Occurrences.Skip( 1 ), session.Project.Citations.Occurrences );
        Assert.True( session.HistoryCount == history + 1 && ReferenceEquals( session.Project.After, book ) && !caret.Modified );
        await UndoAssociationsAsync( session, library );
    }

    // A citation that another command removed since the pane listed it, a closed workspace and a file that is being written change nothing.
    [ Fact( DisplayName = "A citation that is gone is neither edited nor unlinked, and no citation changes while a file is written" ) ]
    public async Task CommandsForAMissingCitation()
    {
        var ( session, library ) = await StyledCitationSession();
        var version = session.ChangeVersion;
        CommandWorkspace workspace = new( session );
        CitationCommands<object> commands = new( workspace, ScriptedDialogs.None, new( new LocalStore() ) );
        foreach ( var command in new Func<Guid, Task>[] { commands.EditAsync, commands.UnlinkAsync } )
        {
            await command( Guid.NewGuid() );
            Assert.Equal( [ "report " + ReferenceUiText.ReferenceUsageContextChanged ], workspace.Shown() );
            workspace.Writing = true;
            await command( library.Occurrences[ 0 ].Id );
            ( workspace.Writing, workspace.Closed ) = ( false, true );
            await command( library.Occurrences[ 0 ].Id );
            workspace.Closed = false;
            Assert.Empty( workspace.Shown() );
        }

        Assert.Equal( version, session.ChangeVersion );
    }

    // The commands of the pane need a revision and a library, but no caret at a citation. Only a new citation is written at the caret.
    [ Fact( DisplayName = "The commands of the Sources pane are offered without a citation at the caret and get the ID after their prefix" ) ]
    public async Task PlaceBindings()
    {
        var ( session, library ) = await StyledCitationSession();
        EditingSession current = new();
        var editor = "no editor";
        Dictionary<string, ( Func<string, Task> Run, Func<string?> Unavailable )> places = new( StringComparer.Ordinal );
        List<string> calls = [];
        new ReferenceCommandBindings( () => current, () => editor, () => null, () => false, false, key => key ).RegisterPlaces(
            ( prefix, action, unavailable ) => places.Add( prefix, ( action, unavailable ) ),
            new( place => Call( "open " + place ),
                source => Call( "cite " + source ),
                citation => Call( $"edit {citation}" ),
                citation => Call( $"unlink {citation}" ) ) );
        const string noRevision = "OpenARevisionEPUBFirst";
        Assert.Equal<IEnumerable<string?>>( [ noRevision, editor, noRevision, noRevision ], Reasons() );
        current.SetBook( BookSide.Revision, session.Project.After! );
        editor = null;
        var noLibrary = ReferenceUiText.ImportABibliographicLibraryFirst;
        Assert.Equal<IEnumerable<string?>>( [ noLibrary, noLibrary, ReferenceUiText.NoLinkedCitations, ReferenceUiText.NoLinkedCitations ], Reasons() );
        ( current, editor ) = ( session, "no caret in the text" );
        Assert.Equal<IEnumerable<string?>>( [ null, editor, null, null ], Reasons() );
        var ( record, occurrence ) = ( CslItemData.IdOf( ZicRecord ), library.Occurrences[ 0 ].Id );
        await RunAsync( ReferenceCommandBindings.UsagePrefix, ReferenceCommandBindings.BibliographyPlace );
        await RunAsync( ReferenceCommandBindings.AddPrefix, record );
        await RunAsync( ReferenceCommandBindings.EditPrefix, occurrence.ToString() );
        await RunAsync( ReferenceCommandBindings.UnlinkPrefix, occurrence.ToString() );
        Assert.Equal( [ "open bibliography", "cite " + record, $"edit {occurrence}", $"unlink {occurrence}" ], calls );
        return;

        string?[] Reasons() =>
        [
            places[ ReferenceCommandBindings.UsagePrefix ].Unavailable(),
            places[ ReferenceCommandBindings.AddPrefix ].Unavailable(),
            places[ ReferenceCommandBindings.EditPrefix ].Unavailable(),
            places[ ReferenceCommandBindings.UnlinkPrefix ].Unavailable()
        ];

        Task RunAsync( string prefix, string id ) => places[ prefix ].Run( prefix + id );

        Task Call( string call )
        {
            calls.Add( call );
            return Task.CompletedTask;
        }
    }

    // #388 and #467. The dialog of a new citation starts with the record the pane names, so one press inserts it. Without a record it
    // starts empty, as the ribbon command opens it.
    [ AvaloniaFact( DisplayName = "A new citation cites the record chosen in the Sources pane from the start" ) ]
    public async Task PresetCitation()
    {
        Application.Current!.Styles.AddRange( [ new StudioMetrics(), new ReferencesModule().CreateStyles() ] );
        var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, InsertionParagraph ) );
        var caret = OffsetOf( buffer.Draft, " this" );
        var record = RecordKeys( session )[ 1 ];
        CommandWorkspace workspace = new( session );
        workspace.Select( buffer.Path, caret, caret );
        ScriptedDialogs dialogs = new( _ => null );
        CitationCommands<object> commands = new( workspace, dialogs, new( new LocalStore() ) );
        await commands.AddAsync( CslItemData.IdOf( record ) );
        Assert.Equal( CslItemData.IdOf( record ), dialogs.Preset );
        await commands.AddAsync();
        Assert.Null( dialogs.Preset );

        var context = DescribeInsertion( session, buffer, caret, caret );
        Assert.Equal( ( "", false ), Open( null ) );
        var expected = context.Preview( [ new( record ) ], ct: TestContext.Current.CancellationToken ).Text;
        Assert.Contains( "Petrović", expected, StringComparison.Ordinal );
        Assert.Equal( ( expected, true ), Open( CslItemData.IdOf( record ) ) );
        return;

        ( string Rendered, bool Insert ) Open( string? source )
        {
            CitationInsertDialog dialog = new( "New citation", context, source );
            var window = ViewTestHost.Show( dialog, dialog.Names );
            var preview = dialog.Names.Find<TextBlock>( "CitationInsertPreview" )!.Text!;
            var insert = dialog.Names.Find<Button>( "CitationInsertApply" )!.IsEnabled;
            window.Close();
            return ( insert ? preview : "", insert );
        }
    }
}
