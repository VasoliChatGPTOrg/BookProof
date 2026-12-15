using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent.Tests;

internal sealed partial class RichContentSuite
{
    private async Task Apparatus()
    {
        // #646, #471 and #632. RichContent owns the six note and index handlers. Renumbering depends on the revision only,
        // writing depends on the content position, and removal first needs the caret in a footnote (ribbon-v8.2 Footnote tab).
        await Test( "Note and index commands separate the revision, the content position and the footnote context",
            async () =>
        {
            string? revision = null;
            string? editing = null;
            var footnote = "outside a footnote";
            ApparatusCommands commands = new( () => revision, () => editing, () => footnote );
            var ( router, record, last ) = Recorder();
            ( string Id, string Target )[] writing =
            [
                ( "insert-footnote", "footnote" ), ( "insert-endnote", "endnote" ), ( "insert-index-entry", "entry" ), ( "insert-index", "index" )
            ];
            commands.Register( router, new( record( "footnote" ), record( "endnote" ), record( "remove" ), record( "renumber" ), record( "entry" ), record( "index" ) ) );

            Check( await router.ExecuteAsync( "footnote-remove" ) == footnote && last() is null );
            editing = "read-only";
            Check( writing.All( command => router.Unavailable( command.Id ) == editing ) );
            Check( router.Unavailable( "footnote-remove" ) == footnote );
            Check( await router.ExecuteAsync( "footnote-renumber" ) is null && last() == "renumber" );
            footnote = null;
            Check( router.Unavailable( "footnote-remove" ) == editing );
            revision = "no revision";
            Check( router.Unavailable( "footnote-renumber" ) == revision );
            editing = null;
            foreach ( var ( id, target ) in writing )
            {
                Check( await router.ExecuteAsync( id ) is null && last() == target );
            }
            Check( await router.ExecuteAsync( "footnote-remove" ) is null && last() == "remove" );
        } );
    }

    /// <summary>A router for handler tests with actions that record the name they were created with.</summary>
    private static ( CommandRegistry<ICommandDeclaration> Router, Func<string, Func<Task>> Record, Func<string?> Last ) Recorder()
    {
        string? action = null;
        return ( new( () => null, () => [] ), Record, () => action );

        Func<Task> Record( string id ) => () =>
        {
            action = id;
            return Task.CompletedTask;
        };
    }
}
