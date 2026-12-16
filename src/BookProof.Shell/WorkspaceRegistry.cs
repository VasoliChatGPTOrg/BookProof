using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>One ordered command list across editions. Only installed layouts appear in the picker.</summary>
public sealed class WorkspaceRegistry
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

    private readonly WorkspaceKind? _start;

    public WorkspaceRegistry( IEnumerable<WorkspaceDescriptor> contributions, Func<WorkspaceKind, string> invalid )
        : this( contributions, invalid, null )
    {
    }

    /// <summary>A dedicated edition names its starting layout. Full retains both legacy work modes.</summary>
    public WorkspaceRegistry( IEnumerable<WorkspaceDescriptor> contributions, Func<WorkspaceKind, string> invalid, WorkspaceKind? start )
    {
        _start = start;
        foreach ( var workspace in contributions )
        {
            if ( !Enum.IsDefined( workspace.Kind ) || !Enum.IsDefined( workspace.Arrangement ) || WorkspaceCatalog.ModeFor( workspace.Kind ) != workspace.Mode ||
                workspace.Tabs.IsDefaultOrEmpty || workspace.Optional.IsDefault || !workspace.Tabs.Contains( workspace.First ) ||
                !workspace.Tabs.Contains( StudioRibbonTab.View ) || !ValidTabs( workspace ) ||
                !_layouts.TryAdd( workspace.Kind, workspace ) )
            {
                throw new InvalidOperationException( invalid( workspace.Kind ) );
            }
        }
        if ( start is { } first )
        {
            if ( !Contains( first ) )
            {
                throw new InvalidOperationException( invalid( first ) );
            }
            return;
        }
        foreach ( var required in new[] { WorkspaceKind.Edit, WorkspaceKind.Compare } )
        {
            if ( !Contains( required ) )
            {
                throw new InvalidOperationException( invalid( required ) );
            }
        }
    }

    private static bool ValidTabs( WorkspaceDescriptor workspace )
    {
        HashSet<StudioRibbonTab> used = [];
        return workspace.Tabs.Concat( workspace.Optional ).All( tab => Enum.IsDefined( tab ) && used.Add( tab ) );
    }

    public static IReadOnlyList<( WorkspaceKind Kind, string Command, string Icon )> Definitions { get; } = Array.AsReadOnly( WorkspaceCommands );

    public IEnumerable<( WorkspaceKind Kind, string Command, string Icon )> Choices => WorkspaceCommands.Where( choice => Contains( choice.Kind ) );

    public bool Contains( WorkspaceKind kind ) => _layouts.ContainsKey( kind );

    public WorkspaceDescriptor For( WorkspaceKind kind ) => _layouts[ kind ];

    /// <summary>Opening a saved project in a smaller edition preserves the stored workspace for the full edition.</summary>
    public WorkspaceDescriptor Current( WorkspaceState state ) => _layouts.GetValueOrDefault( state.ActiveWorkspace ) ?? For( _start ?? WorkspaceCatalog.Legacy( state.Mode ) );

    public static void Register<T>( CommandRegistry<T> router, Func<WorkspaceKind, Task> open, Func<WorkspaceKind, string?> unavailable ) where T : ICommandDeclaration
    {
        foreach ( var ( kind, command, _ ) in WorkspaceCommands )
        {
            router.Register( command, () => open( kind ), () => unavailable( kind ) );
        }
    }
}
