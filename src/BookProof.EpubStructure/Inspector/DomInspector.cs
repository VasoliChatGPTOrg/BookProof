using System.Xml;
using AngleSharp.Dom;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Coordinates the inspector tree with its breadcrumb and navigates both to the selected source element.</summary>
public sealed class DomInspector( TreeView tree, WrapPanel breadcrumb, Func<DocumentLocation, Task> navigate, Action<Exception> failed )
{
    /// <summary>A level lists at most this many children, with a note for the rest, so a long chapter stays responsive.</summary>
    private const int MaximumDomChildren = 200;

    private ( string Source, ImmutableArray<DomNode> Nodes )? _domOutline;
    private ( BookSide Side, string Path, DomNode Node )? _domInspected;
    private readonly SuppressionScope _showingDom = new();
    private bool _domTreeAttached;

    /// <summary>
    /// Shows the inspected element's path from body as a breadcrumb and as a DOM tree of that path, each level with
    /// its child elements. Choosing a breadcrumb item or tree node selects that element in Code and Design.
    /// </summary>
    public void Show( BookSide side, string path, DesignDocument model, IElement inspected )
    {
        if ( model.CurrentSourceOffset( inspected ) is not { } offset )
        {
            Clear();
            return;
        }

        var source = model.Source;
        if ( _domOutline is not { } outline || outline.Source != source )
        {
            try
            {
                outline = ( source, DomOutline.Read( source ) );
            }
            catch ( XmlException )
            {
                Clear();
                return;
            }

            _domOutline = outline;
        }

        var trail = DomOutline.Breadcrumb( outline.Nodes, offset );
        if ( trail.Length == 0 )
        {
            Clear();
            return;
        }

        _domInspected = ( side, path, trail[ ^ 1 ] );
        if ( !_domTreeAttached )
        {
            _domTreeAttached = true;
            tree.SelectionChanged += ( _, _ ) =>
            {
                // Selecting the inspected element again, also when the tree is rebuilt, never navigates.
                if ( !_showingDom.Suppressed && tree.SelectedItem is TreeViewItem { Tag: DomNode node } && _domInspected is { } latest && node != latest.Node )
                {
                    Navigation = SelectDomNodeAsync( latest.Side, latest.Path, node );
                }
            };
        }

        using ( _showingDom.Enter() )
        {
            breadcrumb.Children.Clear();
            foreach ( var node in trail )
            {
                if ( breadcrumb.Children.Count > 0 )
                {
                    breadcrumb.Children.Add( Text( EpubStructureText.BreadcrumbSeparator, StudioClasses.Muted ) );
                }

                var crumb = new Button
                {
                    Content = DomLabel( node ),
                    Tag = node,
                    Classes = { StudioClasses.BreadcrumbItem }
                };
                Describe( crumb, ControlsText.Format( EpubStructureText.SelectElement, DomLabel( node ) ) );
                crumb.Click += ( _, _ ) => Navigation = SelectDomNodeAsync( side, path, node );
                breadcrumb.Children.Add( crumb );
            }

            tree.Items.Clear();
            tree.Items.Add( DomItem( outline.Nodes, trail, 0 ) );
        }
    }

    /// <summary>The navigation that a breadcrumb item or DOM tree node started; tests wait for it.</summary>
    public Task Navigation { get; private set; } = Task.CompletedTask;

    /// <summary>The tree item for the path element at <paramref name="level"/>, expanded with its children down to the inspected element.</summary>
    private static TreeViewItem DomItem( ImmutableArray<DomNode> nodes, ImmutableArray<DomNode> trail, int level )
    {
        var node = trail[ level ];
        var item = new TreeViewItem
        {
            Header = DomLabel( node ),
            Tag = node,
            IsExpanded = true
        };
        var children = DomOutline.Children( nodes, node ).ToArray();
        foreach ( var child in children.Take( MaximumDomChildren ) )
        {
            item.Items.Add( level + 1 < trail.Length && child == trail[ level + 1 ] ? DomItem( nodes, trail, level + 1 ) : new TreeViewItem
            {
                Header = DomLabel( child ),
                Tag = child
            } );
        }

        if ( children.Length > MaximumDomChildren )
        {
            item.Items.Add( new TreeViewItem
            {
                Header = ControlsText.Format( EpubStructureText.MoreDomElements, children.Length - MaximumDomChildren ),
                IsEnabled = false
            } );
        }

        if ( level == trail.Length - 1 )
        {
            item.IsSelected = true;
        }

        return item;
    }

    public void Clear()
    {
        _domInspected = null;
        breadcrumb.Children.Clear();
        tree.Items.Clear();
    }

    private static string DomLabel( DomNode node )
    {
        var label = node.Name;
        if ( node.Id is { Length: > 0 } id )
        {
            label += "#" + id;
        }

        return node.Classes?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) is { Length: > 0 } classes ? label + "." + string.Join( ".", classes ) : label;
    }

    private async Task SelectDomNodeAsync( BookSide side, string path, DomNode node )
    {
        try
        {
            await navigate( new DocumentLocation( side, path )
            {
                SourceOffset = node.Start
            } );
        }
        catch ( Exception error )
        {
            failed( error );
        }
    }
}
