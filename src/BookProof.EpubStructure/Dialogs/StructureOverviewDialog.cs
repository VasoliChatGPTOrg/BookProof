using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The structures of the revision, the files a node can be opened in, and the file the overview opens on.</summary>
public sealed record StructureOverviewRequest( BookStructure Structure, IReadOnlySet<string> Documents, string? ActivePath );

/// <summary>What the overview was closed with: a node to open, or the existing command that edits a structure.</summary>
public sealed record StructureOverviewChoice( StructureNode? Node, string? Command = null );

/// <summary>
/// Shows the table of contents, the spine and the manifest side by side as distinct lists (#463). Choosing a node
/// selects the nodes of the other lists that lead to the same file, so one selection is followed across the structures;
/// a broken reference is stated on its node. The overview changes nothing: it opens a node's exact place, or closes with
/// the command that edits the contents or the manifest.
/// </summary>
public sealed class StructureOverviewDialog : DialogView
{
    private const string EditContentsCommand = "toc";
    public const string EditManifestCommand = "edit-manifest";

    private readonly StructureOverviewRequest _request;
    private readonly Dictionary<StructureNodeKind, ListBox> _lists = [];
    private readonly TextBlock _note;
    private readonly Button _goTo;
    private readonly SuppressionScope _following = new();
    private StructureNode? _chosen;

    public StructureOverviewDialog( StructureOverviewRequest request )
    {
        _request = request;
        Title = EpubStructureText.StructureOverviewCommandTitle;
        Classes.Add( StudioClasses.StructureOverviewDialog );
        var structure = request.Structure;
        var body = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "StructureOverview.Columns" ),
            RowDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.StructureOverview }
        };
        AddList( body, 0, StructureNodeKind.Contents, "StructureOverviewContents", EpubStructureText.StructureOverviewContents );
        AddList( body, 1, StructureNodeKind.Spine, "StructureOverviewSpine", EpubStructureText.StructureOverviewSpine );
        AddList( body, 2, StructureNodeKind.Manifest, "StructureOverviewManifest", EpubStructureText.StructureOverviewManifest );
        _note = Forms.Register( "StructureOverviewNote", WrappedText( "" ) );
        _goTo = Forms.ActionButton( "StructureOverviewGoTo", EpubStructureText.StructureOverviewGoTo, () => Close( new StructureOverviewChoice( _chosen ) ) );
        var close = Forms.ActionButton( "StructureOverviewClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        var contents = Forms.ActionButton( "StructureOverviewEditContents", EpubStructureText.EditTableOfContents, () => Close( new StructureOverviewChoice( null, EditContentsCommand ) ) );
        var manifest = Forms.ActionButton( "StructureOverviewEditManifest", EpubStructureText.StructureOverviewEditManifest, () => Close( new StructureOverviewChoice( null, EditManifestCommand ) ) );
        Content = ChoiceForm(
            [
                DialogTitle( EpubStructureText.StructureOverviewCommandTitle ),
                WrappedText( EpubStructureText.StructureOverviewHelp ),
                Forms.Register( "StructureOverviewSummary", WrappedText( ControlsText.Format( EpubStructureText.StructureOverviewSummary, structure.Contents.Length, structure.Spine.Length, structure.Manifest.Length, structure.Problems ) ) ),
                _note
            ],
            body,
            close,
            contents,
            manifest,
            _goTo );
        Choose( structure.Find( StructureNodeKind.Spine, request.ActivePath ) ?? structure.Nodes.FirstOrDefault( node => node.Problem is not null ) ?? structure.Nodes.FirstOrDefault() );
    }

    public static string Row( StructureNode node, int index )
    {
        var text = node.Kind switch
        {
            StructureNodeKind.Contents => ControlsText.Format( EpubStructureText.StructureOverviewContentsRow, new string( ' ', node.Depth * 2 ), node.Label, node.Detail ),
            StructureNodeKind.Spine => ControlsText.Format( EpubStructureText.StructureOverviewSpineRow, index + 1, node.Label ),
            _ => node.Detail.Length == 0 ? node.Label : ControlsText.Format( EpubStructureText.StructureOverviewManifestRow, node.Label, node.Detail )
        };
        return node.Problem is { } problem ? ControlsText.Format( EpubStructureText.StructureOverviewProblemRow, text, problem ) : text;
    }

    private void AddList( Grid body, int column, StructureNodeKind kind, string name, string title )
    {
        var list = Forms.Register( name,
            new ListBox
            {
                ItemsSource = _request.Structure.Of( kind ).Select( ( node, index ) => new DialogOption<StructureNode>( node, Row( node, index ) ) ).ToArray(),
                ItemTemplate = new FuncDataTemplate<DialogOption<StructureNode>?>( ( option, _ ) => WrappedText( option?.ToString() ?? "" ) ),

                // A stated problem wraps inside its column instead of running out of view.
                [ ScrollViewer.HorizontalScrollBarVisibilityProperty ] = ScrollBarVisibility.Disabled
            },
            title );
        var heading = Text( title, StudioClasses.Strong );
        Grid.SetColumn( heading, column );
        Grid.SetColumn( list, column );
        Grid.SetRow( list, 1 );
        body.Children.Add( heading );
        body.Children.Add( list );
        _lists[ kind ] = list;
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_following.Suppressed && ( list.SelectedItem as DialogOption<StructureNode> )?.Value is { } node )
            {
                Choose( node );
            }
        };
    }

    /// <summary>Selects <paramref name="node"/> and, in the other lists, the first node that leads to the same file.</summary>
    private void Choose( StructureNode? node )
    {
        _chosen = node;
        using ( _following.Enter() )
        {
            var linked = node is null ? [] : _request.Structure.Linked( node );
            foreach ( var ( kind, list ) in _lists )
            {
                var shown = kind == node?.Kind ? node : linked.FirstOrDefault( other => other.Kind == kind );
                list.SelectedIndex = shown is null ? - 1 : _request.Structure.Of( kind ).IndexOf( shown );
                if ( list.SelectedItem is { } item )
                {
                    list.ScrollIntoView( item );
                }
            }

            _note.Text = node switch
            {
                null => EpubStructureText.StructureOverviewEmpty,
                { Problem: { } problem } => problem,
                _ => ControlsText.Format( EpubStructureText.StructureOverviewLinked,
                    node.Label,
                    linked.Count( other => other.Kind == StructureNodeKind.Contents ),
                    linked.Count( other => other.Kind == StructureNodeKind.Spine ),
                    linked.Count( other => other.Kind == StructureNodeKind.Manifest ) )
            };
        }

        Describe( _note, _note.Text );
        _goTo.IsEnabled = node?.Path is { } path && _request.Documents.Contains( path );
    }
}
