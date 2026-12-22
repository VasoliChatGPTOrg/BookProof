using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Status;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651, #649. A failed export is independent of project status. A retry clears only
    // the save failure and reports the active operation before the next storage callback.
    [ AvaloniaFact( DisplayName = "Project status distinguishes save and export failures and the pending retry" ) ]
    public async Task SaveStatus()
    {
        EditingSession session = new();
        FileWriteState writes = new();
        FileWriteStatus status = new( writes, new Dictionary<string, List<Control>>( StringComparer.Ordinal ), _ => null );
        writes.RecordFailure( FileWrite.Revision, "export" );
        Assert.True( status.ProjectStatus( session, true ) == ( ShellText.Saved, ShellText.ProjectSavedHelp, false ) );
        writes.RecordFailure( FileWrite.Project, "save" );
        Assert.True( status.ProjectStatus( session, true ) == ( ShellText.SaveFailed, "save", true ) );
        await writes.Begin( FileWrite.Project, () => Task.CompletedTask );
        Assert.True( status.ProjectStatus( session, true ) == ( ShellText.Saving, ShellText.ProjectSavedHelp, false ) );
        writes.End();
        Assert.Equal( "export", writes.FailureFor( FileWrite.Revision ) );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.True( status.ProjectStatus( session, false ).Label == ShellText.Unsaved );
    }

    // #651: two Save commands share a single pending write and must not clear a later draft.
    [ AvaloniaFact( DisplayName = "Repeated saves wait for the same snapshot and leave subsequent edits unsaved" ) ]
    public async Task ConcurrentSaves()
    {
        var host = await OpenSaveHostAsync();
        var writes = host.Writes;
        var first = writes.SaveProjectToAsync( "snapshot.bookproof" );
        var second = writes.SaveProjectToAsync( "snapshot.bookproof" );
        Assert.True( !second.IsCompleted && host.State.Active == FileWrite.Project && host.InputChanges == 1 );
        var buffer = host.Session.Open( BookSide.Revision, "first.xhtml" );
        host.Session.UpdateDraft( buffer, buffer.Draft + "\n" );
        host.Finished.SetResult();
        await Task.WhenAll( first, second );
        Assert.True( host is { Saves: 1, Session.HasDrafts: true, Reported: false, Cleared: false } );
        Assert.True( host is { State.InProgress: false, InputChanges: 2, Resumed: true } );
    }

    // #651/#648. Reading capture can replace the project after the original destination was validated.
    [ AvaloniaFact( DisplayName = "Replacing the session during reading capture aborts the save before locking input" ) ]
    public async Task SessionReplacement()
    {
        var host = await OpenSaveHostAsync( replaceOnCapture: true );
        var original = host.Session;
        host.Finished.SetResult();
        await host.Writes.SaveProjectToAsync( "retired.bookproof" );
        Assert.False( ReferenceEquals( original, host.Session ) );
        Assert.True( host is { Saves: 0, InputChanges: 0, Remembered: false, Cleared: false, Reported: null } );
    }

    // #651: a late storage completion has no authority over the new workspace or its recovery file.
    [ AvaloniaFact( DisplayName = "A previous project cannot publish a saved path or a success message in its replacement" ) ]
    public async Task StalePath()
    {
        var host = await OpenSaveHostAsync();
        var save = host.Writes.SaveProjectToAsync( "previous.bookproof" );
        host.Session = new();
        host.Finished.SetResult();
        await save;
        Assert.True( host is { Remembered: false, Cleared: false, Reported: null } );
        Assert.True( host is { State.Pending: null, InputChanges: 2, Resumed: true } );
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

        public Task RefreshAfterStructureChangeAsync() => Task.CompletedTask;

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
