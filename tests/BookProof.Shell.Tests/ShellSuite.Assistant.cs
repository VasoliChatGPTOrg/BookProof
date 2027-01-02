using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    private static readonly AssistantEndpoint Reader = new( "Test reader", new( "https://reader.invalid/" ) );

    private static async Task<Book> AssistantBookAsync( string title )
    {
        var book = await BookAsync();
        book.ReplaceMetadata( [ new( "title", title, "" ) ] );
        return book;
    }

    private SessionScope<EditingSession> AssistantView( Book book, out EditingSession session, out AssistantAccess access )
    {
        session = new();
        session.SetBook( BookSide.Revision, book );
        var scope = new SessionScope<EditingSession>( Factory, session );
        access = scope.Find<ShellSession>()!.Assistant;
        return scope;
    }

    private static ( Func<AssistantRead, Task<string?>> Read, TaskCompletionSource<bool> Answer ) AskAssistant( AssistantAccess access )
    {
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        return ( access.Connect( Reader, AssistantPermission.Ask, _ => answer.Task )!, answer );
    }

    // #725 and #761. Review individual decisions without replaying any data that a reader obtained.
    [ AvaloniaFact( DisplayName = "Assistant activity names the last read first and never shows a private answer" ) ]
    public async Task AssistantActivityDetails()
    {
        const string title = "Private title";
        var book = await AssistantBookAsync( title );
        using var scope = AssistantView( book, out _, out var access );
        var read = access.Connect( Reader, AssistantPermission.Ask, prompt => Task.FromResult( prompt.Command == AssistantRead.BookTitle ) )!;
        Assert.Equal( title, await read( AssistantRead.BookTitle ) );
        Assert.Null( await read( AssistantRead.DocumentCount ) );

        using var dialog = new AssistantPrivacyDialog( access );
        var requests = Assert.IsType<ListBox>( dialog.Names.Find( "AssistantRequests" ) );
        Assert.True( requests.IsVisible );
        Assert.Collection( requests.Items,
            item => CheckRow( item, ShellText.AssistantDocumentCount, ShellText.AssistantDenied ),
            item => CheckRow( item, ShellText.AssistantBookTitle, ShellText.AssistantGranted ) );
        return;

        static void CheckRow( object? item, string field, string decision )
        {
            var row = Assert.IsType<ListBoxItem>( item );
            var text = Assert.IsType<TextBlock>( row.Content ).Text;
            Assert.Equal( text, AutomationProperties.GetName( row ) );
            foreach ( var label in new[]
            {
                Reader.Actor, Reader.Destination.AbsoluteUri, ControlsText.Revision, field, ControlsText.ReadOnly, decision
            } )
            {
                Assert.Contains( label, text, StringComparison.Ordinal );
            }
            Assert.DoesNotContain( title, text, StringComparison.Ordinal );
        }
    }

    // #725. Making a book more restrictive affects existing readers in every window, including explicit command overrides.
    [ AvaloniaFact( DisplayName = "Book limits can block a command or require consent without widening a connection" ) ]
    public async Task AssistantBookLimits()
    {
        var book = await AssistantBookAsync( "Restricted" );
        using var scope = AssistantView( book, out var session, out var access );
        using var other = new SessionScope<EditingSession>( Factory, session );
        var reader = other.Find<ShellSession>()!.Assistant;
        var prompts = 0;
        var read = reader.Connect( Reader, AssistantPermission.Allow, _ => Task.FromResult( ++ prompts == 1 ) )!;
        reader.SetOverride( AssistantRead.BookTitle, AssistantPermission.Allow );
        Assert.Equal( "Restricted", await read( AssistantRead.BookTitle ) );
        AssistantPrivacySettings limits = new( false, AssistantLimit.Block, AssistantLimit.Ask );
        await access.EditPrivacyAsync( () => Task.FromResult<AssistantPrivacySettings?>( limits ) );
        Assert.Equal( limits, reader.Settings );
        Assert.Null( await read( AssistantRead.BookTitle ) );
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        reader.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Never );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        Assert.Equal( 2, prompts );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.Equal( new AssistantPrivacySettings( false ), reader.Settings );
    }

    // #709. A privacy dialog must not overwrite another window's protection or change a replacement book.
    [ AvaloniaFact( DisplayName = "A stale privacy dialog cannot unhide a book or hide its replacement" ) ]
    public async Task AssistantPrivacyConflict()
    {
        using var scope = AssistantView( await BookAsync(), out var session, out var access );
        TaskCompletionSource<AssistantPrivacySettings?> choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var pending = access.EditPrivacyAsync( () => choice.Task );
        access.Hidden = true;
        choice.SetResult( new( false ) );
        await pending;
        Assert.True( access.Hidden );
        choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = access.EditPrivacyAsync( () => choice.Task );
        session.SetBook( BookSide.Revision, await BookAsync() );
        choice.SetResult( new( true ) );
        await pending;
        Assert.False( access.Hidden );
    }

    // #761. Only the current request can release a value. Neither the prompt nor the activity contains the answer.
    [ AvaloniaFact( DisplayName = "A single read identifies its actor, destination and exact scope and expires on a book switch" ) ]
    public async Task AssistantReadScope()
    {
        var book = await AssistantBookAsync( "Private title" );
        using var scope = AssistantView( book, out var session, out var access );
        var request = new AssistantReadRequest( Reader, BookSide.Revision, AssistantRead.BookTitle );
        List<AssistantReadRequest> prompts = [];
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var read = access.Connect( Reader, AssistantPermission.Ask, prompt =>
        {
            prompts.Add( prompt );
            return answer.Task;
        } )!;
        var pending = read( AssistantRead.BookTitle );
        Assert.False( pending.IsCompleted );
        answer.SetResult( true );
        Assert.Equal( "Private title", await pending );
        Assert.Equal( new AssistantActivity( request, true ), Assert.Single( access.Activity ) );

        answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = read( AssistantRead.BookTitle );
        Assert.False( pending.IsCompleted );
        var privacy = access.EditPrivacyAsync( async () => new AssistantPrivacySettings( await answer.Task ) );
        session.SetBook( BookSide.Revision, await BookAsync() );
        scope.OnChanged();
        session.SetBook( BookSide.Revision, book );
        scope.OnChanged();
        answer.SetResult( true );
        await privacy;
        Assert.False( access.Hidden );
        Assert.Null( await pending );
        Assert.Single( access.Activity );
        Assert.Equal( [ request, request ], prompts );
    }

    // #761. A host must not persist credentials or an ambiguous destination in activity.
    [ AvaloniaFact( DisplayName = "Assistant access rejects incomplete identities and unsafe destinations" ) ]
    public async Task AssistantEndpointRequired()
    {
        using var scope = AssistantView( await BookAsync(), out _, out var access );
        foreach ( var endpoint in new[]
        {
            Reader with
            {
                Actor = " "
            },
            Reader with
            {
                Destination = new( "https://reader.invalid/?key=example" )
            },
            Reader with
            {
                Destination = new( "http://reader.invalid/" )
            }
        } )
        {
            Assert.Null( access.Connect( endpoint, AssistantPermission.Allow, _ => throw new InvalidOperationException() ) );
        }
        Assert.Empty( access.Activity );
    }

    // #723. One book retains only the last hundred decisions, including refusals, in request order.
    [ AvaloniaFact( DisplayName = "Assistant activity evicts the oldest decision when the book reaches its limit" ) ]
    public async Task AssistantActivityLimit()
    {
        using var scope = AssistantView( await BookAsync(), out _, out var access );
        var read = access.Connect( Reader, AssistantPermission.Never, _ => throw new InvalidOperationException() )!;
        await read( AssistantRead.BookTitle );
        for ( var i = 0; i < 99; i ++ )
        {
            await read( AssistantRead.DocumentCount );
        }

        var full = access.Activity;
        Assert.Equal( 100, full.Count );
        Assert.Equal( AssistantRead.BookTitle, full[ 0 ].Request.Command );
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Allow );
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );
        var retained = access.Activity;
        Assert.Equal( full.Skip( 1 ).Append( new AssistantActivity( new( Reader, BookSide.Revision, AssistantRead.DocumentCount ), true ) ), retained );
    }

    // #709. A temporary answer belongs to one request. Command overrides must not grant other reads.
    [ AvaloniaFact( DisplayName = "Assistant reads require consent and command overrides end with the connection" ) ]
    public async Task AssistantReadPermissions()
    {
        var book = await AssistantBookAsync( "Granted title" );
        using var scope = AssistantView( book, out _, out var access );
        var prompts = 0;
        var read = access.Connect( Reader, AssistantPermission.Ask, _ => Task.FromResult( ++ prompts == 1 ) )!;
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        access.SetOverride( AssistantRead.BookTitle, AssistantPermission.Allow );
        Assert.Equal( "Granted title", await read( AssistantRead.BookTitle ) );
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Never );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        access.SetOverride( AssistantRead.DocumentCount, null );
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        Assert.Equal( 3, prompts );
        var next = access.Connect( Reader, AssistantPermission.Never, _ => throw new InvalidOperationException() )!;
        Assert.Null( await read( AssistantRead.BookTitle ) );
        Assert.Null( await next( AssistantRead.BookTitle ) );
        // #709. The activity log identifies each requested operation, including refusals, without recording the answer.
        Assert.Equal( [
            AssistantRead.DocumentCount, AssistantRead.DocumentCount, AssistantRead.BookTitle,
            AssistantRead.DocumentCount, AssistantRead.DocumentCount, AssistantRead.BookTitle
        ], access.Activity.Select( entry => entry.Request.Command ) );
        Assert.Equal( [ true, false, true, false, false, false ], access.Activity.Select( entry => entry.Granted ) );
    }

    // #709. A second window hiding the same book invalidates an open prompt, even if it unhides the book again.
    [ AvaloniaFact( DisplayName = "Hidden books reject every assistant and stale or overlapping requests" ) ]
    public async Task AssistantBookPrivacy()
    {
        using var first = AssistantView( await BookAsync(), out var session, out var access );
        using var second = new SessionScope<EditingSession>( Factory, session );
        var other = second.Find<ShellSession>()!.Assistant;
        var ( read, answer ) = AskAssistant( access );
        var automatic = other.Connect( Reader, AssistantPermission.Allow, _ => throw new InvalidOperationException() )!;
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
        using var scope = AssistantView( await BookAsync(), out _, out var access );
        var ( read, answer ) = AskAssistant( access );
        var pending = read( AssistantRead.DocumentCount );
        scope.OnChanged();
        answer.SetResult( true );
        Assert.Null( await pending );
        ( read, answer ) = AskAssistant( access );
        pending = read( AssistantRead.DocumentCount );
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Never );
        answer.SetResult( true );
        Assert.Null( await pending );
        Assert.Empty( access.Activity );
    }

    // #725 and #761. Returning to a book restores its activity, never the previous reader or its command grants.
    [ AvaloniaFact( DisplayName = "Reopening a book cannot revive a previously permitted assistant" ) ]
    public async Task AssistantReturnAfterSwitch()
    {
        var book = await BookAsync();
        using var scope = AssistantView( book, out var session, out var access );
        var read = access.Connect( Reader, AssistantPermission.Never, _ => throw new InvalidOperationException() )!;
        access.SetOverride( AssistantRead.DocumentCount, AssistantPermission.Allow );
        scope.OnChanged();
        Assert.Equal( "1", await read( AssistantRead.DocumentCount ) );

        session.SetBook( BookSide.Revision, await BookAsync() );
        scope.OnChanged();
        Assert.Empty( access.Activity );
        session.SetBook( BookSide.Revision, book );
        scope.OnChanged();
        Assert.Null( await read( AssistantRead.DocumentCount ) );
        Assert.True( Assert.Single( access.Activity ).Granted );
    }

    // #709. The revision can be replaced by another EPUB with the same path while the confirmation is visible.
    [ AvaloniaFact( DisplayName = "Changing books isolates assistant activity and revokes access to the replacement" ) ]
    public async Task AssistantBookReplacement()
    {
        using var scope = AssistantView( await BookAsync(), out var session, out var access );
        var ( read, answer ) = AskAssistant( access );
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
