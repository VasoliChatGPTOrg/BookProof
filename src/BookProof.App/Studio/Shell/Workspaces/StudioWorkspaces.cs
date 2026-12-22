using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

internal sealed class StudioWorkspaces( IEnumerable<WorkspaceDescriptor> contributions )
{
    private readonly WorkspaceRegistry _registry = new( contributions,
        kind => UiText.Format( UiText.WorkspaceRegistrationInvalid, kind ),
        FullStudioModules.Manifest.StartWorkspace );

    /// <summary>All editions keep the same command identities. Only the picker filters by installed layout.</summary>
    internal static IEnumerable<CommandDefinition> Definitions => WorkspaceRegistry.Definitions.Select( entry =>
        new CommandDefinition( entry.Command, UiText.Format( UiText.WorkspaceCommandTitle, Title( entry.Kind ) ), ShellText.Workspace, Icon: entry.Icon ) );

    internal IEnumerable<( WorkspaceKind Kind, string Command, string Icon )> Choices => _registry.Choices;

    internal bool Contains( WorkspaceKind kind ) => _registry.Contains( kind );

    internal WorkspaceDescriptor For( WorkspaceKind kind ) => _registry.For( kind );

    internal WorkspaceDescriptor Current( WorkspaceState state ) => _registry.Current( state );

    internal static void Register( CommandRouter router, Func<WorkspaceKind, Task> open, Func<WorkspaceKind, string?> unavailable ) =>
        WorkspaceRegistry.Register( router, open, unavailable );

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
