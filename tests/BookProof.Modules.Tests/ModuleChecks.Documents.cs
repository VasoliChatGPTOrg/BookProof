using Vipl.BookProof.Modules.Localization;
using Xunit;

namespace Vipl.BookProof.Modules.Tests;

public sealed partial class ModuleChecks
{
    private sealed record Focus( ModuleCapability Kind, string Path, bool ReadOnly = false );
    // #652: one stable catalog entry resolves again after a focus change. An unavailable provider cannot fall through.
    [ Fact( DisplayName = "Document commands follow the active pane and reject duplicate capabilities" ) ]
    public async Task FollowsActivePane()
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
        Assert.True( Throws<InvalidOperationException>( () => command.Register( book, edit ), Diagnostic( ModuleText.DuplicateDocumentHandler, book.Value ) ) );
        var router = new CommandRegistry<Declaration>( () => null, () => [ new( "zoom" ) ] );
        router.Register( "zoom", () => command.ExecuteAsync( 3 ), command.Unavailable );
        Assert.True( router.Unavailable( "zoom" ) is null );
        focus = new( scan, "scan.pdf" );
        Assert.True( await router.ExecuteAsync( "zoom" ) == "missing" && result == 0 );
        command.Register( scan, new( ( _, value, _ ) =>
        {
            result = value * 2;
            return Task.CompletedTask;
        } ) );
        Assert.True( await router.ExecuteAsync( "zoom" ) is null && result == 6 );
        focus = new( book, "chapter.xhtml", true );
        Assert.True( await router.ExecuteAsync( "zoom" ) == "locked" && result == 6 );
        focus = focus with
        {
            ReadOnly = false
        };
        Assert.True( await router.ExecuteAsync( "zoom" ) is null && result == 3 );
    }

    // #652: a delayed result belongs to the original path. The explicit fallback only sees unsupported document kinds.
    [ Fact( DisplayName = "A stale document result cannot apply to a newly focused path" ) ]
    public async Task RejectsStaleResult()
    {
        ModuleCapability book = new( "book" );
        Focus? focus = null;
        var applied = false;
        var command = new DocumentCommand<Focus, int>( () => focus, target => target.Kind, () => "missing", new( ( _, _, _ ) =>
        {
            applied = true;
            return Task.CompletedTask;
        } ) );
        Assert.True( command.Unavailable() == "missing" );
        focus = new( book, "first.xhtml" );
        var ready = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        command.Register( book,
            new( async ( target, _, current ) =>
        {
            await ready.Task;
            Assert.True( target.Path == "first.xhtml" );
            applied = current();
        },
                target => target.ReadOnly ? "locked" : null ) );
        var work = command.ExecuteAsync( 1 );
        // #652: changing only the path must invalidate the earlier result, independently of write access.
        focus = new( book, "second.xhtml" );
        ready.SetResult();
        await work;
        Assert.True( !applied );
        focus = focus with
        {
            ReadOnly = true
        };
        await command.ExecuteAsync( 2 );
        Assert.True( !applied && command.Unavailable() == "locked" );
        focus = new( new( "other" ), "text.txt" );
        await command.ExecuteAsync( 3 );
        Assert.True( applied );
    }
}
