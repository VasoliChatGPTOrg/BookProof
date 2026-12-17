using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ( string Id, string Title, TabItem Tab, DockRegion Region )[] _ribbonToolPanes;
    private ProofingIssuesPanel? _proofingIssuesPanel;
    private readonly TextBlock _proofContext = ChromeText( string.Empty );
    private readonly TextBlock _proofLanguage = ChromeText( string.Empty );
    private readonly TextBlock _proofSelection = ChromeText( string.Empty );

    private ( string Id, string Title, TabItem Tab, DockRegion Region )[] BuildRibbonToolPanes()
    {
        var views = _runtime.Panels.Views<Control>();
        views.Bind<PanelHost<INameScope, Button>>( () => new( _names, ( id, label, icon ) => Cmd( id, label, icon ), () => Session, () => ActiveDraftBuffer ) );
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

    /// <summary>What a proofing finding offers where it is listed: go to it, correct or ignore it, then the dictionaries.</summary>
    private static readonly string?[] ProofingIssueMenuCommands =
        [ "proof-issue-reveal", "replace-proof-issue", "ignore-once", "ignore-all", null, "add-project-word", "add-personal-word" ];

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
        Control[] controls = view is null ? PanelControls( pane ) : [ view.Content ];
        foreach ( var control in controls )
        {
            actions.Children.Add( control );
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

    // Panels that still need window-specific editing services use their adapters here.
    private Control[] PanelControls( string pane ) => pane switch
    {
        "styles" => [ StylesPanelList ],
        "issues" => ProofingPanelControls(),
        PanelToggles.SourceToolPane => [ SourcePanelEditor ],
#if BOOKPROOF_PUBLISHING
        PanelToggles.PublicationPane => [ PublicationPanelContent() ],
#endif
        _ => []
    };

    private string PanelCommandTitle( string id ) => _ribbonGaps.GetValueOrDefault( id )?.Title ?? CommandTitle( id );

    private Control[] ProofingPanelControls()
    {
        _proofingIssuesPanel = new( _names, Cmd( "proof-issue-reveal", ControlsText.StyleUsageGoTo, "edit" ),
            () => StartCommand( "proof-issue-reveal" ), ShowSelectedProofingIssue, SetProofingSearch, ProofingIssueContext, ChooseProofingReplacement );
        // A right-clicked finding is selected by the list, so the menu's commands act on that finding.
        _proofingIssuesPanel.Findings.ContextMenu = CommandMenu( ProofingIssueMenuCommands.Select( id => id is null ? ( ( string, string )? ) null : ( id, PanelCommandTitle( id ) ) ) );
        return [ Row( Text( UiText.ToolSourceContext ), _proofContext ),
            Row( Text( UiText.ToolSelection ), _proofSelection ),
            Row( Text( ControlsText.Language ), _proofLanguage ),
            _proofingIssuesPanel.Content ];
    }

    private Button PanelButton( string name, string label, Action run ) => PanelAction( _names, name, label, run );
}
