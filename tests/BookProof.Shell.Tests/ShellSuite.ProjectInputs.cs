using System.Collections.Immutable;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #744. Discard may authorize a native retry, but the platform can still veto that close.
    [ AvaloniaFact( DisplayName = "Discard leaves drafts intact when a close is vetoed and cannot authorize newer edits" ) ]
    public async Task DiscardForOneNativeClose()
    {
        var ( host, reader, draft, pending ) = await ReaderWithDraftAsync();
        host.Answer.SetResult( ConfirmationChoice.Discard );
        var canceled = 0;
        await reader.RequestCloseAsync( Cancel, false );
        Assert.True( Assert.Single( host.Closures )() );
        await reader.RequestCloseAsync( Cancel, false );
        Assert.Equal( 1, canceled );
        Assert.Equal( pending, draft.Draft );
        Assert.True( host.Session.Dirty );

        await reader.RequestCloseAsync( Cancel, false );
        Assert.Equal( 2, host.Prompts );
        host.Session.UpdateDraft( draft, "<html" );
        Assert.True( host.Closures[ 1 ]() );
        await reader.RequestCloseAsync( Cancel, false );
        Assert.Equal( 3, host.Prompts );
        Assert.Equal( 3, canceled );
        Assert.Equal( "<html", draft.Draft );
        return;
        void Cancel() => canceled ++;
    }

    // #744. Discard is effective only once the window has closed and only for the version the person approved.
    [ AvaloniaTheory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public async Task DiscardAfterNativeClose( bool changed )
    {
        var ( host, reader, draft, pending ) = await ReaderWithDraftAsync();
        host.Answer.SetResult( ConfirmationChoice.Discard );
        var cancelled = false;
        await reader.RequestCloseAsync( () => cancelled = true, false );
        Assert.True( cancelled );
        Assert.True( Assert.Single( host.Closures )() );
        await reader.RequestCloseAsync( () => throw new InvalidOperationException(), false );
        Assert.Equal( pending, draft.Draft );
        if ( changed )
        {
            host.Session.UpdateDraft( draft, "<html" );
        }
        host.Closed = true;
        reader.CompleteClose();
        Assert.Equal( changed, host.Session.HasDrafts );
        Assert.Equal( changed ? "<html" : draft.Baseline, draft.Draft );
    }

    // #744. An unsuccessful save must not post a fresh close against an unsaved session.
    [ AvaloniaFact( DisplayName = "A failed write while closing retains the pending book and schedules no close" ) ]
    public async Task SaveFailureDuringClose()
    {
        var ( host, reader, draft, pending ) = await ReaderWithDraftAsync();
        host.Answer.SetResult( ConfirmationChoice.Save );
        host.WriteFailure = new IOException( "No space left" );
        var canceled = false;
        await Assert.ThrowsAsync<IOException>( () => reader.RequestCloseAsync( () => canceled = true, false ) );
        Assert.True( canceled );
        Assert.Empty( host.Closures );
        Assert.Equal( pending, draft.Draft );
        Assert.True( host.Session.Dirty );
    }

    // #648 and #651. The second native close is posted, so it can arrive after a new session is installed.
    [ AvaloniaFact( DisplayName = "Repeated close requests share a prompt and its answer cannot close the next project" ) ]
    public async Task ClosePrompt()
    {
        InputHost host = new();
        ProjectInputs<string> reader = new( host, new() );
        host.Session.SetBook( BookSide.Revision, await BookAsync() );
        var canceled = 0;
        var first = reader.RequestCloseAsync( Cancel, false );
        Assert.True( !first.IsCompleted && canceled == 1 );
        await reader.RequestCloseAsync( Cancel, false );
        Assert.True( canceled == 2 && host.Prompts == 1 );
        host.Answer.SetResult( ConfirmationChoice.Discard );
        await first;
        var pending = host.Closures.Single();
        Assert.True( pending() );
        host.Session = new();
        Assert.False( pending() );
        return;
        void Cancel() => canceled ++;
    }

    // #651. Releasing the write gate retries the native close exactly once and honors later edits.
    [ AvaloniaFact( DisplayName = "A close deferred for a file write still checks for unsaved work on retry" ) ]
    public async Task DeferredClose()
    {
        InputHost host = new();
        FileWriteState writes = new();
        ProjectInputs<string> reader = new( host, writes );
        TaskCompletionSource ready = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var write = writes.Begin( FileWrite.Project, () => ready.Task );
        var canceled = 0;
        await reader.RequestCloseAsync( () => canceled ++, false );
        await reader.RequestCloseAsync( () => canceled ++, false );
        Assert.True( canceled == 2 && host.Closures.Count == 0 && host.Prompts == 0 );
        writes.End();
        ready.SetResult();
        await write;
        reader.ResumeClose();
        reader.ResumeClose();
        var pending = host.Closures.Single();
        Assert.True( pending() );
        host.Session.SetBook( BookSide.Revision, await BookAsync() );
        host.Answer.SetResult( ConfirmationChoice.Cancel );
        await reader.RequestCloseAsync( () => canceled ++, false );
        Assert.True( canceled == 3 && host is { Prompts: 1, Closures.Count: 1 } );
    }

    // #648 and #651. Discard belongs to one open request, even if two pickers share the same session.
    [ AvaloniaFact( DisplayName = "A superseded confirmation cannot discard a draft in the same project" ) ]
    public async Task StaleConfirmation()
    {
        var ( host, reader, draft, pending ) = await ReaderWithDraftAsync();
        var session = host.Session;
        using var operation = new LatestOperation();
        using var first = operation.Begin();
        var waiting = reader.ConfirmReplacementAsync( first );
        Assert.False( waiting.IsCompleted );
        using var next = operation.Begin();
        host.Answer.SetResult( ConfirmationChoice.Discard );
        Assert.True( !await waiting && session.Dirty && draft.Modified && draft.Draft == pending );
        Assert.True( await reader.ConfirmReplacementAsync( next ) );
        Assert.True( !session.Dirty && !draft.Modified );
    }

    private static async Task<( InputHost Host, ProjectInputs<string> Reader, SourceBuffer Draft, string Pending )> ReaderWithDraftAsync()
    {
        var host = new InputHost();
        var ( draft, pending ) = await AddPendingDraftAsync( host.Session );
        return ( host, new( host, new FileWriteState() ), draft, pending );
    }

    // #513, and AGENTS.md ("Preserve originals ... valid and invalid drafts"): a book that is refused while it is read must not touch the open one.
    [ AvaloniaFact( DisplayName = "A book that is refused while it is read leaves the open book and its draft as they are" ) ]
    public async Task RefusedBookRead()
    {
        var ( host, reader, draft, pending ) = await ReaderWithDraftAsync();
        var session = host.Session;
        var book = session.Project.After;
        using var operation = new LatestOperation();
        using var request = operation.Begin();
        var refusal = await Assert.ThrowsAsync<InvalidDataException>( () =>
            reader.OpenBookAsync( BookSide.Revision, token => Book.LoadBytesAsync( "damaged.epub", [ 1, 2, 3 ], ct: token ), "damaged.epub", request ) );
        Assert.NotEmpty( refusal.Message );
        Assert.True( ReferenceEquals( session, host.Session ) && ReferenceEquals( book, session.Project.After ) && draft.Modified && draft.Draft == pending );
        Assert.True( host is { Prompts: 0, Recent: null } );
    }

    // #736 ("Allow two UTF-8 texts or linked sources"): the working text may be a text as well. It becomes a new EPUB, and the message says so; the
    // original stays the text it is.
    [ AvaloniaFact( DisplayName = "Two UTF-8 texts are compared, and the one that is worked on becomes a new EPUB" ) ]
    public async Task ComparedTexts()
    {
        var host = new InputHost();
        ProjectInputs<string> reader = new( host, new FileWriteState() );
        using var operation = new LatestOperation();
        ( BookSide Side, string Name )[] texts = [ ( BookSide.Revision, "corrected.txt" ), ( BookSide.Original, "scan.txt" ) ];
        foreach ( var ( side, name ) in texts )
        {
            using var request = operation.Begin();
            await reader.OpenBookAsync( side, token => Book.LoadBytesAsync( name, [ .. "One\n\nTwo"u8 ], ct: token ), name, request );
            Assert.Equal( name, host.Recent?.Path );
        }

        Assert.Equal( ( "scan.txt", false ), ( host.Session.Project.Before!.Name, host.Session.Project.Before.IsEpub ) );
        Assert.Equal( ( "corrected.epub", true ), ( host.Session.Project.After!.Name, host.Session.Project.After.IsEpub ) );
        Assert.Equal( [ ControlsText.Format( ShellText.RevisionIsANewEpub, "corrected.txt" ) ], host.Messages );
    }

    // #651 and #648: loading a book can finish after a session switch or a more recent file picker request.
    [ AvaloniaFact( DisplayName = "A delayed book read cannot replace a new session or enter its recent files" ) ]
    public async Task DelayedBookRead()
    {
        var host = new InputHost();
        var reader = new ProjectInputs<string>( host, new FileWriteState() );
        using var operation = new LatestOperation();
        var book = await BookAsync();
        using var first = operation.Begin();
        var delayed = new TaskCompletionSource<Book>( TaskCreationOptions.RunContinuationsAsynchronously );
        var opening = reader.OpenBookAsync( BookSide.Original, _ => delayed.Task, "old.html", first );
        host.Session = new EditingSession();
        delayed.SetResult( book );
        await opening;
        Assert.True( host.Session.Project.Before is null && host.Recent is null );
        using var latest = operation.Begin();
        await reader.OpenBookAsync( BookSide.Original, _ => Task.FromResult( book ), "old.html", first );
        Assert.True( host.Session.Project.Before is null && host.Recent is null );
        await reader.OpenBookAsync( BookSide.Original, _ => Task.FromResult( book ), "current.html", latest );
        Assert.True( ReferenceEquals( host.Session.Project.Before, book ) );
        Assert.True( host.Recent is { Kind: RecentFileKind.Original, Path: "current.html" } );
    }

    // #743. The confirmed input is the candidate the reader inspected, never a second read from a mutable path.
    [ AvaloniaFact( DisplayName = "An original is attached and remembered only after accepting its preview" ) ]
    public async Task PreviewOriginal()
    {
        var host = new InputHost();
        var revision = await BookAsync();
        host.Session.SetBook( BookSide.Revision, revision );
        var original = await BookAsync();
        ProjectInputs<string> reader = new( host, new FileWriteState() );
        using var operation = new LatestOperation();
        foreach ( var accept in new[] { false, true } )
        {
            using var request = operation.Begin();
            Book? inspected = null;
            await reader.OpenBookAsync( BookSide.Original,
                _ => Task.FromResult( original ),
                "original.html",
                request,
                candidate =>
            {
                Assert.Null( host.Session.Project.Before );
                Assert.Null( host.Recent );
                inspected = candidate;
                return Task.FromResult( accept );
            } );
            Assert.Same( original, inspected );
            Assert.Same( revision, host.Session.Project.After );
            Assert.Same( accept ? original : null, host.Session.Project.Before );
            Assert.Equal( accept ? "original.html" : null, host.Recent?.Path );
        }
    }

    // #743. A late confirmation cannot overwrite another operation or an edit made while the preview was open.
    [ AvaloniaFact( DisplayName = "A cancelled or stale PDF preview preserves the current scan and recent history" ) ]
    public async Task PreviewScan()
    {
        var host = new InputHost();
        ProjectInputs<string> reader = new( host, new FileWriteState() );
        using var operation = new LatestOperation();
        using var request = operation.Begin();
        ImmutableArray<byte> bytes = [ 1, 2, 3 ];
        ImmutableArray<byte> inspected = [];
        await reader.OpenPdfAsync( Read, "scan.pdf", "scan.pdf", request, candidate =>
        {
            inspected = candidate;
            return Task.FromResult( false );
        } );
        Assert.Equal( bytes, inspected );
        Assert.Null( host.Recent );
        Assert.True( host.Session.Project.PdfContent.IsDefault );
        var revision = await BookAsync();
        await reader.OpenPdfAsync( Read, "scan.pdf", "scan.pdf", request, _ =>
        {
            host.Session.SetBook( BookSide.Revision, revision );
            return Task.FromResult( true );
        } );
        Assert.Same( revision, host.Session.Project.After );
        Assert.Null( host.Recent );
        Assert.True( host.Session.Project.PdfContent.IsDefault );
        return;

        Task<( ImmutableArray<byte>, string )> Read( CancellationToken token ) => Task.FromResult( ( bytes, "prepared" ) );
    }

    // #742. A relocated project may be the current save destination. Never re-open the snapshot from before Save.
    [ AvaloniaFact( DisplayName = "Opening the project chosen for Save loads the newly saved revision" ) ]
    public async Task OpensProjectAfterSaving()
    {
        var host = new InputHost();
        var revision = await BookAsync();
        host.Session.SetBook( BookSide.Revision, revision );
        host.Answer.SetResult( ConfirmationChoice.Save );
        ProjectInputs<string> reader = new( host, new FileWriteState() );
        using var operation = new LatestOperation();
        using var request = operation.Begin();
        Assert.True( await reader.LoadProjectAsync( "current.bookproof", true, request ) );
        Assert.Equal( 1, host.Prompts );
        Assert.Same( revision, host.Session.Project.After );
        Assert.False( host.Session.Dirty );
    }

    private sealed class InputHost : IProjectInputHost<string>
    {
        public EditingSession Session { get; set; } = new();
        internal TaskCompletionSource<ConfirmationChoice> Answer { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        public bool Closed { get; set; }

        internal RecentWorkspaceFile? Recent { get; private set; }

        public Task LoadBookAsync( BookSide side, Book book )
        {
            Session.SetBook( side, book );
            return Task.CompletedTask;
        }

        public void Remember( RecentFileKind kind, string path ) => Recent = new( kind, path );

        internal List<string> Messages { get; } = [];

        public void Status( string message )
        {
            Assert.False( string.IsNullOrEmpty( message ) );
            Messages.Add( message );
        }

        private ReviewProject _stored = new();

        public Task<( ReviewProject Project, string? Pdf )> ReadProjectAsync( string path, string? scan, CancellationToken ct ) =>
            Task.FromResult<( ReviewProject, string? )>( ( _stored, null ) );

        internal List<Func<bool>> Closures { get; } = [];
        internal int Prompts { get; private set; }
        internal IOException? WriteFailure { get; set; }

        public void ScheduleClose( Func<bool> stillCurrent ) => Closures.Add( stillCurrent );

        public Task<ConfirmationChoice> UnsavedProjectAsync()
        {
            Prompts ++;
            return Answer.Task;
        }

        public Task<ConfirmationChoice> ConfirmPdfAsync() => throw new NotSupportedException();

        public Task SaveAsync()
        {
            if ( WriteFailure is { } failure )
                return Task.FromException( failure );
            _stored = Session.Project;
            Session.MarkSaved();
            return Task.CompletedTask;
        }

        public Task PresentProjectAsync( ReviewProject project, string path, string? pdf, Action finish )
        {
            Session = new( project );
            finish();
            return Task.CompletedTask;
        }

        public Task LoadPdfAsync( ImmutableArray<byte> bytes, string name, string? path, string prepared ) => throw new NotSupportedException();

        public void RestoreProjectPath( string? path ) => throw new NotSupportedException();

        public void UpdateFileCommands() => Assert.False( Session.Dirty );
    }
}
