using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ( string Id, string Title, TabItem Tab, DockRegion Region )[] _ribbonToolPanes;
    private ProofingIssuesPanel? _proofingIssuesPanel;

    private ( string Id, string Title, TabItem Tab, DockRegion Region )[] BuildRibbonToolPanes()
    {
        var views = _runtime.Panels.Views<Control>();
        views.Bind<PanelHost<INameScope, Button>>( () => new( _names, ( id, label, icon ) => Cmd( id, label, icon ), () => Session, () => ActiveDraftBuffer ) );
        views.Bind( CreateSourceTool );
        views.Bind( () => Galleries );
        views.Bind( CreateProofingPanel );
#if BOOKPROOF_PUBLISHING
        views.Bind( CreatePublicationPanel );
#endif
        views.Bind( () => Reader );
        views.Bind( () => Notes );
        views.Bind( () => PlanPanel );

        return [ .. _runtime.Panels.Panes.Select( pane => ( pane.Id, ToolTitle( pane.Id ), new TabItem
        {
            Tag = pane.Id,
            Header = ToolTitle( pane.Id ),
            Content = RibbonToolContent( pane.Id, views.Create( pane.Id ) )
        }, ( DockRegion ) pane.Region ) ) ];
    }

    private ScrollViewer RibbonToolContent( string pane, PanelView<Control>? view )
    {
        var gap = _ribbonGaps.GetValueOrDefault( "panel-" + pane );
        var actions = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        if ( view?.OnRefresh is { } refresh )
        {
            ContentControlsChanged += () => refresh( State );
        }
        if ( view is not null )
        {
            actions.Children.Add( view.Content );
        }
        foreach ( var placement in _runtime.Panels.Actions( pane ) )
        {
            actions.Children.Add( Cmd( placement.Command, placement.Label?.Invoke() ?? PanelCommandTitle( placement.Command ), placement.Icon ) );
        }
        if ( gap is not null )
        {
            actions.Children.Add( Cmd( gap.Id, gap.Title ) );
        }

        return new ScrollViewer
        {
            Content = actions
        };
    }

    private string PanelCommandTitle( string id ) => _ribbonGaps.GetValueOrDefault( id )?.Title ?? CommandTitle( id );

    private ProofingIssuesPanel CreateProofingPanel()
    {
        _proofingIssuesPanel = new( _names, Cmd( "proof-issue-reveal", ControlsText.StyleUsageGoTo, "edit" ),
            () => StartCommand( "proof-issue-reveal" ), ReviewIssues.Select, ReviewIssues.Search, ReviewIssues.Context, ChooseProofingReplacement );
        // A right-clicked finding is selected by the list, so the menu's commands act on that finding.
        _proofingIssuesPanel.Findings.ContextMenu = RibbonRenderer.CommandMenu( ProofingIssuesPanel.MenuCommands.Select( id => id is null ? ( ( string, string )? ) null : ( id, PanelCommandTitle( id ) ) ), () => _closed );
        return _proofingIssuesPanel;
    }

    private Button PanelButton( string name, string label, Action run ) => PanelAction( _names, name, label, run );
}
