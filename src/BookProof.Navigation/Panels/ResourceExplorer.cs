using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.Navigation;

public sealed record ExplorerResource( BookSide Side, string Path );

public sealed record ExplorerHeading( DocumentLocation Location, string Label, int Revision );

/// <summary>Rebuilds the resource tree from the current book and its valid draft headings.</summary>
public sealed class ResourceExplorer( Func<EditingSession> current )
{
    private EditingSession Session => current();

    private WorkspaceState State => Session.Workspace;

    public void Attach( TreeView tree, IBookNavigationHost host, Action<ExplorerResource> inspect, Func<string> title )
    {
        tree.SelectionChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( host.IsClosed || host.IsRendering || tree.SelectedItem is not TreeViewItem { Tag: { } target } )
                return;
            if ( target is ExplorerResource resource )
            {
                inspect( resource );
                return;
            }
            var session = Session;
            try
            {
                await host.OpenAsync( target );
            }
            catch ( Exception ex )
            {
                if ( !host.IsClosed && ReferenceEquals( session, Session ) )
                {
                    host.Report( ex, title() );
                }
            }
        } );
    }

    private static FuncDataTemplate<string?> TreeChromeHeader( TreeView tree, int depth ) => new( ( value, _ ) =>
    {
        var label = ChromeText( value ?? "" );
        label.Bind( Layoutable.MaxWidthProperty, tree.GetObservable( Visual.BoundsProperty, bounds => Math.Max( 24, bounds.Width - 32 - depth * 18 ) ) );
        return label;
    } );

    private static IEnumerable<TreeViewItem> ExplorerNodes( ItemsControl parent )
    {
        foreach ( var item in parent.Items.OfType<TreeViewItem>() )
        {
            yield return item;
            foreach ( var child in ExplorerNodes( item ) )
            {
                yield return child;
            }
        }
    }

    /// <summary>Tree state carried through one explorer rebuild: whether it is the first fill and which nodes were expanded.</summary>
    private sealed record ExplorerBuild( TreeView Tree, bool Initial, HashSet<object> Expanded )
    {
        internal TreeViewItem Branch( string text, string key, bool defaultExpanded = false, int depth = 2 )
        {
            var branch = new TreeViewItem
            {
                Header = text,
                HeaderTemplate = TreeChromeHeader( Tree, depth ),
                Tag = key,
                IsExpanded = Initial ? defaultExpanded : Expanded.Contains( key )
            };
            ToolTip.SetTip( branch, text );
            return branch;
        }
    }

    public void Refresh( TreeView tree, ExplorerResource? inspected )
    {
        var build = new ExplorerBuild( tree,
            tree.ItemCount == 0,
            [ .. ExplorerNodes( tree ).Where( n => n is { IsExpanded: true, Tag: not null } ).Select( n => n.Tag! ) ] );
        var selected = ( tree.SelectedItem as TreeViewItem )?.Tag;
        if ( selected is ExplorerResource && inspected is null )
        {
            selected = null;
        }

        // A document or heading of another document would name the wrong one as focused; the active document replaces it.
        var remembered = selected switch
        {
            DocumentLocation document => document,
            ExplorerHeading heading => heading.Location,
            _ => null
        };
        if ( remembered is not null && ( remembered.Side != State.ActiveSide || remembered.Path != State.ActivePath ) )
        {
            selected = null;
        }

        selected ??= State.ActivePath is null ? null : new DocumentLocation( State.ActiveSide, State.ActivePath );
        tree.Items.Clear();
        foreach ( var ( side, book ) in new[]
        {
            ( BookSide.Revision, Session.Project.After ),
            ( BookSide.Original, Session.Project.Before )
        } )
        {
            if ( book is not null )
            {
                tree.Items.Add( ExplorerBookRoot( build, side, book ) );
            }
        }
        foreach ( var root in tree.Items.OfType<TreeViewItem>() )
        {
            RestoreExplorerSelection( tree, root, selected );
        }
    }

    /// <summary>A book with one folder per resource group, the text group expanded on first fill.</summary>
    private TreeViewItem ExplorerBookRoot( ExplorerBuild build, BookSide side, Book book )
    {
        var root = build.Branch( ControlsText.Format( ControlsText.TwoPartDetail, side, book.Name ) + ( side == BookSide.Original ? NavigationText.ReadOnlySuffix : "" ), side + ":root", true, 1 );
        AutomationProperties.SetName( root, ControlsText.Format( NavigationText.Book2, side, book.Name, side == BookSide.Original ? NavigationText.ReadOnlyCommaSuffix : "" ) );
        var catalog = book.GetResourceCatalog();
        foreach ( var group in Enum.GetValues<ResourceGroup>() )
        {
            var resources = catalog.Where( r => r.Group == group ).ToArray();
            var folder = build.Branch( ControlsText.Format( NavigationText.ResourceGroupCount, ResourceGroupLabel( group ), resources.Length ), side + ":group:" + group, group == ResourceGroup.Text );
            foreach ( var resource in resources )
            {
                folder.Items.Add( ExplorerResourceItem( build, side, book, resource ) );
            }
            root.Items.Add( folder );
        }
        return root;
    }

    /// <summary>A resource with its spine position, role and size; content documents list their outline headings.</summary>
    private TreeViewItem ExplorerResourceItem( ExplorerBuild build, BookSide side, Book book, BookResource resource )
    {
        var location = new DocumentLocation( side, resource.Path );
        var readOnly = !Session.CanEditSource( side, resource.Path );
        var role = readOnly ? ControlsText.ReadOnly : NavigationText.EditableRevision;
        var title = ( resource.SpineIndex is { } index ? $"{index:00} · " : resource.IsContent ? NavigationText.AuxiliaryPrefix : "" ) + resource.Path;
        var file = new TreeViewItem
        {
            Header = title,
            HeaderTemplate = TreeChromeHeader( build.Tree, 3 ),
            Tag = resource.IsText ? location : new ExplorerResource( side, resource.Path ),
            IsExpanded = build.Expanded.Contains( location )
        };
        Describe( file, ControlsText.Format( NavigationText.ExplorerResourceDescription, side, resource.Path, role, resource.MediaType, resource.ByteLength ) );
        if ( resource.IsContent )
        {
            AddExplorerHeadings( build.Tree, file, book, location, role );
        }

        return file;
    }

    /// <summary>Outline headings from the valid draft preview, or the committed source, bound to the draft revision they describe.</summary>
    private void AddExplorerHeadings( TreeView tree, TreeViewItem file, Book book, DocumentLocation location, string role )
    {
        var buffer = Session.FindBuffer( location.Side, location.Path );
        var source = buffer?.ValidPreview ?? book.GetDocumentSource( location.Path );
        foreach ( var mark in SourceOutline.Read( source ) )
        {
            var heading = new TreeViewItem
            {
                Header = mark.Label,
                HeaderTemplate = TreeChromeHeader( tree, 4 ),
                Tag = new ExplorerHeading( location with
                {
                    ElementId = mark.Id,
                    SourceOffset = mark.Offset
                },
                    mark.Label,
                    buffer?.Revision ?? 0 )
            };
            AutomationProperties.SetName( heading, ControlsText.Format( NavigationText.SourceLine2, location.Side, location.Path, mark.Label, mark.Line, role ) );
            file.Items.Add( heading );
            ToolTip.SetTip( heading,
                mark.Kind == SourceLandmarkKind.PrintedPage ? ControlsText.Format( NavigationText.PrintedEPUBLabelThisIsNotAnEditorSheet, mark.PrintedLabel, location.Path, mark.Line ) : ControlsText.Format( NavigationText.SourceLine3, mark.Label, location.Path, mark.Line ) );
        }
    }

    /// <summary>Selects the node whose tag equals the previous selection and expands its ancestors.</summary>
    private static bool RestoreExplorerSelection( TreeView tree, TreeViewItem item, object? selected )
    {
        if ( Equals( item.Tag, selected ) )
        {
            tree.SelectedItem = item;
            return true;
        }
        var contains = item.Items.OfType<TreeViewItem>().Any( child => RestoreExplorerSelection( tree, child, selected ) );
        if ( contains )
        {
            item.IsExpanded = true;
        }

        return contains;
    }

    public static string ResourceGroupLabel( ResourceGroup group ) => group switch
    {
        ResourceGroup.Text => NavigationText.TextResources,
        ResourceGroup.Styles => NavigationText.StyleResources,
        ResourceGroup.Images => NavigationText.ImageResources,
        ResourceGroup.Fonts => NavigationText.FontResources,
        ResourceGroup.Package => NavigationText.PackageAndNavigation,
        _ => NavigationText.OtherResources
    };
}
