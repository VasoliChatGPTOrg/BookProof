using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #709. A privacy dialog must not overwrite another window's protection or change a replacement book.
    [ AvaloniaFact( DisplayName = "A stale privacy dialog cannot unhide a book or hide its replacement" ) ]
    public async Task AssistantPrivacyConflict()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var access = scope.Find<ShellSession>()!.Assistant;
        TaskCompletionSource<bool?> choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var pending = access.EditPrivacyAsync( () => choice.Task );
        access.Hidden = true;
        choice.SetResult( false );
        await pending;
        Assert.True( access.Hidden );
        choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = access.EditPrivacyAsync( () => choice.Task );
        session.SetBook( BookSide.Revision, await BookAsync() );
        choice.SetResult( true );
        await pending;
        Assert.False( access.Hidden );
    }

    // #709. A temporary answer belongs to one request. Command overrides must not grant other reads.
    [ AvaloniaFact( DisplayName = "Assistant reads require consent and command overrides end with the connection" ) ]
    public async Task AssistantReadPermissions()
    {
        EditingSession session = new();
        var book = await BookAsync();
        book.ReplaceMetadata( [ new( "title", "Granted title", "" ) ] );
        session.SetBook( BookSide.Revision, book );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var access = scope.Find<ShellSession>()!.Assistant;
        var prompts = 0;
        var read = access.Connect( AssistantPermission.Ask, _ => Task.FromResult( ++ prompts == 1 ) )!;
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        access.SetOverride( AssistantRead.BookTitle, AssistantPermission.Allow );
        Assert.Equal( "Granted title", await read( AssistantRead.BookTitle ) );
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Never );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        access.SetOverride( AssistantRead.DocumentCount, null );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        Assert.Equal( 3, prompts );
        var next = access.Connect( AssistantPermission.Never, _ => throw new InvalidOperationException() )!;
        Assert.Null( await read( AssistantRead.BookTitle ) );
        Assert.Null( await next( AssistantRead.BookTitle ) );
        Assert.Equal( [ true, false, true, false, false, false ], access.Activity.Select( entry => entry.Granted ) );
    }

    // #709. A second window hiding the same book invalidates an open prompt, even if it unhides the book again.
    [ AvaloniaFact( DisplayName = "Hidden books reject every assistant and stale or overlapping requests" ) ]
    public async Task AssistantBookPrivacy()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var first = new SessionScope<EditingSession>( Factory, session );
        using var second = new SessionScope<EditingSession>( Factory, session );
        var access = first.Find<ShellSession>()!.Assistant;
        var other = second.Find<ShellSession>()!.Assistant;
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var read = access.Connect( AssistantPermission.Ask, _ => answer.Task )!;
        var automatic = other.Connect( AssistantPermission.Allow, _ => throw new InvalidOperationException() )!;
        var pending = read( AssistantRead.DocumentCount );
        Assert.False( pending.IsCompleted );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        other.Hidden = true;
        Assert.True( access.Hidden );
        Assert.Null( await automatic( AssistantRead.DocumentCount ) );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        other.Hidden = false;
        answer.SetResult( true );
        Assert.Null( await pending );
        Assert.Empty( access.Activity );
        Assert.Null( await automatic( ( AssistantRead ) 999 ) );
        other.Disconnect();
        Assert.Null( await automatic( AssistantRead.DocumentCount ) );
        first.Dispose();
        Assert.Null( await read( AssistantRead.DocumentCount ) );
    }

    // #709. An approval is invalid after a layout change or a host policy change, even if the original values return.
    [ AvaloniaFact( DisplayName = "A superseded assistant prompt cannot authorize a later request" ) ]
    public async Task AssistantStaleConsent()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var access = scope.Find<ShellSession>()!.Assistant;
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var read = access.Connect( AssistantPermission.Ask, _ => answer.Task )!;
        var pending = read( AssistantRead.DocumentCount );
        scope.OnChanged();
        answer.SetResult( true );
        Assert.Null( await pending );
        answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = read( AssistantRead.DocumentCount );
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Never );
        answer.SetResult( true );
        Assert.Null( await pending );
        Assert.Empty( access.Activity );
    }

    // #709. The revision can be replaced by another EPUB with the same path while the confirmation is visible.
    [ AvaloniaFact( DisplayName = "Changing books isolates assistant activity and revokes access to the replacement" ) ]
    public async Task AssistantBookReplacement()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var access = scope.Find<ShellSession>()!.Assistant;
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var read = access.Connect( AssistantPermission.Ask, _ => answer.Task )!;
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Allow );
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );
        Assert.Single( access.Activity );
        var pending = read( AssistantRead.BookTitle );
        session.SetBook( BookSide.Revision, await BookAsync() );
        answer.SetResult( true );
        Assert.Null( await pending );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        Assert.Empty( access.Activity );
    }
}
