using BookProof.App.Shell.Panels;
using static BookProof.Core.WorkspaceDockingState;

namespace BookProof.App;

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

    private Control RibbonToolContent( string pane )
    {
        var gap = _ribbonGaps.GetValueOrDefault( "panel-" + pane );
        var actions = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        switch ( pane )
        {
            case "styles":
                actions.Children.Add( _stylesPanelList );
                actions.Children.Add( Cmd( "new-style", UiText.NewStyle, "plus" ) );
                actions.Children.Add( Cmd( "modify-style", UiText.ModifyStyle, "edit" ) );
                actions.Children.Add( Cmd( "stylesheet", UiText.Stylesheet, "stylesheet" ) );
                break;
            case "issues":
                actions.Children.Add( Row( Text( UiText.ToolSourceContext ), _proofContext ) );
                actions.Children.Add( Row( Text( UiText.ToolSelection ), _proofSelection ) );
                actions.Children.Add( Row( Text( UiText.Language ), _proofLanguage ) );
                _proofingIssuesPanel = new( _names, Cmd( "proof-issue-reveal", UiText.StyleUsageGoTo, "edit" ), ShowSelectedProofingIssue );
                actions.Children.Add( _proofingIssuesPanel.Content );
                foreach ( var id in new[]
                {
                    "proof-check", "replace-proof-issue", "replace-all-proof", "ignore-once", "ignore-all", "add-project-word", "add-personal-word"
                } )
                {
                    actions.Children.Add( Cmd( id, _ribbonGaps.GetValueOrDefault( id )?.Title ?? CommandTitle( id ) ) );
                }
                break;
            case "source":
                actions.Children.Add( _sourcePanelEditor );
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
            case NotesPane:
                actions.Children.Add( NotesPanelContent() );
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
}
