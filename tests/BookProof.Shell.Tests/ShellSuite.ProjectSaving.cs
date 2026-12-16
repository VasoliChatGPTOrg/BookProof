using Avalonia.Controls;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Status;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite
{
    private async Task ProjectSaving()
    {
        // #651, #649. A failed export is independent of project status. A retry clears only
        // the save failure and reports the active operation before the next storage callback.
        await Test( "Project status distinguishes save and export failures and the pending retry",
            async () =>
        {
            EditingSession session = new();
            FileWriteState writes = new();
            FileWriteStatus status = new( writes, new Dictionary<string, List<Control>>( StringComparer.Ordinal ), _ => null );
            writes.RecordFailure( FileWrite.Revision, "export" );
            Check( status.ProjectStatus( session, true ) == ( ShellText.Saved, ShellText.ProjectSavedHelp, false ) );
            writes.RecordFailure( FileWrite.Project, "save" );
            Check( status.ProjectStatus( session, true ) == ( ShellText.SaveFailed, "save", true ) );
            await writes.Begin( FileWrite.Project, () => Task.CompletedTask );
            Check( status.ProjectStatus( session, true ) == ( ShellText.Saving, ShellText.ProjectSavedHelp, false ) );
            writes.End();
            Check( writes.FailureFor( FileWrite.Revision ) == "export" );
            session.SetBook( BookSide.Revision, await BookAsync() );
            Check( status.ProjectStatus( session, false ).Label == ShellText.Unsaved );
        } );

        // #651: two Save commands share a single pending write and must not clear a later draft.
        await Test( "Repeated saves wait for the same snapshot and leave subsequent edits unsaved",
            async () =>
            {
                var host = await OpenSaveHostAsync();
                var writes = host.Writes;
                var first = writes.SaveProjectToAsync( "snapshot.bookproof" );
                var second = writes.SaveProjectToAsync( "snapshot.bookproof" );
                Check( !second.IsCompleted && host.State.Active == FileWrite.Project && host.InputChanges == 1 );
                var buffer = host.Session.Open( BookSide.Revision, "first.xhtml" );
                host.Session.UpdateDraft( buffer, buffer.Draft + "\n" );
                host.Finished.SetResult();
                await Task.WhenAll( first, second );
                Check( host.Saves == 1 && host.Session.HasDrafts && host.Reported == false && !host.Cleared );
                Check( !host.State.InProgress && host.InputChanges == 2 && host.Resumed );
            } );

        // #651/#648. Reading capture can replace the project after the original destination was validated.
        await Test( "Replacing the session during reading capture aborts the save before locking input",
            async () =>
            {
                var host = await OpenSaveHostAsync( replaceOnCapture: true );
                var original = host.Session;
                host.Finished.SetResult();
                await host.Writes.SaveProjectToAsync( "retired.bookproof" );
                Check( !ReferenceEquals( original, host.Session ) );
                Check( host is { Saves: 0, InputChanges: 0, Remembered: false, Cleared: false, Reported: null } );
            } );

        // #651: a late storage completion has no authority over the new workspace or its recovery file.
        await Test( "A previous project cannot publish a saved path or a success message in its replacement",
            async () =>
            {
                var host = await OpenSaveHostAsync();
                var save = host.Writes.SaveProjectToAsync( "previous.bookproof" );
                host.Session = new();
                host.Finished.SetResult();
                await save;
                Check( !host.Remembered && !host.Cleared && host.Reported is null );
                Check( host.State.Pending is null && host.InputChanges == 2 && host.Resumed );
            } );
    }

    // #651 and #648. Each writer starts with its own session and an unsaved revision.
    private static async Task<SaveHost> OpenSaveHostAsync( bool replaceOnCapture = false )
    {
        var host = new SaveHost
        {
            ReplaceOnCapture = replaceOnCapture
        };
        host.Session.SetBook( BookSide.Revision, await BookAsync() );
        return host;
    }

    private sealed class SaveHost : IProjectWriteHost
    {
        private readonly InputGate _input = new();

        internal SaveHost() => _input.Changed += () => InputChanges ++;

        internal TaskCompletionSource Finished { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal FileWriteState State { get; } = new();
        internal bool ReplaceOnCapture { get; init; }
        internal int InputChanges { get; private set; }

        internal ProjectWrites Writes => new( this, State, new( Translate, ( template, _ ) => template ) );

        internal int Saves { get; private set; }
        internal bool? Reported { get; private set; }
        internal bool Cleared { get; private set; }
        internal bool Remembered { get; private set; }
        internal bool Resumed { get; private set; }
        public EditingSession Session { get; set; } = new();

        public ValidationCheck Validation => new();

        public bool Closed => false;

        public string?[] ProtectedFileInputs() => [];

        public void CaptureReading()
        {
            if ( ReplaceOnCapture )
            {
                Session = new();
            }
        }

        public Task RefreshAsync() => Task.CompletedTask;

        public Task SaveAsync( ReviewProject project, string path )
        {
            Saves ++;
            return Finished.Task;
        }

        public void RememberProject( string path ) => Remembered = true;

        public Task ClearRecoveryAsync()
        {
            Cleared = true;
            return Task.CompletedTask;
        }

        public void ReportSave( bool current ) => Reported = current;

        public void ReportExport( string message ) => throw new InvalidOperationException( message );

        public void ReportFailure( Exception failure, string operation, string message ) => throw new InvalidOperationException( message, failure );

        public IDisposable SuspendInput() => _input.Lock();

        public void ResumeInput( bool restoreFocus ) => Resumed = restoreFocus && !_input.IsLocked;
    }
}
