using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Docking;
using Vipl.BookProof.Shell.Preferences;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    private static async Task<EditingSession> EditingWorkspaceAsync()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await BookAsync() );
        var state = session.Workspace;
        state.Mode = WorkMode.Edit;
        state.Workspace = WorkspaceKind.Edit;
        return session;
    }

    // #762. A window can switch surfaces without replacing its project while the name dialog is open.
    [ AvaloniaFact( DisplayName = "Save as never captures a different workspace, editing arrangement or comparison layout after a delayed answer" ) ]
    public async Task NamedLayoutScopeChanges()
    {
        var session = new EditingSession();
        var state = session.Workspace;
        state.Mode = WorkMode.Edit;
        state.Workspace = WorkspaceKind.Edit;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new NamedLayoutStore( Path.Combine( folder.FullName, "layouts.json" ) );
            var library = new LayoutLibrary( store, () => session, key => key );
            await RejectAfterAsync( () => state.EditingArrangement = EditingArrangement.SourceEditing );
            await RejectAfterAsync( () => state.Workspace = WorkspaceKind.Reading );
            await RejectAfterAsync( () => state.Mode = WorkMode.Compare );
            await RejectAfterAsync( () => state.ThreeWay = true );
            Assert.Empty( library.Read() );

            async Task RejectAfterAsync( Action change )
            {
                TaskCompletionSource<string?> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
                var saving = library.SaveAsAsync( _ => answer.Task, () => throw new InvalidOperationException() );
                Assert.False( saving.IsCompleted );
                change();
                answer.SetResult( "My desk" );
                Assert.Null( await saving );
            }
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #762. A named panel layout is independent of the user's current editing arrangement and project slots.
    [ AvaloniaFact( DisplayName = "Applying a named editing layout retains the active source arrangement while restoring its panel sizes" ) ]
    public async Task NamedLayoutKeepsArrangement()
    {
        var session = await EditingWorkspaceAsync();
        var state = session.Workspace;
        state.EditingArrangement = EditingArrangement.SourceEditing;
        var preset = WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit );
        preset.Tools.NavigatorWidth = 318;
        WorkspaceLayoutPreset? applied = null;
        var layouts = new LayoutController( () => session, CheckArrangement, () => throw new InvalidOperationException(), ApplyAsync,
            () => throw new InvalidOperationException(), kind => kind.ToString(), key => key );
        var message = await layouts.ApplyNamedAsync( new()
        {
            Name = "Source desk",
            Kind = WorkspaceLayoutKind.Edit,
            Preset = preset
        } );
        Assert.NotNull( message );
        Assert.True( applied is { Tools.NavigatorWidth: 318 } );
        CheckArrangement();
        Assert.Empty( state.LayoutPresets );
        return;

        void CheckArrangement() => Assert.Equal( EditingArrangement.SourceEditing, state.EditingArrangement );

        Task ApplyAsync( WorkspaceLayoutKind kind, WorkspaceLayoutPreset layout )
        {
            CheckArrangement();
            Assert.Equal( WorkspaceLayoutKind.Edit, kind );
            applied = layout;
            return Task.CompletedTask;
        }
    }
}
