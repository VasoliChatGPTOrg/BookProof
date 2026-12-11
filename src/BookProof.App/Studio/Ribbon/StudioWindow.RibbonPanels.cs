using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ( string Id, string Title, TabItem Tab, DockRegion Region )[] _ribbonToolPanes;
    private ProofingIssuesPanel? _proofingIssuesPanel;
    private ProofingDictionariesPanel? _proofingDictionariesPanel;
    private readonly TextBlock _proofContext = ChromeText( string.Empty );
    private readonly TextBlock _proofLanguage = ChromeText( string.Empty );
    private readonly TextBlock _proofSelection = ChromeText( string.Empty );

    private ( string Id, string Title, TabItem Tab, DockRegion Region )[] BuildRibbonToolPanes() =>
        [ .. AdditionalPanes.Select( pane => ( pane.Id, ToolTitle( pane.Id ), new TabItem
        {
            Tag = pane.Id,
            Header = ToolTitle( pane.Id ),
            Content = RibbonToolContent( pane.Id )
        }, ( DockRegion ) pane.Region ) ) ];

    /// <summary>What a proofing finding offers where it is listed: go to it, correct or ignore it, then the dictionaries.</summary>
    private static readonly string?[] ProofingIssueMenuCommands =
        [ "proof-issue-reveal", "replace-proof-issue", "ignore-once", "ignore-all", null, "add-project-word", "add-personal-word" ];

    private ScrollViewer RibbonToolContent( string pane )
    {
        var gap = _ribbonGaps.GetValueOrDefault( "panel-" + pane );
        var actions = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        switch ( pane )
        {
            case "styles":
                actions.Children.Add( StylesPanelList );
                actions.Children.Add( Cmd( "new-style", UiText.NewStyle, "plus" ) );
                actions.Children.Add( Cmd( "modify-style", UiText.ModifyStyle, "edit" ) );
                actions.Children.Add( Cmd( "stylesheet", UiText.Stylesheet, "stylesheet" ) );
                break;
            case "issues":
                actions.Children.Add( Row( Text( UiText.ToolSourceContext ), _proofContext ) );
                actions.Children.Add( Row( Text( UiText.ToolSelection ), _proofSelection ) );
                actions.Children.Add( Row( Text( UiText.Language ), _proofLanguage ) );
                _proofingIssuesPanel = new( _names, Cmd( "proof-issue-reveal", UiText.StyleUsageGoTo, "edit" ),
                    () => StartCommand( "proof-issue-reveal" ), ShowSelectedProofingIssue, SetProofingSearch, ProofingIssueContext, ChooseProofingReplacement );
                actions.Children.Add( _proofingIssuesPanel.Content );
                foreach ( var id in new[]
                         {
                             "proof-check", "replace-proof-issue", "replace-all-proof", "replace-listed-proof", "ignore-once", "ignore-all", "add-project-word", "add-personal-word"
                         } )
                {
                    actions.Children.Add( Cmd( id, Title( id ) ) );
                }

                // A right-clicked finding is selected by the list, so the menu's commands act on that finding.
                _proofingIssuesPanel.Findings.ContextMenu = CommandMenu( ProofingIssueMenuCommands.Select( id => id is null ? ( ( string, string )? ) null : ( id, Title( id ) ) ) );
                break;
                string Title( string id ) => _ribbonGaps.GetValueOrDefault( id )?.Title ?? CommandTitle( id );
            case "source":
                actions.Children.Add( SourcePanelEditor );
                actions.Children.Add( Cmd( "view-code", UiText.RibbonEditHtml, "code" ) );
                actions.Children.Add( Cmd( "drafts", UiText.RibbonDrafts, "draft" ) );
                break;
            case "dictionaries":
                _proofingDictionariesPanel = new( _names );
                actions.Children.Add( _proofingDictionariesPanel.Content );
                actions.Children.Add( Cmd( "manage-dictionaries", UiText.RibbonManageDictionaries, "dictionary" ) );
                actions.Children.Add( Cmd( "import-dictionary", UiText.RibbonImport, "download" ) );
                actions.Children.Add( Cmd( "export-dictionary", UiText.RibbonExport, "upload" ) );
                break;
            case "bookmarks":
                actions.Children.Add( BookmarksPanelContent() );
                break;
            case AnnotationsPane:
                actions.Children.Add( AnnotationsPanelContent() );
                break;
            case NotesPane:
                actions.Children.Add( NotesPanelContent() );
                break;
            case PublicationPane:
                actions.Children.Add( PublicationPanelContent() );
                break;
            case AutomationPane:
                actions.Children.Add( AutomationPanelContent() );
                break;
            case "history":
                actions.Children.Add( HistoryPanelContent() );
                break;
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

    /// <summary>A named, described command button of a docked panel that runs a panel action rather than a routed command.</summary>
    private Button PanelButton( string name, string label, Action run )
    {
        var button = RegisterControl( _names, name, new Button
        {
            Content = label,
            Classes = { StudioClasses.Command }
        } );
        Describe( button, label );
        button.Click += ( _, _ ) => run();
        return button;
    }
}
