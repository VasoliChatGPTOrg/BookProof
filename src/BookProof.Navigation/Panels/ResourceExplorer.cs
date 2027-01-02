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
            if ( host.Closed || host.Rendering || tree.SelectedItem is not TreeViewItem { Tag: { } target } )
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
                if ( !host.Closed && ReferenceEquals( session, Session ) )
                {
                    host.Report( ex, title() );
                }
            }
        } );
    }

    private static FuncDataTemplate<string?> TreeChromeHeader( TreeView tree, int depth, string? path, string? error = null ) => new( ( value, _ ) =>
    {
        Control label = ChromeText( ( path is null ? value : value?.Split( '\n', 2 )[ 0 ] ) ?? "" );
        if ( path is not null || error is not null )
        {
            var lines = new StackPanel
            {
                Children = { label }
            };
            if ( path is not null )
            {
                lines.Children.Add( WrappedText( path ) );
            }
            if ( error is not null )
            {
                lines.Children.Add( WrappedText( error ) );
            }
            label = lines;
        }
        label.Bind( Layoutable.MaxWidthProperty, tree.GetObservable( Visual.BoundsProperty, bounds => Math.Max( 24, bounds.Width - 32 - depth * 18 ) ) );
        return label;
    } );

    /// <summary>What a file and its headings show. While none of it changes, the nodes stay as they are.</summary>
    private sealed record ShownFile( BookResource Resource, bool ReadOnly, string? Source, int Revision );

    private readonly Dictionary<string, TreeViewItem> _branches = new( StringComparer.Ordinal );
    private readonly Dictionary<( BookSide Side, string Path ), ( ShownFile Shown, TreeViewItem Node, string? SeparatePath )> _files = [];

    /// <summary>Keep the last valid outline while the draft changes. Updating the diagnostic requires no XHTML parse.</summary>
    public void RefreshDiagnostics( TreeView tree )
    {
        foreach ( var buffer in Session.Buffers )
        {
            if ( _files.TryGetValue( ( buffer.Side, buffer.Path ), out var file ) )
            {
                ShowDiagnostic( tree, file.Node, file.SeparatePath, buffer.Error );
            }
        }
    }

    private static void ShowDiagnostic( TreeView tree, TreeViewItem file, string? path, string? error )
    {
        if ( ( AutomationProperties.GetHelpText( file ) ?? "" ) == ( error ?? "" ) )
            return;
        file.HeaderTemplate = TreeChromeHeader( tree, 3, path, error );
        AutomationProperties.SetHelpText( file, error ?? "" );
        var name = AutomationProperties.GetName( file );
        ToolTip.SetTip( file, error is null ? name : $"{name}\n{error}" );
    }

    /// <summary>How many nodes were created since the start (#62: the tree of a large book is not built again when nothing in it changed).</summary>
    public int CreatedNodes { get; private set; }

    /// <summary>
    /// Shows the books as they are now. Nodes of files that did not change stay in the tree, because attaching those of a large book again takes seconds.
    /// A tree filled for the first time opens the folder of the text; afterwards the reader's own choice stays.
    /// </summary>
    public void Refresh( TreeView tree, ExplorerResource? inspected )
    {
        var initial = tree.ItemCount == 0;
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
        List<TreeViewItem> roots = [];
        foreach ( var ( side, book ) in new[]
        {
            ( BookSide.Revision, Session.Project.After ),
            ( BookSide.Original, Session.Project.Before )
        } )
        {
            if ( book is null )
            {
                Forget( side );
            }
            else
            {
                roots.Add( BookRoot( tree, initial, side, book ) );
            }
        }

        Place( tree.Items, roots );
        RestoreSelection( tree, selected );
    }

    private void Forget( BookSide side )
    {
        foreach ( var key in _branches.Keys.Where( key => key.StartsWith( side + ":", StringComparison.Ordinal ) ).ToArray() )
        {
            _branches.Remove( key );
        }

        ForgetFiles( side, [] );
    }

    private void ForgetFiles( BookSide side, HashSet<string> kept )
    {
        foreach ( var key in _files.Keys.Where( key => key.Side == side && !kept.Contains( key.Path ) ).ToArray() )
        {
            _files.Remove( key );
        }
    }

    /// <summary>Puts new nodes in the place of those that differ, which stand between the first and the last nodes that both have in common.</summary>
    private static void Place( ItemCollection items, IReadOnlyList<TreeViewItem> nodes )
    {
        var common = Math.Min( items.Count, nodes.Count );
        var above = Enumerable.Range( 0, common ).TakeWhile( index => ReferenceEquals( items[ index ], nodes[ index ] ) ).Count();
        var below = Enumerable.Range( 1, common - above ).TakeWhile( index => ReferenceEquals( items[ ^ index ], nodes[ ^ index ] ) ).Count();
        for ( var index = items.Count - below - 1; index >= above; index -- )
        {
            items.RemoveAt( index );
        }

        for ( var index = above; index < nodes.Count - below; index ++ )
        {
            items.Insert( index, nodes[ index ] );
        }
    }

    private TreeViewItem Node( TreeView tree, string text, object tag, int depth, bool expanded = false, string? path = null )
    {
        CreatedNodes ++;
        return new()
        {
            Header = text,
            HeaderTemplate = TreeChromeHeader( tree, depth, path ),
            Tag = tag,
            IsExpanded = expanded
        };
    }

    private TreeViewItem Branch( TreeView tree, string text, string key, bool expanded, int depth = 2 )
    {
        if ( !_branches.TryGetValue( key, out var branch ) )
        {
            _branches[ key ] = branch = Node( tree, text, key, depth, expanded );
        }

        branch.Header = text;
        ToolTip.SetTip( branch, text );
        return branch;
    }

    /// <summary>A book with one folder per resource group, the text group expanded on first fill.</summary>
    private TreeViewItem BookRoot( TreeView tree, bool initial, BookSide side, Book book )
    {
        var root = Branch( tree, ControlsText.Format( ControlsText.TwoPartDetail, side, book.Name ) + ( side == BookSide.Original ? NavigationText.ReadOnlySuffix : "" ), side + ":root", initial, 1 );
        AutomationProperties.SetName( root, ControlsText.Format( NavigationText.Book2, side, book.Name, side == BookSide.Original ? NavigationText.ReadOnlyCommaSuffix : "" ) );
        var catalog = book.GetResourceCatalog();
        List<TreeViewItem> folders = [];
        foreach ( var group in Enum.GetValues<ResourceGroup>() )
        {
            var resources = catalog.Where( r => r.Group == group ).ToArray();
            var folder = Branch( tree, ControlsText.Format( NavigationText.ResourceGroupCount, ResourceGroupLabel( group ), resources.Length ), side + ":group:" + group, initial && group == ResourceGroup.Text );
            Place( folder.Items, [ .. resources.Select( resource => FileNode( tree, side, book, resource ) ) ] );
            folders.Add( folder );
        }

        Place( root.Items, folders );
        ForgetFiles( side, [ .. catalog.Select( resource => resource.Path ) ] );
        return root;
    }

    /// <summary>A resource with its spine position, role and size; content documents list their outline headings.</summary>
    private TreeViewItem FileNode( TreeView tree, BookSide side, Book book, BookResource resource )
    {
        // Outline headings come from the valid draft preview, or the committed source, and are bound to the draft revision they describe.
        var buffer = resource.IsText ? Session.FindBuffer( side, resource.Path ) : null;
        ShownFile shown = new( resource, !Session.CanEditSource( side, resource.Path ),
            resource.IsContent ? buffer?.ValidPreview ?? book.GetDocumentSource( resource.Path ) : null, buffer?.Revision ?? 0 );
        var known = _files.TryGetValue( ( side, resource.Path ), out var previous );
        if ( known && previous.Shown == shown )
        {
            ShowDiagnostic( tree, previous.Node, previous.SeparatePath, buffer?.Error );
            return previous.Node;
        }
        var location = new DocumentLocation( side, resource.Path );
        var role = shown.ReadOnly ? ControlsText.ReadOnly : NavigationText.EditableRevision;
        string? heading = null;
        var outline = shown.Source is { } source ? SourceOutline.Read( source, out heading ) : null;
        var separatePath = !string.IsNullOrWhiteSpace( heading ) && heading != resource.Path;
        var label = separatePath ? $"{heading}\n{resource.Path}" : resource.Path;
        var title = ( resource.SpineIndex is { } index ? $"{index:00} · " : resource.IsContent ? NavigationText.AuxiliaryPrefix : "" ) + label;
        var path = separatePath ? resource.Path : null;
        var file = Node( tree, title, resource.IsText ? location : new ExplorerResource( side, resource.Path ), 3, known && previous.Node.IsExpanded, path );
        Describe( file, ControlsText.Format( NavigationText.ExplorerResourceDescription, side, label, role, resource.MediaType, resource.ByteLength ) );
        ShowDiagnostic( tree, file, path, buffer?.Error );
        if ( outline is not null )
        {
            AddHeadings( tree, file, location, outline, shown.Revision, role );
        }

        _files[ ( side, resource.Path ) ] = ( shown, file, path );
        return file;
    }

    private void AddHeadings( TreeView tree, TreeViewItem file, DocumentLocation location, IReadOnlyList<SourceLandmark> outline, int revision, string role )
    {
        foreach ( var mark in outline )
        {
            var heading = Node( tree, mark.Label, new ExplorerHeading( location with
            {
                ElementId = mark.Id,
                SourceOffset = mark.Offset
            }, mark.Label, revision ), 4 );
            AutomationProperties.SetName( heading, ControlsText.Format( NavigationText.SourceLine2, location.Side, location.Path, mark.Label, mark.Line, role ) );
            file.Items.Add( heading );
            ToolTip.SetTip( heading,
                mark.Kind == SourceLandmarkKind.PrintedPage ? ControlsText.Format( NavigationText.PrintedEPUBLabelThisIsNotAnEditorSheet, mark.PrintedLabel, location.Path, mark.Line ) : ControlsText.Format( NavigationText.SourceLine3, mark.Label, location.Path, mark.Line ) );
        }
    }

    /// <summary>Selects the node whose tag equals the previous selection and expands its ancestors.</summary>
    private void RestoreSelection( TreeView tree, object? selected )
    {
        var node = selected switch
        {
            string key => _branches.GetValueOrDefault( key ),
            DocumentLocation document => _files.GetValueOrDefault( ( document.Side, document.Path ) ).Node,
            ExplorerResource resource => _files.GetValueOrDefault( ( resource.Side, resource.Path ) ).Node,
            ExplorerHeading { Location: var place } => _files.GetValueOrDefault( ( place.Side, place.Path ) ).Node?.Items.OfType<TreeViewItem>().FirstOrDefault( heading => Equals( heading.Tag, selected ) ),
            _ => null
        };
        node = Equals( node?.Tag, selected ) ? node : null;
        tree.SelectedItem = node;
        while ( node?.Parent is TreeViewItem parent )
        {
            parent.IsExpanded = true;
            node = parent;
        }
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
