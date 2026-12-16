using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
{
    private async Task StyleCommandsAsync()
    {
        // #677: both galleries, the Styles panel and command search share one ordered set of per-style actions.
        await Test( "Style actions begin with Apply and use the same style identifier for every command",
            () =>
        {
            var style = BookStyles.Defaults.First();
            var actions = FormattingGallery.StyleActions( style ).ToArray();
            string[] prefixes = [ StyleCommands.SelectPrefix, StyleCommands.ModifyPrefix, StyleCommands.DuplicatePrefix,
                StyleCommands.RenamePrefix, StyleCommands.DeletePrefix, StyleCommands.UpdatePrefix ];
            Check( actions.Select( action => action.Id ).SequenceEqual( prefixes.Select( prefix => prefix + style.Id ) ) );
            Check( actions.All( action => !string.IsNullOrWhiteSpace( action.Title ) ) );
            return Task.CompletedTask;
        } );

        // #646, #471 and #632. Formatting owns the fifteen style library handlers, the two selection handlers and the
        // six per-style namespaces. The refusals are the window's own before the move: a revision for the library,
        // the file write in progress for export (#254, 6b04d412) and a writable revision paragraph for the selection
        // commands (#239). The GUI suite still exercises the dialogs behind them.
        await Test( "Style commands act on the gallery selection or the named style and keep both refresh groups apart",
            async () =>
        {
            var revision = "no revision";
            var writing = false;
            var paragraph = false;
            Speak( "en" );
            var selected = "body";
            List<string> calls = [];
            StyleCommands commands = new( () => revision, () => writing ? "writing" : null, () => paragraph, () => selected );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ( string Id, string Call )[] plain =
            [
                ( "style-usage", "usage" ),
                ( "remove-unused-styles", "unused" ),
                ( "find-style-instances", "instances" ),
                ( "style-inventory", "inventory" ),
                ( "replace-style", "replace" ),
                ( "merge-styles", "merge" ),
                ( "import-styles", "import" ),
                ( "export-styles", "export" ),
                ( "book-themes", "themes" ),
                ( "optimize-styles", "optimize" )
            ];
            StyleLibraryActions library = new( ( command, id ) => Record( command + ">" + id ),
                id => Record( "rename>" + id ),
                id => Record( "delete>" + id ),
                () => Record( "usage" ),
                () => Record( "unused" ),
                () => Record( "instances" ),
                () => Record( "inventory" ),
                () => Record( "replace" ),
                () => Record( "merge" ),
                () => Record( "import" ),
                () => Record( "export" ),
                () => Record( "themes" ),
                () => Record( "optimize" ) );
            StyleSelectionActions selection = new( id => Record( "apply>" + id ), id => Record( "update>" + id ), () => Record( "create" ) );
            commands.Register( router, library, selection );

            // Each group lists its exact bindings in registration order. The per-style namespaces add no fixed ID.
            string[] libraryIds =
            [
                "modify-style", "new-style", "duplicate-style", "delete-style", "style-usage", "remove-unused-styles",
                "find-style-instances", "style-inventory", "replace-style", "merge-styles", "import-styles", "export-styles",
                "rename-style", "book-themes", "optimize-styles"
            ];
            Check( commands.LibraryCommands.SequenceEqual( libraryIds ) );
            Check( commands.SelectionCommands.SequenceEqual( [ "update-style-from-selection", "style-from-selection" ] ) );
            Check( StyleCommands.Editing.Select( entry => entry.Id ).SequenceEqual( [ "modify-style", "update-style-from-selection" ] ) );
            Check( StyleCommands.Library.Select( entry => entry.Id ).SequenceEqual( [ "new-style", "duplicate-style", "delete-style", "book-themes", "optimize-styles" ] ) );

            // Without a revision the whole library refuses with the window's reason, whichever form names the style.
            Check( libraryIds.All( id => router.Unavailable( id ) == revision ) );
            Check( new[]
            {
                "modify-style:quote", "duplicate-style:quote", "rename-style:quote", "delete-style:quote"
            }.All( id => router.Unavailable( id ) == revision ) );
            Check( await router.ExecuteAsync( "new-style" ) == revision && calls.Count == 0 );

            // Only export waits for a file write, and it reports the missing revision first.
            writing = true;
            Check( router.Unavailable( "export-styles" ) == revision );
            revision = null;
            Check( router.Unavailable( "export-styles" ) == "writing" );
            Check( libraryIds.Where( id => id != "export-styles" ).All( id => router.Unavailable( id ) is null ) );
            writing = false;

            // A command without a style ID acts on the style selected in the gallery at the time it runs.
            await Runs( ( "modify-style", "modify-style>body" ), ( "new-style", "new-style>body" ), ( "duplicate-style", "duplicate-style>body" ) );
            selected = "quote";
            await Runs( ( "delete-style", "delete>quote" ), ( "rename-style", "rename>quote" ) );

            // A per-style ID names its own style and keeps the dialog mode of its command.
            await Runs( ( "modify-style:title", "modify-style>title" ), ( "duplicate-style:title", "duplicate-style>title" ),
                ( "rename-style:title", "rename>title" ), ( "delete-style:title", "delete>title" ) );
            await Runs( plain );

            // The selection commands follow only the paragraph rule, in the current locale.
            Speak( "sr-Latn" );
            revision = "no revision";
            var before = calls.Count;
            string[] selectionIds = [ "update-style-from-selection", "style-from-selection", "update-style:title", "select-style:title" ];
            Check( selectionIds.All( id => router.Unavailable( id ) == Serbian( nameof( FormattingText.SelectAWritableRevisionParagraphFirst ) ) ) );
            Check( await router.ExecuteAsync( "select-style:title" ) == Serbian( nameof( FormattingText.SelectAWritableRevisionParagraphFirst ) ) && calls.Count == before );
            paragraph = true;
            Check( selectionIds.All( id => router.Unavailable( id ) is null ) );
            await Runs( ( "select-style:title", "apply>title" ), ( "update-style:title", "update>title" ),
                ( "update-style-from-selection", "update>quote" ), ( "style-from-selection", "create" ) );
            return;

            async Task Runs( params ( string Id, string Call )[] expected )
            {
                foreach ( var ( id, call ) in expected )
                {
                    Check( await router.ExecuteAsync( id ) is null && calls[ ^ 1 ] == call );
                }
            }

            Task Record( string call )
            {
                calls.Add( call );
                return Task.CompletedTask;
            }
        } );
    }
}
