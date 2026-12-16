using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite
{
    private async Task ProjectOpening()
    {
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
        public Task<bool> ConfirmReplacementAsync() => throw new NotSupportedException();
        public Task<ConfirmationChoice> ConfirmPdfAsync() => throw new NotSupportedException();
        public Task SaveAsync() => throw new NotSupportedException();
        public Task PresentProjectAsync( ReviewProject project, string path, string? pdf, Action finish ) => throw new NotSupportedException();
        public Task LoadPdfAsync( ImmutableArray<byte> bytes, string name, string? path, string prepared ) => throw new NotSupportedException();
        public void RestoreProjectPath( string? path ) => throw new NotSupportedException();
        public void UpdateFileCommands() => throw new NotSupportedException();
    }
}
