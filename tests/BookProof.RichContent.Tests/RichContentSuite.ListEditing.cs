using System.Xml.Linq;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Core;
using Vipl.BookProof.RichContent.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    // #646 and c6cc7615. A range ending at offset zero excludes the next paragraph even when dragged backwards.
    [ Fact( DisplayName = "List toggles distinguish plain, mixed and reversed ranges at a paragraph boundary" ) ]
    public void ListToggles()
    {
        using DesignDocument document = new( "<html xmlns='http://www.w3.org/1999/xhtml'><body><ul><li>A</li></ul><ol><li>B</li></ol><p>C</p></body></html>" );
        var first = At( 0 );
        var second = At( 1 );
        var plain = At( 2 );
        Assert.True( Read( first, second ) == new ListSelectionState( true, false, true ) );
        Assert.True( Read( second, first ) == Read( first, second ) );
        Assert.True( Read( plain, second ) == new ListSelectionState( false, true, true ) );
        Assert.True( Read( first, plain ) == new ListSelectionState( null, null, true ) );
        Assert.True( Read( At( 2, 1 ), second ) == new ListSelectionState( false, null, false ) );
        Assert.True( Read( plain, plain ) == ListSelectionState.Empty );
        Assert.True( Read( first, At( 3 ) ) == ListSelectionState.Empty );
        Assert.True( Read( first, second with
        {
            Path = "other.xhtml"
        } ) == ListSelectionState.Empty );
        return;
        ListSelectionState Read( DocumentLocation anchor, DocumentLocation active ) => ListSelectionState.Read( document, new( anchor, active ) );
        static DocumentLocation At( int index, int offset = 0 ) => new( BookSide.Revision, Chapter, TextOffset: offset )
        {
            BlockIndex = index
        };
    }

    // #646 and #471. Preserve the order and icons from 6eec3d85 and check refusals again after the palette opens. Each command
    // changes the list by its own operation, and the toggles follow the list at the caret.
    [ Fact( DisplayName = "Nesting follows the current selection and list creation respects the active profile" ) ]
    public async Task Nesting()
    {
        using var workspace = await WorkspaceAsync( "<p>Plain</p><ol><li><p>One</p><ul><li>Nested</li></ul></li><li>Two</li></ol>" );
        var router = workspace.Router;
        Assert.True( ListCommands.Definitions is [ ( "list", "BulletedList", "list" ), ( "ordered-list", "NumberedList", "ordered-list" ), ( "indent-list", "IndentListItems", "indent" ), ( "outdent-list", "OutdentListItems", "outdent" ) ] );
        Assert.False( router.HasHandler( "indent-list-more" ) );
        workspace.Select( "Plain" );
        await workspace.AssertReadOnlyAsync( [ .. ListCommands.Definitions.Select( entry => entry.Id ) ] );
        workspace.ElementRefusal = tags => tags is [ "ol", "li" ] ? "Profile" : null;
        Assert.Null( router.Unavailable( "list" ) );
        Assert.Equal( "Profile", await router.ExecuteAsync( "ordered-list" ) );
        Assert.Equal( BlockEditingErrors.SelectListItemsToChangeNesting, await router.ExecuteAsync( "indent-list" ) );
        Assert.Empty( workspace.Shown() );
        workspace.ElementRefusal = _ => null;
        var source = workspace.Buffer.Draft;
        foreach ( var ( id, at, operation, bulleted, numbered ) in new[]
        {
            ( "list", "Plain", ListEdit.Unordered, false, false ),
            ( "ordered-list", "Plain", ListEdit.Ordered, false, false ),
            ( "indent-list", "Two", ListEdit.Indent, false, true ),
            ( "outdent-list", "Nested", ListEdit.Outdent, true, false )
        } )
        {
            workspace.Select( at );
            workspace.Commands.ShowLists();
            Assert.Equal( ( at, bulleted, numbered ), ( at, workspace.Toggles[ "list" ], workspace.Toggles[ "ordered-list" ] ) );
            var expected = SourceLists.Apply( source, workspace.Anchor, workspace.Active, operation, TestContext.Current.CancellationToken );
            Assert.Null( await router.ExecuteAsync( id ) );
            Assert.Equal( expected.Text, workspace.Buffer.Draft );
            Assert.Equal( [ RichContentText.ListStructureUpdatedDraft ], workspace.Shown() );
            Assert.True( workspace.Session.UndoDraft( workspace.Buffer ) );
        }

        workspace.Select( "Plain" );
        Assert.Equal( BlockEditingErrors.SelectListItemsToChangeNesting, await router.ExecuteAsync( "outdent-list" ) );
        Assert.Equal( source, workspace.Buffer.Draft );
    }

    // #646 and 6eec3d85. A list keeps the inline text and the direction of the selection, which Design shows again. Whose edit it is
    // belongs to SourceEditingSuite.EditOwnership.
    [ Fact( DisplayName = "A list edit keeps inline text and the direction of the selection" ) ]
    public async Task PreparedListEdit()
    {
        using var workspace = await WorkspaceAsync( "<p>First</p><p><em>Second</em></p>" );
        workspace.Select( "Second", "First" );
        Assert.Null( await workspace.Router.ExecuteAsync( "ordered-list" ) );
        XNamespace html = XmlNamespaces.Xhtml;
        var draft = workspace.Buffer.Draft;
        var list = XDocument.Parse( draft ).Descendants( html + "ol" ).Single();
        var items = list.Elements( html + "li" ).ToArray();
        Assert.True( items is [ { Value: "First" }, { Value: "Second" } ] );
        Assert.Equal( "Second", items[ 1 ].Descendants( html + "em" ).Single().Value );
        Assert.True( workspace.Anchor > workspace.Active && workspace.Active == OffsetOf( draft, "First" ) + 1 );
        Assert.Equal( [ RichContentText.ListStructureUpdatedDraft, "range" ], workspace.Shown() );
    }
}
