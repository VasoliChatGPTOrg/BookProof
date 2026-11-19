using Avalonia.Automation;

namespace BookProof.App;

internal sealed record ExplorerResource( BookSide Side, string Path );

internal sealed record ExplorerHeading( DocumentLocation Location, string Label, int Revision );

public sealed partial class StudioWindow
{
    private ExplorerResource? _inspectedResource;

    private void RefreshBookOutline()
    {
        var rendering = _rendering;
        _rendering = true;
        try
        {
            RefreshBookExplorer();
        }
        finally
        {
            _rendering = rendering;
        }
    }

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

    private void RefreshBookExplorer()
    {
        var tree = _bookTreeControl;
        var build = new ExplorerBuild( tree,
            tree.ItemCount == 0,
            ExplorerNodes( tree ).Where( n => n.IsExpanded && n.Tag is not null ).Select( n => n.Tag! ).ToHashSet() );
        var selected = ( tree.SelectedItem as TreeViewItem )?.Tag;
        if ( selected is ExplorerResource && _inspectedResource is null )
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

        if ( _inspectedResource is { } resourceSelection )
        {
            ShowResourceInspection( resourceSelection, false );
        }
    }

    /// <summary>A book with one folder per resource group, the text group expanded on first fill.</summary>
    private TreeViewItem ExplorerBookRoot( ExplorerBuild build, BookSide side, Book book )
    {
        var root = build.Branch( UiText.Format( UiText.TwoPartDetail, side, book.Name ) + ( side == BookSide.Original ? UiText.ReadOnlySuffix : "" ), side + ":root", true, 1 );
        AutomationProperties.SetName( root, UiText.Format( UiText.Book2, side, book.Name, side == BookSide.Original ? UiText.ReadOnlyCommaSuffix : "" ) );
        var catalog = book.GetResourceCatalog();
        foreach ( var group in Enum.GetValues<ResourceGroup>() )
        {
            var resources = catalog.Where( r => r.Group == group ).ToArray();
            var folder = build.Branch( UiText.Format( UiText.ResourceGroupCount, ResourceGroupLabel( group ), resources.Length ), side + ":group:" + group, group == ResourceGroup.Text );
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
        var readOnly = side == BookSide.Original || !resource.IsContent;
        var role = readOnly ? UiText.ReadOnly : UiText.EditableRevision;
        var title = ( resource.SpineIndex is { } index ? $"{index:00} · " : resource.IsContent ? UiText.AuxiliaryPrefix : "" ) + resource.Path;
        var file = new TreeViewItem
        {
            Header = title,
            HeaderTemplate = TreeChromeHeader( build.Tree, 3 ),
            Tag = resource.IsText ? ( object ) location : new ExplorerResource( side, resource.Path ),
            IsExpanded = build.Expanded.Contains( location )
        };
        Describe( file, UiText.Format( UiText.ExplorerResourceDescription, side, resource.Path, role, resource.MediaType, resource.ByteLength ) );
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
        foreach ( var mark in Book.GetSourceOutline( source ) )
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
            AutomationProperties.SetName( heading, UiText.Format( UiText.SourceLine2, location.Side, location.Path, mark.Label, mark.Line, role ) );
            file.Items.Add( heading );
            ToolTip.SetTip( heading,
                mark.Kind == SourceLandmarkKind.PrintedPage ? UiText.Format( UiText.PrintedEPUBLabelThisIsNotAnEditorSheet, mark.PrintedLabel, location.Path, mark.Line ) : UiText.Format( UiText.SourceLine3, mark.Label, location.Path, mark.Line ) );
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

    private void ShowResourceInspection( ExplorerResource selected, bool reveal = true )
    {
        var book = Session.BookFor( selected.Side );
        var resource = book?.FindResource( selected.Path );
        if ( resource is null )
        {
            ClearResourceInspection();
            return;
        }
        _inspectedResource = selected;
        var details = _resourceDetailsControl;
        details.Text = UiText.Format( UiText.CommittedBytesReadOnlyResourceMetadataPreviewAndReplacement, selected.Side, book!.Name, resource.Path, resource.Group, resource.MediaType, resource.ByteLength );
        details.IsVisible = true;
        _paragraphStructureControl.IsVisible = false;
        if ( !reveal )
            return;
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspectorTabsControl, InspectorTab.Structure );
        GlobalStatus.Text = UiText.Format( UiText.ResourceMetadataInInspector, selected.Side, resource.Path );
    }

    private void ClearResourceInspection()
    {
        _inspectedResource = null;
        _resourceDetailsControl.IsVisible = false;
        _paragraphStructureControl.IsVisible = true;
    }

    private static string ResourceGroupLabel( ResourceGroup group ) => group switch
    {
        ResourceGroup.Text => UiText.TextResources,
        ResourceGroup.Styles => UiText.StyleResources,
        ResourceGroup.Images => UiText.ImageResources,
        ResourceGroup.Fonts => UiText.FontResources,
        ResourceGroup.Package => UiText.PackageAndNavigation,
        _ => UiText.OtherResources
    };
}
