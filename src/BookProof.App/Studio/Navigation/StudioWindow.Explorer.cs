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

    private void RefreshBookExplorer()
    {
        var tree = _bookTreeControl;
        var expanded = ExplorerNodes( tree ).Where( n => n.IsExpanded && n.Tag is not null ).Select( n => n.Tag! ).ToHashSet();
        var initial = tree.ItemCount == 0;
        var selected = ( tree.SelectedItem as TreeViewItem )?.Tag;
        if ( selected is ExplorerResource && _inspectedResource is null )
        {
            selected = null;
        }

        selected ??= State.ActivePath is null ? null : new DocumentLocation( State.ActiveSide, State.ActivePath );
        tree.Items.Clear();
        TreeViewItem Branch( string text, string key, bool defaultExpanded = false, int depth = 2 )
        {
            var branch = new TreeViewItem
            {
                Header = text,
                HeaderTemplate = TreeChromeHeader( tree, depth ),
                Tag = key,
                IsExpanded = initial ? defaultExpanded : expanded.Contains( key )
            };
            ToolTip.SetTip( branch, text );
            return branch;
        }
        foreach ( var ( side, book ) in new[]
        {
            ( BookSide.Revision, Session.Project.After ),
            ( BookSide.Original, Session.Project.Before )
        } )
        {
            if ( book is null )
                continue;
            var root = Branch( UiText.Format( UiText.TwoPartDetail, side, book.Name ) + ( side == BookSide.Original ? UiText.ReadOnlySuffix : "" ), side + ":root", true, 1 );
            AutomationProperties.SetName( root, UiText.Format( UiText.Book2, side, book.Name, side == BookSide.Original ? UiText.ReadOnlyCommaSuffix : "" ) );
            var catalog = book.GetResourceCatalog();
            foreach ( var group in Enum.GetValues<ResourceGroup>() )
            {
                var resources = catalog.Where( r => r.Group == group ).ToArray();
                var label = ResourceGroupLabel( group );
                var folder = Branch( UiText.Format( UiText.ResourceGroupCount, label, resources.Length ), side + ":group:" + group, group == ResourceGroup.Text );
                foreach ( var resource in resources )
                {
                    var location = new DocumentLocation( side, resource.Path );
                    var readOnly = side == BookSide.Original || !resource.IsContent;
                    var role = readOnly ? UiText.ReadOnly : UiText.EditableRevision;
                    var title = ( resource.SpineIndex is { } index ? $"{index:00} · " : resource.IsContent ? UiText.AuxiliaryPrefix : "" ) + resource.Path;
                    var file = new TreeViewItem
                    {
                        Header = title,
                        HeaderTemplate = TreeChromeHeader( tree, 3 ),
                        Tag = resource.IsText ? ( object ) location : new ExplorerResource( side, resource.Path ),
                        IsExpanded = expanded.Contains( location )
                    };
                    var description = UiText.Format( UiText.ExplorerResourceDescription, side, resource.Path, role, resource.MediaType, resource.ByteLength );
                    Describe( file, description );
                    if ( resource.IsContent )
                    {
                        var buffer = Session.FindBuffer( side, resource.Path );
                        var source = buffer?.ValidPreview ?? book.GetDocumentSource( resource.Path );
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
                            AutomationProperties.SetName( heading, UiText.Format( UiText.SourceLine2, side, resource.Path, mark.Label, mark.Line, role ) );
                            file.Items.Add( heading );
                            ToolTip.SetTip( heading,
                                mark.Kind == SourceLandmarkKind.PrintedPage ? UiText.Format( UiText.PrintedEPUBLabelThisIsNotAnEditorSheet, mark.PrintedLabel, resource.Path, mark.Line ) : UiText.Format( UiText.SourceLine3, mark.Label, resource.Path, mark.Line ) );
                        }
                    }
                    folder.Items.Add( file );
                }
                root.Items.Add( folder );
            }
            tree.Items.Add( root );
        }
        bool Restore( TreeViewItem item )
        {
            if ( Equals( item.Tag, selected ) )
            {
                tree.SelectedItem = item;
                return true;
            }
            var contains = item.Items.OfType<TreeViewItem>().Any( Restore );
            if ( contains )
            {
                item.IsExpanded = true;
            }

            return contains;
        }
        foreach ( var root in tree.Items.OfType<TreeViewItem>() )
        {
            Restore( root );
        }

        if ( _inspectedResource is { } resourceSelection )
        {
            ShowResourceInspection( resourceSelection, false );
        }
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
        _inspectorTabsControl.SelectedIndex = ( int ) InspectorTab.Structure;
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
