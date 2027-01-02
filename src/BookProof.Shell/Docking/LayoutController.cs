using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Save or restore the active project's slots and user layouts through one live workspace.</summary>
public sealed class LayoutController( Func<EditingSession?> current,
    Action prepare,
    Func<WorkspaceLayoutPreset> capture,
    Func<WorkspaceLayoutKind, WorkspaceLayoutPreset, Task> apply,
    Action openPanes,
    Func<WorkspaceLayoutKind, string> title,
    Func<string, string> text )
{
    internal void Prepare() => prepare();

    /// <summary>Shows the panes the active workspace opens with, which are a part of its default layout.</summary>
    internal void OpenPanes() => openPanes();

    internal WorkspaceSurfaceState Capture( WorkspaceState state, StudioRibbonTab tab ) => new()
    {
        RibbonTab = tab,
        Layout = WorkspaceLayouts.Current( state ),
        Arrangement = state.EditingArrangement,
        Preset = capture()
    };

    internal bool Available( EditingSession session, WorkspaceLayoutKind kind ) =>
        LayoutCommands.Refusal( session.Project, WorkspaceLayoutChoice.CommandFor( kind ), text ) is null;

    internal Task RestoreAsync( WorkspaceState state, WorkspaceLayoutKind layout, EditingArrangement arrangement, WorkspaceLayoutPreset? preset )
    {
        state.EditingArrangement = arrangement;
        return apply( layout, WorkspaceLayouts.Normalize( preset, layout ) );
    }

    /// <summary>A saved layout never replaces the document or becomes a project slot just by being applied.</summary>
    public Task<string?> ApplyNamedAsync( NamedWorkspaceLayout layout ) => ChangeAsync( WorkspaceLayoutChoice.CommandFor( layout.Kind ), layout );

    public Task<string?> ChangeAsync( string command ) => ChangeAsync( command, null );

    private async Task<string?> ChangeAsync( string command, NamedWorkspaceLayout? named )
    {
        if ( current() is not { } session )
            return null;
        if ( LayoutCommands.Refusal( session.Project, command, text ) is { } reason )
            return reason;
        var state = session.Workspace;
        if ( named is null && command == WorkspaceLayoutChoice.Edit )
        {
            state.EditingArrangement = WorkspaceLayoutChoice.ArrangementFor( command );
        }
        prepare();
        if ( !ReferenceEquals( current(), session ) )
            return null;
        if ( named is not null )
        {
            var target = WorkspaceLayoutChoice.Target( command, WorkspaceLayoutKind.Compare );
            await apply( target, WorkspaceLayouts.Normalize( named.Preset, target ) );
            return ReferenceEquals( current(), session ) ? ControlsText.Format( ShellText.NamedLayoutLoaded, named.Name ) : null;
        }
        var active = WorkspaceLayouts.Current( state );
        if ( command == LayoutCommands.Save )
        {
            LayoutCommands.Store( session, active, capture() );
            return ControlsText.Format( ShellText.LayoutStoredInThisProjectSaveProjectToPersist, title( active ) );
        }
        var reset = command == LayoutCommands.Reset;
        var kind = reset
            ? WorkspaceLayoutChoice.ResetTarget( active, session.Project.After is not null, LayoutCommands.HasPdfLayout( session.Project ) )
            : WorkspaceLayoutChoice.Target( command, active );
        var ( preset, custom ) = LayoutCommands.Select( state, kind, reset );
        await apply( kind, preset );
        if ( !ReferenceEquals( current(), session ) )
            return null;
        if ( !reset )
            return ControlsText.Format( ShellText.LayoutLoadedDraftsAndReadingPositionsRetained, title( kind ), custom ? ShellText.SavedLayoutSuffix : ShellText.DefaultLayoutSuffix );
        OpenPanes();
        return ControlsText.Format( ShellText.DefaultLayoutRestoredSavedSlotsRetained, title( kind ) );
    }
}
