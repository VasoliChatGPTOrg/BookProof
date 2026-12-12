namespace Vipl.BookProof.App;

/// <summary>Connects stable workspace commands to the layouts included in this edition.</summary>
internal sealed class StudioWorkspaces
{
    private static readonly ( WorkspaceKind Kind, string Command, string Icon )[] WorkspaceCommands =
    [
        ( WorkspaceKind.Edit, "workspace-edit", "edit" ),
        ( WorkspaceKind.Compare, "workspace-compare", "compare" ),
        ( WorkspaceKind.Reading, "workspace-reading", "book" ),
        ( WorkspaceKind.Print, "workspace-print", "document" ),
        ( WorkspaceKind.Structure, "workspace-structure", "outline" ),
        ( WorkspaceKind.Review, "workspace-review", "spelling" ),
        ( WorkspaceKind.Publishing, "workspace-publishing", "export-epub" ),
        ( WorkspaceKind.Styles, "workspace-styles", "stylesheet" ),
        ( WorkspaceKind.References, "workspace-references", "bookmark" ),
        ( WorkspaceKind.Accessibility, "workspace-accessibility", "eye" ),
        ( WorkspaceKind.Automation, "workspace-automation", "layers" ),
        ( WorkspaceKind.Designer, "workspace-designer", "panels" )
    ];

    private readonly Dictionary<WorkspaceKind, WorkspaceDescriptor> _layouts = [];

    internal StudioWorkspaces( IEnumerable<WorkspaceDescriptor> contributions )
    {
        foreach ( var workspace in contributions )
        {
            if ( !Enum.IsDefined( workspace.Kind ) || WorkspaceCatalog.ModeFor( workspace.Kind ) != workspace.Mode ||
                workspace.Tabs.IsDefaultOrEmpty || workspace.Optional.IsDefault || !workspace.Tabs.Contains( workspace.First ) ||
                !workspace.Tabs.Contains( StudioRibbonTab.View ) || workspace.Tabs.Concat( workspace.Optional ).Distinct().Count() != workspace.Tabs.Length + workspace.Optional.Length ||
                !_layouts.TryAdd( workspace.Kind, workspace ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.WorkspaceRegistrationInvalid, workspace.Kind ) );
            }
        }
        foreach ( var required in new[] { WorkspaceKind.Edit, WorkspaceKind.Compare } )
        {
            if ( !Contains( required ) )
            {
                throw new InvalidOperationException( UiText.Format( UiText.WorkspaceRegistrationInvalid, required ) );
            }
        }
    }

    /// <summary>All editions keep the same command identities. Only the picker filters by installed layout.</summary>
    internal static IEnumerable<CommandDefinition> Definitions => WorkspaceCommands.Select( entry =>
        new CommandDefinition( entry.Command, UiText.Format( UiText.WorkspaceCommandTitle, Title( entry.Kind ) ), UiText.Workspace, Icon: entry.Icon ) );

    internal IEnumerable<( WorkspaceKind Kind, string Command, string Icon )> Choices => WorkspaceCommands.Where( choice => Contains( choice.Kind ) );

    internal bool Contains( WorkspaceKind kind ) => _layouts.ContainsKey( kind );

    internal WorkspaceDescriptor For( WorkspaceKind kind ) => _layouts[ kind ];

    /// <summary>Opening a saved project in a smaller edition preserves the stored workspace for the full edition.</summary>
    internal WorkspaceDescriptor Current( WorkspaceState state ) => _layouts.GetValueOrDefault( state.ActiveWorkspace ) ?? For( WorkspaceCatalog.Legacy( state.Mode ) );

    internal static void Register( CommandRouter router, Func<WorkspaceKind, Task> open, Func<WorkspaceKind, string?> unavailable )
    {
        foreach ( var ( kind, command, _ ) in WorkspaceCommands )
        {
            router.Register( command, () => open( kind ), () => unavailable( kind ) );
        }
    }

    internal static string Title( WorkspaceKind kind ) => kind switch
    {
        WorkspaceKind.Compare => UiText.WorkspaceCompareTitle,
        WorkspaceKind.Reading => UiText.WorkspaceReadingTitle,
        WorkspaceKind.Print => UiText.WorkspacePrintTitle,
        WorkspaceKind.Structure => UiText.WorkspaceStructureTitle,
        WorkspaceKind.Review => UiText.WorkspaceReviewTitle,
        WorkspaceKind.Publishing => UiText.WorkspacePublishingTitle,
        WorkspaceKind.Styles => UiText.WorkspaceStylesTitle,
        WorkspaceKind.References => UiText.WorkspaceReferencesTitle,
        WorkspaceKind.Accessibility => UiText.WorkspaceAccessibilityTitle,
        WorkspaceKind.Automation => UiText.WorkspaceAutomationTitle,
        WorkspaceKind.Designer => UiText.WorkspaceDesignerTitle,
        _ => UiText.WorkspaceEditTitle
    };
}
