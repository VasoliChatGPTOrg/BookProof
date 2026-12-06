namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NamedLayoutPrefix = "layout-named:";
    private const string SaveLayoutAsCommand = "layout-save-as";
    private const string ManageLayoutsCommand = "layout-manage";

    /// <summary>Names a saved layout may not take: the built-in layouts of the picker.</summary>
    private static string[] BuiltInLayoutNames() => [ .. LayoutChoices().Select( choice => choice.Title ) ];

    private ImmutableArray<NamedWorkspaceLayout> SavedLayouts() => _runtime.NamedLayouts.Read( BuiltInLayoutNames() );

    internal IEnumerable<string> SavedLayoutNames() => SavedLayouts().Select( layout => layout.Name );

    private static string LayoutCommand( WorkspaceLayoutKind kind ) => kind switch
    {
        WorkspaceLayoutKind.Edit => EditingLayout,
        WorkspaceLayoutKind.PdfCompare => "layout-pdf",
        _ => "layout-compare"
    };

    /// <summary>
    /// Saves the current arrangement under a name the person gives. The layout is a preference: it holds panels, sizes and
    /// source views, never a document, and every project can use it.
    /// </summary>
    private async Task SaveLayoutAsAsync()
    {
        var layouts = SavedLayouts();
        if ( await Dialogs.LayoutNameAsync( this, new( layouts, BuiltInLayoutNames() ) ).ConfigureAwait(false) is not { Length: > 0 } name || _closed )
            return;
        if ( NamedLayouts.Check( layouts, BuiltInLayoutNames(), name ) is not ( LayoutNameProblem.None or LayoutNameProblem.Taken ) )
        {
            GlobalStatus.Text = UiText.LayoutNameReserved;
            return;
        }

        var stored = _runtime.NamedLayouts.Write( NamedLayouts.Save( layouts, name, WorkspaceLayouts.Current( State ), CaptureLayoutPreset() ) );
        GlobalStatus.Text = stored ? UiText.Format( UiText.LayoutSavedAs, name.Trim() ) : UiText.LayoutCouldNotBeStored;
    }

    /// <summary>Applies a saved layout to the open project; drafts, selections, history and the sources' roles stay as they are.</summary>
    private async Task ApplyNamedLayoutAsync( string name )
    {
        if ( NamedLayouts.Find( SavedLayouts(), name ) is not { } layout )
        {
            GlobalStatus.Text = UiText.Format( UiText.LayoutNoLongerSaved, name );
            return;
        }
        if ( Refused( WorkspaceLayoutUnavailable( LayoutCommand( layout.Kind ) ) ) )
            return;
        if ( layout.Kind == WorkspaceLayoutKind.Edit )
        {
            RememberEditingArrangement( EditingLayout );
        }

        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
        await ApplyLayoutPresetAsync( layout.Kind, WorkspaceLayouts.Normalize( layout.Preset, layout.Kind ) ).ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.NamedLayoutLoaded, layout.Name );
    }

    private async Task ManageLayoutsAsync()
    {
        var layouts = SavedLayouts();
        if ( await Dialogs.ManageLayoutsAsync( this, new( layouts, BuiltInLayoutNames() ), LayoutTitle ).ConfigureAwait(false) is not { } edited || _closed )
            return;
        var kept = NamedLayouts.Normalize( edited, BuiltInLayoutNames() );
        GlobalStatus.Text = _runtime.NamedLayouts.Write( kept ) ? UiText.Format( UiText.SavedLayoutsUpdated, kept.Length ) : UiText.LayoutCouldNotBeStored;
    }

    private void RegisterNamedLayouts()
    {
        _commandRouter.Register( SaveLayoutAsCommand, SaveLayoutAsAsync, () => WorkspaceLayoutUnavailable( "layout-save" ) );
        _commandRouter.Register( ManageLayoutsCommand, ManageLayoutsAsync );
        _commandRouter.RegisterPrefix( NamedLayoutPrefix, id => ApplyNamedLayoutAsync( id[ NamedLayoutPrefix.Length .. ] ) );
    }
}
