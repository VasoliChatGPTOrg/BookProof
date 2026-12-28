using System.Collections.Immutable;
using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.Notes;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite : BookFixtureSuite
{
    // #678. The command may change only the selected range.
    private static void AssertOutsideSelection( string source, int start, int end, string edited )
    {
        Assert.StartsWith( source[ .. start ], edited, StringComparison.Ordinal );
        Assert.EndsWith( source[ end .. ], edited, StringComparison.Ordinal );
    }

    // #675, #709. Before Apply, link and table edits belong to the buffer rather than the book transaction log.
    private static void AssertDraftHistory( EditingSession session, SourceBuffer buffer, string source, string edited )
    {
        Assert.True( session.UndoDraft( buffer ) );
        Assert.Equal( source, buffer.Draft );
        Assert.True( session.RedoDraft( buffer ) );
        Assert.Equal( edited, buffer.Draft );
    }

    // #654, #678. A link or table edit has its own draft history and leaves all other EPUB resources intact.
    private static async Task<Book> RoundTripDraftAsync( EditingSession session, SourceBuffer buffer, string source, string edited,
        IReadOnlyDictionary<string, ImmutableArray<byte>> baseline, string name )
    {
        var book = session.Project.After!;
        session.UpdateDraft( buffer, edited );
        Assert.Null( buffer.Error );
        Assert.Equal( source, book.GetDocumentSource( buffer.Path ) );
        AssertDraftHistory( session, buffer, source, edited );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await ReloadExportAsync( name, session.Project.After!, TestContext.Current.CancellationToken );
        foreach ( var ( path, bytes ) in baseline )
        {
            if ( path != buffer.Path )
            {
                Assert.Equal<byte>( bytes, reloaded.Resources[ path ] );
            }
        }
        return reloaded;
    }

    private const string Chapter = "chapter.xhtml";
    private const string Cells = "<table id='data'><tbody><tr><td id='cell'>Alpha</td><td>Beta</td></tr></tbody></table>";
    // #654 and #678. Each command captures a live draft belonging to its own revision.
    private static async Task<( EditingSession Session, SourceBuffer Buffer )> OpenChapterAsync( string markup )
    {
        var session = RevisionSession( await ChapterBook( ( Chapter, markup ) ) );
        return ( session, session.Open( BookSide.Revision, Chapter ) );
    }

    // #678 and #654, caf1dd50. A note dialog must not apply after the editor selection changes.
    [ Fact( DisplayName = "Moving the selection during footnote confirmation preserves the original source" ) ]
    public async Task StaleNoteSelection()
    {
        using var workspace = await WorkspaceAsync( "<p>First passage</p>" );
        var before = workspace.Buffer.Draft;
        workspace.Select( "passage" );
        workspace.Answer = request =>
        {
            var target = Assert.IsType<SourceFootnoteTarget>( request );
            Assert.True( target is { Existing: false, ReferencePath: Chapter } );
            workspace.Stays = false;
            return new FootnoteEdit( "1", "Note" );
        };
        Assert.Null( await workspace.Router.ExecuteAsync( ApparatusCommands.Footnote ) );
        Assert.Equal( [ "note in " + Chapter, RichContentText.FootnoteEditContextChanged ], workspace.Shown() );
        Assert.True( workspace.Buffer.Draft == before && !workspace.Buffer.Modified && !workspace.Session.CanUndo );
    }

    // #646 and #471 (3b1c0de4). Each table command has one stable operation shared by the picker and palette.
    [ Fact( DisplayName = "Only insert is offered for a new table and an existing table defaults to adding a row" ) ]
    public void NewTableCommands()
    {
        var actions = TableCommands.Actions;
        Assert.True( actions.Length == 12 && actions.Select( action => action.Id ).Distinct().Count() == actions.Length );
        Assert.True( actions.Select( action => action.Operation ).SequenceEqual( Enum.GetValues<TableOperation>() ) );
        Assert.Equal( "insert-table", actions.Single( action => action.OfferedInDialog( false ) ).Id );
        var existing = actions.Where( action => action.OfferedInDialog( true ) ).ToArray();
        Assert.True( existing.Length == 10 && existing.All( action => action.Operation is not ( TableOperation.Insert or TableOperation.MergeCells ) ) );
        Assert.Equal( TableOperation.Insert, TableCommands.InitialOperation( false, TableOperation.Insert ) );
        Assert.Equal( TableOperation.RowBelow, TableCommands.InitialOperation( true, TableOperation.Insert ) );
        Assert.Equal( TableOperation.Caption, TableCommands.InitialOperation( true, TableOperation.Caption ) );
    }

    // #646. On b943f0c7 the palette offered row operations on plain text while the Inspector hid them. Each command changes the table
    // by its own operation in one step of the draft history.
    [ Fact( DisplayName = "Exact handlers follow the current view and reject table actions outside a writable selection" ) ]
    public async Task ActiveViewHandlers()
    {
        using var workspace = await WorkspaceAsync( "<p>Plain</p><table><tbody><tr><td>A</td><td>B</td></tr><tr><td colspan='2'>C</td></tr></tbody></table>" );
        var router = workspace.Router;
        var actions = TableCommands.Actions;
        Assert.False( router.HasHandler( "table-unknown" ) );
        workspace.Select( "Plain" );
        Assert.Null( await router.ExecuteAsync( "insert-table" ) );
        Assert.Equal( [ "table Insert" ], workspace.Shown() );
        foreach ( var action in actions.Skip( 1 ) )
        {
            Assert.Equal( ControlsText.SelectMatchingDocumentObject, await router.ExecuteAsync( action.Id ) );
        }
        Assert.Empty( workspace.Shown() );

        workspace.Select( "A" );
        await workspace.AssertReadOnlyAsync( [ .. actions.Select( action => action.Id ) ] );
        Assert.Null( await router.ExecuteAsync( "table-caption" ) );
        Assert.Equal( [ "table Caption" ], workspace.Shown() );
        var source = workspace.Buffer.Draft;
        foreach ( var action in actions.Where( action => !action.OpensDialog ) )
        {
            workspace.Select( action.Operation == TableOperation.SplitCell ? "C" : "A", action.Operation == TableOperation.MergeCells ? "B" : null );
            var expected = SourceTables.Apply( source, workspace.Anchor, workspace.Active, new( action.Operation ), workspace.Profile, TestContext.Current.CancellationToken );
            Assert.Null( await router.ExecuteAsync( action.Id ) );
            Assert.Equal( expected.Text, workspace.Buffer.Draft );
            Assert.Equal( [ RichContentText.TableUpdatedDraft ], workspace.Shown() );
            Assert.True( workspace.Session.UndoDraft( workspace.Buffer ) );
            Assert.Equal( source, workspace.Buffer.Draft );
        }
    }

    // #646 and #648. The table transform preserves identities and source offsets. Whose edit it is belongs to
    // SourceEditingSuite.EditOwnership.
    [ Fact( DisplayName = "A table command keeps the cells and their identities and leaves the caret in the new table" ) ]
    public async Task TableIdentity()
    {
        using var workspace = await WorkspaceAsync( Cells );
        workspace.Select( "Alpha" );
        Assert.Null( await workspace.Router.ExecuteAsync( "table-row-below" ) );
        var draft = workspace.Buffer.Draft;
        Assert.Equal( "Alpha", XDocument.Parse( draft ).Descendants().Single( item => item.Attribute( "id" )?.Value == "cell" ).Value );
        Assert.True( SourceTables.Describe( draft, workspace.Anchor, workspace.Active, ct: TestContext.Current.CancellationToken ) is { Existing: true, Rows: 2, Columns: 2 } );
    }
}
