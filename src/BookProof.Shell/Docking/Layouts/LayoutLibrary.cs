using System.Collections.Immutable;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Layouts are shared across windows. A pending dialog must still belong to the current project and list.</summary>
public sealed class LayoutLibrary( NamedLayoutStore store, Func<EditingSession?> current, Func<string, string> text )
{
    public ImmutableArray<NamedWorkspaceLayout> Read() => store.Read( Reserved() );

    private string[] Reserved() => [ .. WorkspaceLayoutChoice.All.Select( choice => text( choice.TitleKey ) ) ];

    public Task<string?> ApplyAsync( string name, LayoutController layouts ) =>
        NamedLayouts.Find( Read(), name ) is { } saved
            ? layouts.ApplyNamedAsync( saved )
            : Task.FromResult<string?>( ControlsText.Format( ShellText.LayoutNoLongerSaved, name ) );

    public async Task<string?> SaveAsAsync( Func<LayoutNameRequest, Task<string?>> prompt, Func<WorkspaceLayoutPreset> capture )
    {
        if ( current() is not { } session )
            return null;
        var target = Target( session.Workspace );
        var revision = store.Revision;
        var reserved = Reserved();
        var layouts = store.Read( reserved );
        if ( await prompt( new( layouts, reserved ) ) is not { Length: > 0 } name ||
            !ReferenceEquals( current(), session ) || Target( session.Workspace ) != target )
            return null;
        if ( store.Revision != revision )
            return ShellText.LayoutCouldNotBeStored;
        if ( NamedLayouts.Check( layouts, reserved, name ) is not ( LayoutNameProblem.None or LayoutNameProblem.Taken ) )
            return ShellText.LayoutNameReserved;
        var saved = NamedLayouts.Save( layouts, name, target.Layout, capture() );
        return store.Write( saved ) ? ControlsText.Format( ShellText.LayoutSavedAs, name.Trim() ) : ShellText.LayoutCouldNotBeStored;
    }

    // Several workspaces share the Edit layout while storing different panels and arrangements.
    private static ( WorkspaceKind Workspace, WorkspaceLayoutKind Layout, EditingArrangement Arrangement ) Target( WorkspaceState state ) =>
        ( state.ActiveWorkspace, WorkspaceLayouts.Current( state ), state.EditingArrangement );

    public async Task<string?> ManageAsync( Func<LayoutNameRequest, Task<ImmutableArray<NamedWorkspaceLayout>?>> edit )
    {
        if ( current() is not { } session )
            return null;
        var revision = store.Revision;
        var reserved = Reserved();
        if ( await edit( new( store.Read( reserved ), reserved ) ) is not { } edited || !ReferenceEquals( current(), session ) )
            return null;
        var kept = NamedLayouts.Normalize( edited, reserved );
        return store.Revision == revision && store.Write( kept )
            ? ControlsText.Format( ShellText.SavedLayoutsUpdated, kept.Length )
            : ShellText.LayoutCouldNotBeStored;
    }
}
