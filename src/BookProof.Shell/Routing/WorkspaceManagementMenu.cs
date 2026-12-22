namespace Vipl.BookProof.Shell.Routing;

/// <summary>The layout picker and command palette share identities, translated titles and icons.</summary>
public static class WorkspaceManagementMenu
{
    private const string SaveLayoutAsCommand = "layout-save-as";
    private const string ManageLayoutsCommand = "layout-manage";
    private const string CustomizeWorkspaceCommand = "workspace-customize";
    private const string ManageWorkspacesCommand = "workspace-manage";
    private const string ImportWorkspaceCommand = "workspace-import";
    private const string ExportWorkspaceCommand = "workspace-export";

    public static IEnumerable<( string Id, string Title, string Icon )> Layouts =>
    [
        ( SaveLayoutAsCommand, ShellText.SaveCurrentLayoutCommand, "save" ),
        ( ManageLayoutsCommand, ShellText.ManageLayoutsCommand, "settings" )
    ];

    public static IEnumerable<( string Id, string Title, string Icon )> Workspaces =>
    [
        ( CustomizeWorkspaceCommand, ShellText.CustomizeRibbonCommand, "panels" ),
        ( ManageWorkspacesCommand, ShellText.ManageWorkspacesCommand, "settings" ),
        ( ImportWorkspaceCommand, ShellText.ImportWorkspaceCommand, "open" ),
        ( ExportWorkspaceCommand, ShellText.ExportWorkspaceCommand, "save" )
    ];

    public static IEnumerable<CommandDefinition> Definitions( string category ) =>
        Layouts.Concat( Workspaces ).Select( action => new CommandDefinition( action.Id, action.Title, category, Icon: action.Icon ) );

    public static void RegisterLayouts( CommandRouter router, Func<Task> save, Func<Task> manage, Func<string?> unavailable )
    {
        router.Register( SaveLayoutAsCommand, save, unavailable );
        router.Register( ManageLayoutsCommand, manage );
    }

    public static void RegisterWorkspaces( CommandRouter router, Func<Task> customize, Func<Task> manage, Func<Task> export, Func<Task> import )
    {
        router.Register( CustomizeWorkspaceCommand, customize );
        router.Register( ManageWorkspacesCommand, manage );
        router.Register( ExportWorkspaceCommand, export );
        router.Register( ImportWorkspaceCommand, import );
    }
}
