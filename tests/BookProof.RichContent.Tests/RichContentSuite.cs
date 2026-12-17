using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Notes;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite : BookFixtureSuite
{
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
        var ( session, buffer ) = await OpenChapterAsync( "<p>First passage</p>" );
        var before = buffer.Draft;
        var offset = before.IndexOf( "passage", StringComparison.Ordinal );
        var current = true;
        string? status = null;
        ApparatusEdits edit = new( session, buffer, offset, offset, () => current, message => status = message, ( _, _ ) => throw new CheckFailedException( "A stale note was applied" ), CancellationToken.None );
        await edit.EditNoteAsync( false,
            ( target, _ ) =>
        {
            Assert.True( target is { Existing: false, ReferencePath: Chapter } );
            current = false;
            return Task.FromResult<FootnoteEdit?>( new( "1", "Note" ) );
        } );
        Assert.True( status == RichContentText.FootnoteEditContextChanged );
        Assert.True( buffer.Draft == before && !buffer.Modified && !session.CanUndo );
    }

    // #646 and #471 (3b1c0de4). Each table command has one stable operation shared by the picker and palette.
    [ Fact( DisplayName = "Only insert is offered for a new table and an existing table defaults to adding a row" ) ]
    public void NewTableCommands()
    {
        var actions = TableCommands.Actions;
        Assert.True( actions.Length == 12 && actions.Select( action => action.Id ).Distinct().Count() == actions.Length );
        Assert.True( actions.Select( action => action.Operation ).SequenceEqual( Enum.GetValues<TableOperation>() ) );
        Assert.True( actions.Single( action => action.OfferedInDialog( false ) ).Id == "insert-table" );
        var existing = actions.Where( action => action.OfferedInDialog( true ) ).ToArray();
        Assert.True( existing.Length == 10 && existing.All( action => action.Operation is not ( TableOperation.Insert or TableOperation.MergeCells ) ) );
        Assert.True( TableCommands.InitialOperation( false, TableOperation.Insert ) == TableOperation.Insert );
        Assert.True( TableCommands.InitialOperation( true, TableOperation.Insert ) == TableOperation.RowBelow );
        Assert.True( TableCommands.InitialOperation( true, TableOperation.Caption ) == TableOperation.Caption );
    }

    // #646. On b943f0c7 the palette offered row operations on plain text while the Inspector hid them.
    [ Fact( DisplayName = "Exact handlers follow the current view and reject table actions outside a writable selection" ) ]
    public async Task ActiveViewHandlers()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new RichContentModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( factory, session );
        RichContentSession? view = null;
        var inTable = false;
        string? refusal = null;
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        TableCommands commands = new( () => view, () => refusal, () => inTable, key => "sr " + key );
        List<TableOperation> dialogs = [];
        List<TableOperation> changes = [];
        var ids = commands.Register( router,
            command =>
        {
            dialogs.Add( command.Operation );
            return Task.CompletedTask;
        },
            edit =>
        {
            changes.Add( edit.Command.Operation );
            return Task.CompletedTask;
        } );
        Assert.True( ids.SequenceEqual( TableCommands.Actions.Select( action => action.Id ) ) );
        Assert.True( !router.HasHandler( "table-unknown" ) && ids.All( id => router.Unavailable( id ) == "sr WorkspaceNotIncluded" ) );
        view = scope.Find<RichContentSession>();
        Assert.True( await router.ExecuteAsync( "insert-table" ) is null && dialogs is [ TableOperation.Insert ] );
        foreach ( var id in ids.Skip( 1 ) )
        {
            Assert.True( await router.ExecuteAsync( id ) == "sr SelectMatchingDocumentObject" );
        }

        Assert.True( changes.Count == 0 && dialogs.Count == 1 );
        inTable = true;
        refusal = "ReadOnly";
        Assert.True( ids.All( id => router.Unavailable( id ) == refusal ) );
        refusal = null;
        foreach ( var id in ids.Skip( 1 ) )
        {
            Assert.True( await router.ExecuteAsync( id ) is null );
        }

        Assert.True( dialogs is [ TableOperation.Insert, TableOperation.Caption ] );
        Assert.True( changes.SequenceEqual( TableCommands.Actions.Where( action => !action.OpensDialog ).Select( action => action.Operation ) ) );
    }

    // #646 and #648. The Core table transform preserves identities and source offsets while the view owns adoption.
    [ Fact( DisplayName = "An edit belongs to the captured revision and cannot be adopted by a successor window" ) ]
    public async Task RevisionOwnership()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new RichContentModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var ( session, buffer ) = await OpenChapterAsync( Cells );
        var source = buffer.Draft;
        var caret = OffsetOf( source, "Alpha" ) + 2;
        using var first = new SessionScope<EditingSession>( factory, session );
        using var second = new SessionScope<EditingSession>( factory, session );
        var old = await Capture( first );
        var current = await Capture( second );
        Assert.True( old.IsCurrent() && current.IsCurrent() );
        first.Dispose();
        Assert.True( !old.IsCurrent() && current.IsCurrent() );
        var result = current.Apply( source, caret, caret, CancellationToken.None );
        var cell = XDocument.Parse( result.Text ).Descendants().Single( item => item.Attribute( "id" )?.Value == "cell" );
        Assert.True( cell.Value == "Alpha"
            && SourceTables.Describe( result.Text, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken ) is { Existing: true, Rows: 2, Columns: 2 } );
        Assert.True( source == buffer.Draft && !session.CanUndo );
        session.UpdateDraft( buffer, source.Replace( "Beta", "Later", StringComparison.Ordinal ) );
        Assert.True( !current.IsCurrent() && !session.CanUndo );
    }

    private static async Task<TableTransform> Capture( SessionScope<EditingSession> scope )
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        TableCommands commands = new( scope.Find<RichContentSession>, () => null, () => true, key => key );
        TableTransform? captured = null;
        commands.Register( router, _ => throw new InvalidOperationException(), edit =>
        {
            captured = edit;
            return Task.CompletedTask;
        } );
        Assert.True( await router.ExecuteAsync( "table-row-below" ) is null );
        return captured!;
    }
}
