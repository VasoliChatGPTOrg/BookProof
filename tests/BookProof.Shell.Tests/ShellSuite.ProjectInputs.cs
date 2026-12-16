using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite
{
    private async Task ProjectClosing()
    {
        // #648 and #651. The second native close is posted, so it can arrive after a new session is installed.
        await Test( "Repeated close requests share a prompt and its answer cannot close the next project",
            async () =>
        {
            InputHost host = new();
            ProjectInputs<string> reader = new( host, new() );
            host.Session.SetBook( BookSide.Revision, await BookAsync() );
            var canceled = 0;
            var first = reader.RequestCloseAsync( Cancel, false );
            Check( !first.IsCompleted && canceled == 1 );
            await reader.RequestCloseAsync( Cancel, false );
            Check( canceled == 2 && host.Prompts == 1 );
            host.Answer.SetResult( ConfirmationChoice.Discard );
            await first;
            var pending = host.Closures.Single();
            Check( pending() );
            host.Session = new();
            Check( !pending() );
            return;

            void Cancel() => canceled ++;
        } );

        // #651. Releasing the write gate retries the native close exactly once and honors later edits.
        await Test( "A close deferred for a file write still checks for unsaved work on retry",
            async () =>
        {
            InputHost host = new();
            FileWriteState writes = new();
            ProjectInputs<string> reader = new( host, writes );
            TaskCompletionSource ready = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var write = writes.Begin( FileWrite.Project, () => ready.Task );
            var canceled = 0;
            await reader.RequestCloseAsync( () => canceled ++, false );
            await reader.RequestCloseAsync( () => canceled ++, false );
            Check( canceled == 2 && host.Closures.Count == 0 && host.Prompts == 0 );
            writes.End();
            ready.SetResult();
            await write;
            reader.ResumeClose();
            reader.ResumeClose();
            var pending = host.Closures.Single();
            Check( pending() );
            host.Session.SetBook( BookSide.Revision, await BookAsync() );
            host.Answer.SetResult( ConfirmationChoice.Cancel );
            await reader.RequestCloseAsync( () => canceled ++, false );
            Check( canceled == 3 && host.Prompts == 1 && host.Closures.Count == 1 );
        } );
    }

    private async Task ProjectOpening()
    {
        // #648 and #651. Discard belongs to one open request, even if two pickers share the same session.
        await Test( "A superseded confirmation cannot discard a draft in the same project",
            async () =>
            {
                var host = new InputHost();
                var reader = new ProjectInputs<string>( host, new FileWriteState() );
                var session = host.Session;
                session.SetBook( BookSide.Revision, await BookAsync() );
                var draft = session.Open( BookSide.Revision, "first.xhtml" );
                var pending = draft.Draft + "\n";
                session.UpdateDraft( draft, pending );
                using var operation = new LatestOperation();
                using var first = operation.Begin();
                var waiting = reader.ConfirmReplacementAsync( first );
                Check( !waiting.IsCompleted );
                using var next = operation.Begin();
                host.Answer.SetResult( ConfirmationChoice.Discard );
                Check( !await waiting && session.Dirty && draft.Modified && draft.Draft == pending );
                Check( await reader.ConfirmReplacementAsync( next ) );
                Check( !session.Dirty && !draft.Modified );
            } );

        // #651 and #648: loading a book can finish after a session switch or a more recent file picker request.
        await Test( "A delayed book read cannot replace a new session or enter its recent files",
            async () =>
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
                Check( host.Session.Project.Before is null && host.Recent is null );

                using var latest = operation.Begin();
                await reader.OpenBookAsync( BookSide.Original, _ => Task.FromResult( book ), "old.html", first );
                Check( host.Session.Project.Before is null && host.Recent is null );
                await reader.OpenBookAsync( BookSide.Original, _ => Task.FromResult( book ), "current.html", latest );
                Check( ReferenceEquals( host.Session.Project.Before, book ) );
                Check( host.Recent is { Kind: RecentFileKind.Original, Path: "current.html" } );
            } );
    }

    private sealed class InputHost : IProjectInputHost<string>
    {
        public EditingSession Session { get; set; } = new();
        internal TaskCompletionSource<ConfirmationChoice> Answer { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        public bool Closed => false;
        internal RecentWorkspaceFile? Recent { get; private set; }

        public Task LoadBookAsync( BookSide side, Book book )
        {
            Session.SetBook( side, book );
            return Task.CompletedTask;
        }

        public void Remember( RecentFileKind kind, string path ) => Recent = new( kind, path );

        public void Status( string message ) => Check( !string.IsNullOrEmpty( message ) );

        public Task<( ReviewProject Project, string? Pdf )> ReadProjectAsync( string path, CancellationToken ct ) => throw new NotSupportedException();
        internal List<Func<bool>> Closures { get; } = [];
        internal int Prompts { get; private set; }

        public void ScheduleClose( Func<bool> stillCurrent ) => Closures.Add( stillCurrent );

        public Task<ConfirmationChoice> UnsavedProjectAsync()
        {
            Prompts ++;
            return Answer.Task;
        }
        public Task<ConfirmationChoice> ConfirmPdfAsync() => throw new NotSupportedException();
        public Task SaveAsync() => throw new NotSupportedException();
        public Task PresentProjectAsync( ReviewProject project, string path, string? pdf, Action finish ) => throw new NotSupportedException();
        public Task LoadPdfAsync( ImmutableArray<byte> bytes, string name, string? path, string prepared ) => throw new NotSupportedException();
        public void RestoreProjectPath( string? path ) => throw new NotSupportedException();
        public void UpdateFileCommands() => throw new NotSupportedException();
    }
}
