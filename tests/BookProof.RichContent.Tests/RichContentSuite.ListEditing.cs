using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Core.Markup;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent.Tests;

internal sealed partial class RichContentSuite
{
    private async Task ListEditing( IServiceScopeFactory factory )
    {
        // #646 and c6cc7615. A range ending at offset zero excludes the next paragraph even when dragged backwards.
        await Test( "List toggles distinguish plain, mixed and reversed ranges at a paragraph boundary",
            () =>
        {
            using DesignDocument document = new( "<html xmlns='http://www.w3.org/1999/xhtml'><body><ul><li>A</li></ul><ol><li>B</li></ol><p>C</p></body></html>" );
            var first = At( 0 );
            var second = At( 1 );
            var plain = At( 2 );
            Check( Read( first, second ) == new ListSelectionState( true, false, true ) );
            Check( Read( second, first ) == Read( first, second ) );
            Check( Read( plain, second ) == new ListSelectionState( false, true, true ) );
            Check( Read( first, plain ) == new ListSelectionState( null, null, true ) );
            Check( Read( At( 2, 1 ), second ) == new ListSelectionState( false, null, false ) );
            Check( Read( plain, plain ) == ListSelectionState.Empty );
            Check( Read( first, At( 3 ) ) == ListSelectionState.Empty );
            Check( Read( first, second with
            {
                Path = "other.xhtml"
            } ) == ListSelectionState.Empty );
            return Task.CompletedTask;

            ListSelectionState Read( DocumentLocation anchor, DocumentLocation active ) =>
                ListSelectionState.Read( document, new( anchor, active ) );

            static DocumentLocation At( int index, int offset = 0 ) => new( BookSide.Revision, Chapter, TextOffset: offset )
            {
                BlockIndex = index
            };
        } );

        // #646 and #471. Preserve the order and icons from 6eec3d85 and check refusals again after the palette opens.
        await Test( "Nesting follows the current selection and list creation respects the active profile",
            async () =>
        {
            using var scope = new SessionScope<EditingSession>( factory, new EditingSession() );
            var items = false;
            var restricted = true;
            string? refusal = null;
            RichContentSession? view = null;
            ListCommands commands = new( () => view, () => refusal, () => items, tags => restricted && tags is [ "ol", "li" ] ? "Profile" : null, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<ListEdit> applied = [];
            var ids = commands.Register( router, edit =>
            {
                applied.Add( edit.Operation );
                return Task.CompletedTask;
            } );
            Check( ListCommands.Definitions is [ ( "list", "BulletedList", "list" ), ( "ordered-list", "NumberedList", "ordered-list" ),
                ( "indent-list", "IndentListItems", "indent" ), ( "outdent-list", "OutdentListItems", "outdent" ) ] );
            Check( ids.SequenceEqual( ListCommands.Definitions.Select( entry => entry.Id ) ) && !router.HasHandler( "indent-list-more" ) );
            Check( ids.All( id => router.Unavailable( id ) == "sr WorkspaceNotIncluded" ) );
            view = scope.Find<RichContentSession>();
            refusal = "ReadOnly";
            Check( ids.All( id => router.Unavailable( id ) == refusal ) );
            refusal = null;
            Check( router.Unavailable( "list" ) is null && await router.ExecuteAsync( "ordered-list" ) == "Profile" );
            Check( await router.ExecuteAsync( "indent-list" ) == ErrorText.SelectListItemsToChangeNesting );
            Check( applied.Count == 0 );
            items = true;
            restricted = false;
            foreach ( var id in ids )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( applied is [ ListEdit.Unordered, ListEdit.Ordered, ListEdit.Indent, ListEdit.Outdent ] );
            items = false;
            Check( await router.ExecuteAsync( "outdent-list" ) == ErrorText.SelectListItemsToChangeNesting && applied.Count == 4 );
        } );

        // #646 and #648. The list worker shares the view and revision checks added for tables in 6eec3d85.
        await Test( "A prepared list edit keeps inline text and loses ownership after a concurrent draft change",
            async () =>
        {
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, await ChapterBook( ( Chapter, "<p>First</p><p><em>Second</em></p>" ) ) );
            var buffer = session.Open( BookSide.Revision, Chapter );
            using var scope = new SessionScope<EditingSession>( factory, session );
            ListCommands commands = new( scope.Find<RichContentSession>, () => null, () => false, _ => null, key => key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ListTransform? pending = null;
            commands.Register( router, edit =>
            {
                pending = edit;
                return Task.CompletedTask;
            } );
            Check( await router.ExecuteAsync( "ordered-list" ) is null );
            var source = buffer.Draft;
            var result = pending!.Apply( source, OffsetOf( source, "Second" ) + 2, OffsetOf( source, "First" ), CancellationToken.None );
            XNamespace html = XmlNamespaces.Xhtml;
            var list = XDocument.Parse( result.Text ).Descendants( html + "ol" ).Single();
            var items = list.Elements( html + "li" ).ToArray();
            Check( items is [ { Value: "First" }, { Value: "Second" } ] );
            Check( items[ 1 ].Descendants( html + "em" ).Single().Value == "Second" );
            Check( result.Anchor > result.Active && result.Active == OffsetOf( result.Text, "First" ) );
            Check( pending.IsCurrent() && source == buffer.Draft );
            session.UpdateDraft( buffer, source.Replace( "First", "Updated", StringComparison.Ordinal ) );
            Check( !pending.IsCurrent() );
        } );
    }
}
