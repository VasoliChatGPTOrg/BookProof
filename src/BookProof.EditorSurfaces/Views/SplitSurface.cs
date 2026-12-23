using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.EditorSurfaces;

public interface ISplitSurfaceHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }
    int DraftPreviewMilliseconds { get; }

    Control CodeEditor( SourceBuffer buffer );

    TextBlock CodeBoundary( SourceBuffer buffer );

    Border CodePane( string path, Control content );

    Border DesignPane( bool isReadOnly, Control content );

    void QueueViewportReading( BookSide side, EditorView renderer );

    void ActivateRenderedSubview( BookSide side, string path, EditorView renderer );

    void AttachTouchZoom( Control surface );

    void UpdateLayout();
}

/// <summary>Stacks code resources and owns the split view, its last valid preview and deferred selection restoration.</summary>
public sealed class SplitSurface( ISplitSurfaceHost host, DesignSurface designView )
{
    public Task PreviewUpdateTask { get; private set; } = Task.CompletedTask;

    private WorkspaceState State => host.Session.Workspace;

    private DocumentViews Views => host.Views;

    public Control CodeDocuments( SourceBuffer[] buffers )
    {
        if ( buffers.Length == 1 )
            return host.CodeEditor( buffers[ 0 ] );
        var stack = new StackPanel
        {
            Classes = { StudioClasses.ResourceStack }
        };
        foreach ( var buffer in buffers )
        {
            stack.Children.Add( host.CodeBoundary( buffer ) );
            stack.Children.Add( host.CodeEditor( buffer ) );
        }
        var scroll = new ScrollViewer
        {
            Content = stack
        };
        Views[ buffers[ 0 ].Side ].CodeScroll = scroll;
        scroll.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) => ActivateCode(), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => ActivateCode(), RoutingStrategies.Tunnel, true );
        host.AttachTouchZoom( scroll );
        scroll.ScrollChanged += ( _, _ ) => host.QueueViewportReading( buffers[ 0 ].Side, EditorView.Code );
        return scroll;

        void ActivateCode()
        {
            host.ActivateRenderedSubview( buffers[ 0 ].Side, State.ActiveResources.GetValueOrDefault( buffers[ 0 ].Side, buffers[ 0 ].Path ), EditorView.Code );
        }
    }

    public Grid Split( SourceBuffer[] buffers )
    {
        var code = CodeDocuments( buffers );
        var preview = new ContentControl
        {
            Content = designView.Render( buffers, split: true )
        };
        var validity = ValidityNote();
        UpdateSplitPreviewStatus( buffers, preview, validity );
        AttachSplitPreviewRefresh( buffers, preview, validity );
        return Arrange( buffers, code, Preview( preview, validity ) );
    }

    internal static TextBlock ValidityNote() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.PreviewState }
    };

    /// <summary>A Design preview with the note about its draft above it.</summary>
    internal static Grid Preview( ContentControl preview, TextBlock validity )
    {
        var design = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children = { validity }
        };
        Place( design, preview, 1 );
        return design;
    }

    /// <summary>Names the invalid drafts of a preview, or says that it is behind its draft.</summary>
    internal static void ShowValidity( TextBlock validity, SourceBuffer[] buffers, bool stale )
    {
        var invalid = buffers.Where( b => b.Error is not null ).ToArray();
        validity.Text = invalid.Length > 0 ? ControlsText.Format( DocumentSurfacesText.DesignShowsLastValidXHTMLInvalidCode, string.Join( ", ", invalid.Select( b => b.Path ) ) )
            : stale ? DocumentSurfacesText.UpdatingDesignPreview : "";
        validity.IsVisible = invalid.Length > 0 || stale;
        var help = invalid.Length > 0 ? string.Join( "\n", invalid.Select( b => b.Path + ": " + b.Error ) ) + "\n" + DocumentSurfacesText.InvalidDraftDesignHelp : validity.Text;
        Describe( validity, validity.Text, help );
    }

    /// <summary>Names invalid or stale drafts above the Design preview and keeps their paragraphs read-only.</summary>
    private void UpdateSplitPreviewStatus( SourceBuffer[] buffers, ContentControl preview, TextBlock validity )
    {
        ShowValidity( validity, buffers, buffers.Any( b => !Views[ b.Side ].HasCurrentDesign( b ) ) );
        var disabledPaths = buffers
            .Where( buffer => buffer.Error is not null || !Views[ buffer.Side ].HasCurrentDesign( buffer ) )
            .Select( buffer => buffer.Path )
            .ToHashSet( StringComparer.Ordinal );
        foreach ( var paragraph in preview.GetVisualDescendants().OfType<EditableDesignParagraph>() )
        {
            if ( paragraph.Tag is DocumentLocation location && disabledPaths.Contains( location.Path ) )
            {
                paragraph.Editor.IsReadOnly = true;
            }
        }
    }

    /// <summary>Rebuilds the Design preview after the draft preview delay whenever a draft changes outside Design.</summary>
    private void AttachSplitPreviewRefresh( SourceBuffer[] buffers, ContentControl preview, TextBlock validity )
    {
        var work = new LatestOperation();
        Views.Own( work );
        foreach ( var buffer in buffers )
        {
            buffer.Changed += RefreshPreview;
        }

        Views.Register( () =>
        {
            foreach ( var buffer in buffers )
            {
                buffer.Changed -= RefreshPreview;
            }
        } );
        return;

        void RefreshPreview( object? sender, EventArgs args )
        {
            if ( ReferenceEquals( sender, designView.Changing ) )
                return;
            UpdateSplitPreviewStatus( buffers, preview, validity );
            PreviewUpdateTask = RefreshSplitPreviewAsync( buffers, preview, validity, work );
        }
    }

    private async Task RefreshSplitPreviewAsync( SourceBuffer[] buffers, ContentControl preview, TextBlock validity, LatestOperation work )
    {
        using var operation = work.Begin();
        try
        {
            await Task.Delay( host.DraftPreviewMilliseconds, operation.Token );
            if ( !operation.IsCurrent )
                return;
            preview.Content = designView.Render( buffers, split: true );
            UpdateSplitPreviewStatus( buffers, preview, validity );
            host.UpdateLayout();
            foreach ( var buffer in buffers )
            {
                host.Linked.RestoreLinkedSelection( buffer, true );
            }
        }
        catch ( OperationCanceledException )
        {
        }
    }

    private Grid Arrange( SourceBuffer[] buffers, Control code, Control preview )
    {
        var side = buffers[ 0 ].Side;
        var book = host.Session.BookFor( side )!;
        var path = State.ResourceFor( side, book ) ?? buffers[ 0 ].Path;
        var view = State.ViewFor( side, path );
        var layout = new LinkedSplitLayout( State.StackedSplits.GetValueOrDefault( side ),
            DocumentViewState.NormalizeSplit( view.SplitRatio ),
            host.CodePane( path, code ),
            host.DesignPane( buffers.All( b => b.ReadOnly ), preview ),
            ratio => view.SplitRatio = DocumentViewState.NormalizeSplit( ratio ) );
        layout.Grid.Tag = new DocumentLocation( side, path );
        Views.Own( layout );
        return layout.Grid;
    }
}
