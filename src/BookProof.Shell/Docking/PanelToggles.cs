using System.Globalization;
using Avalonia.Automation;
using Vipl.BookProof.Shell.Routing;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Shares panel toggles, aliases and accessible state between the ribbon, menus and command search.</summary>
public sealed class PanelToggles
{
    private const string SourceToolPane = "source";
    private const string AnnotationsPane = "annotations";
    public const string PublicationPane = "publication";
    public const string AutomationPane = "automation";
    public const string NotesPane = "notes";

    private const string TogglePanelPrefix = "toggle-panel:";

    /// <summary>The panels the View ribbon shows and hides, in ribbon order, with their icons.</summary>
    private static readonly ( string Pane, string Icon )[] ToggledPanels = [
        ( BookPane, "book" ),
        ( ChangesPane, "compare" ),
        ( InspectorPane, "inspector" ),
        ( ValidationPane, "validation" ),
        ( FindPane, "search" ),
        ( CorrectionPane, "edit" ),
        ( PdfAlignmentPane, "page-anchor" ) ];

    /// <summary>Ribbon commands that name a panel directly; each shares the panel's toggle.</summary>
    private static readonly ( string Command, string Pane )[] PanelCommandAliases = [ ( "panel-styles", "styles" ),
        ( "panel-history", "history" ),
        ( "panel-issues", "issues" ),
        ( "panel-dictionaries", "dictionaries" ),
        ( "panel-source", SourceToolPane ),
        ( "panel-bookmarks", "bookmarks" ),
        ( "panel-annotations", AnnotationsPane ),
        ( "panel-publication", PublicationPane ),
        ( "panel-automation", AutomationPane ) ];

    private readonly HashSet<string> _installed;

    public IReadOnlySet<string> Absent { get; }

    public PanelToggles( IEnumerable<string> installed )
    {
        _installed = [ .. installed ];
        Absent = AbsentPanelCommands( _installed.Contains );
    }

    public static Control[] Buttons( Func<string, string> title, Func<string, string, string, Control> create ) =>
        [ .. ToggledPanels.Where( panel => panel.Pane is not ( BookPane or FindPane ) )
            .Select( panel => create( TogglePanelPrefix + panel.Pane, title( panel.Pane ), panel.Icon ) ) ];

    private static IEnumerable<string> ToggleCommands( string pane ) =>
        PanelCommandAliases.Where( alias => alias.Pane == pane )
            .Select( alias => alias.Command )
            .Prepend( TogglePanelPrefix + pane );

    /// <summary>Apply the edition's fixed omissions to every placement, including controls created after startup.</summary>
    private static HashSet<string> AbsentPanelCommands( Func<string, bool> contains )
    {
        var commands = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var ( pane, _ ) in AdditionalPanes.Where( pane => !contains( pane.Id ) ) )
        {
            commands.UnionWith( ToggleCommands( pane ) );
            switch ( pane )
            {
                case NotesPane:
                    commands.Add( "show-notes" );
                    break;
                case "issues":
                    commands.Add( "layout-proofreading" );
                    break;
            }
        }
        return commands;
    }

    public static void Register( CommandRouter router, Func<string, Task> toggle, Func<string, string?> unavailable )
    {
        Register( router, toggle, unavailable, [] );
    }

    public static void Register( CommandRouter router, Func<string, Task> toggle, Func<string, string?> unavailable, IEnumerable<string> installed )
    {
        foreach ( var pane in Defaults.Select( slot => slot.Id ).Concat( installed.Where( IsModulePane ) ) )
        {
            RegisterToggle( TogglePanelPrefix + pane, pane );
        }
        foreach ( var ( command, pane ) in PanelCommandAliases )
        {
            RegisterToggle( command, pane );
        }
        return;

        void RegisterToggle( string command, string pane ) =>
            router.Register( command, () => toggle( pane ), () => unavailable( pane ) );
    }

    public IEnumerable<CommandDefinition> Aliases( Func<string, string> title, string category ) =>
        PanelCommandAliases.Where( alias => _installed.Contains( alias.Pane ) ).Select( alias => new CommandDefinition( alias.Command, title( alias.Pane ), category ) );

    public void Update( Func<string, bool> isVisible, Func<string, string> title, IReadOnlyDictionary<string, List<Control>> commands )
    {
        foreach ( var pane in ToggledPanels.Select( panel => panel.Pane ).Concat( _installed ) )
        {
            var visible = isVisible( pane );
            var action = ControlsText.Format( ShellText.ToolPanelAction, visible ? ShellText.Hide : ShellText.Show, title( pane ).ToLower( CultureInfo.CurrentUICulture ) );
            foreach ( var control in ToggleCommands( pane ).SelectMany( id => commands.GetValueOrDefault( id ) ?? [] ) )
            {
                control.Classes.Set( StudioClasses.PanelShown, visible );
                if ( control is MenuItem item )
                {
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    item.IsChecked = visible;
                }
                AutomationProperties.SetName( control, action );
                ToolTip.SetTip( control, action );
            }
        }
    }
}
