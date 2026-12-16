using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Modules.Tests;

internal static partial class ModuleChecks
{
    private sealed record Focus( ModuleCapability Kind, string Path, bool ReadOnly = false );

    private static void DocumentChecks( Action<string, Action> test )
    {
        // #652: one stable catalog entry resolves again after a focus change. An unavailable provider cannot fall through.
        test( "Document commands follow the active pane and reject duplicate capabilities",
            () =>
            {
                ModuleCapability book = new( "book" );
                ModuleCapability scan = new( "scan" );
                Focus focus = new( book, "chapter.xhtml" );
                var command = new DocumentCommand<Focus, int>( () => focus, target => target.Kind, () => "missing" );
                var result = 0;
                DocumentAction<Focus, int> edit = new( ( _, value, _ ) =>
                {
                    result = value;
                    return Task.CompletedTask;
                }, target => target.ReadOnly ? "locked" : null );
                command.Register( book, edit );
                Check( Throws<InvalidOperationException>( () => command.Register( book, edit ), Diagnostic( ModuleText.DuplicateDocumentHandler, book.Value ) ) );
                var router = new CommandRegistry<Declaration>( () => null, () => [ new( "zoom" ) ] );
                router.Register( "zoom", () => command.ExecuteAsync( 3 ), command.Unavailable );
                Check( router.Unavailable( "zoom" ) is null );
                focus = new( scan, "scan.pdf" );
                Check( router.ExecuteAsync( "zoom" ).GetAwaiter().GetResult() == "missing" && result == 0 );
                command.Register( scan, new( ( _, value, _ ) =>
                {
                    result = value * 2;
                    return Task.CompletedTask;
                } ) );
                Check( router.ExecuteAsync( "zoom" ).GetAwaiter().GetResult() is null && result == 6 );
                focus = new( book, "chapter.xhtml", true );
                Check( router.ExecuteAsync( "zoom" ).GetAwaiter().GetResult() == "locked" && result == 6 );
                focus = focus with
                {
                    ReadOnly = false
                };
                Check( router.ExecuteAsync( "zoom" ).GetAwaiter().GetResult() is null && result == 3 );
            } );

        // #652: a delayed result belongs to the original path. The explicit fallback only sees unsupported document kinds.
        test( "A stale document result cannot apply to a newly focused path",
            () =>
            {
                ModuleCapability book = new( "book" );
                Focus? focus = null;
                var applied = false;
                var command = new DocumentCommand<Focus, int>( () => focus, target => target.Kind, () => "missing",
                    new( ( _, _, _ ) =>
                    {
                        applied = true;
                        return Task.CompletedTask;
                    } ) );
                Check( command.Unavailable() == "missing" );
                focus = new( book, "first.xhtml" );
                var ready = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
                command.Register( book,
                    new( async ( target, _, current ) =>
                {
                    await ready.Task;
                    Check( target.Path == "first.xhtml" );
                    applied = current();
                },
                        target => target.ReadOnly ? "locked" : null ) );
                var work = command.ExecuteAsync( 1 );
                // #652: changing only the path must invalidate the earlier result, independently of write access.
                focus = new( book, "second.xhtml" );
                ready.SetResult();
                work.GetAwaiter().GetResult();
                Check( !applied );
                focus = focus with
                {
                    ReadOnly = true
                };
                command.ExecuteAsync( 2 ).GetAwaiter().GetResult();
                Check( !applied && command.Unavailable() == "locked" );
                focus = new( new( "other" ), "text.txt" );
                command.ExecuteAsync( 3 ).GetAwaiter().GetResult();
                Check( applied );
            } );
    }
}
