using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// A second view of one open document, to the right of its first view or below it (#578), on the view ownership of #583. Both
/// views show the document's one draft and share its history, so an edit in either appears in the other and one Undo serves
/// both; the second view keeps its own caret and scroll position. Each open document keeps its own split (#623), shown while
/// it is the pane's document, and the splits are saved with the workspace.
/// </summary>
public sealed class DocumentSplitPresenter( IDocumentSplitHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    public NativeCodeEditor? SecondDocumentView { get; private set; }

    public static string Identity( SourceBuffer buffer ) =>
        ControlsText.Format( DocumentSurfacesText.SecondViewIdentity, buffer.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, buffer.Path );

    /// <summary>The split document's first view beside or above its second view, when the pane shows that one document.</summary>
    public Control Compose( Control first, SourceBuffer[] buffers )
    {
        // In the entire-EPUB scope the pane shows every document; the second view is the active document's (#623).
        var buffer = buffers is [ var only ] ? only : buffers.FirstOrDefault( candidate => candidate.Side == State.ActiveSide && candidate.Path == State.ActivePath );
        if ( State.Mode != WorkMode.Edit || buffer is null || State.SplitOf( buffer.Side, buffer.Path ) is not { } split )
            return first;

        Control second;
        if ( split.View == EditorView.Design )
        {
            second = SecondDesignView( buffer, host.Views.Register );
        }
        else
        {
            var code = host.CreateCodeView( buffer, host.Views.Register );
            SecondDocumentView = code;
            host.Views.Register( () =>
            {
                if ( ReferenceEquals( SecondDocumentView, code ) )
                {
                    SecondDocumentView = null;
                }
            } );
            second = code;
        }

        var close = host.CloseButton();
        var header = Row( Glyph( "split" ),
            Text( DocumentSurfacesText.SecondView, StudioClasses.Muted ),
            SecondViewChoice( buffer, split.View, EditorView.Code ),
            SecondViewChoice( buffer, split.View, EditorView.Design ),
            close );
        var secondPane = new DockPanel
        {
            LastChildFill = true
        };
        DockPanel.SetDock( header, Dock.Top );
        secondPane.Children.Add( header );
        secondPane.Children.Add( second );

        var right = split.Orientation == DocumentSplitOrientation.Right;
        var grid = new Grid
        {
            Classes = { StudioClasses.Markers.DocumentSplit }
        };
        if ( right )
        {
            grid.ColumnDefinitions = new( "*,Auto,*" );
        }
        else
        {
            grid.RowDefinitions = new( "*,Auto,*" );
        }

        var splitter = new GridSplitter
        {
            ResizeDirection = right ? GridResizeDirection.Columns : GridResizeDirection.Rows
        };
        AutomationProperties.SetName( splitter, DocumentSurfacesText.SecondView );
        foreach ( var ( control, index ) in new[]
        {
            ( first, 0 ), ( ( Control ) splitter, 1 ), ( secondPane, 2 )
        } )
        {
            if ( right )
            {
                Grid.SetColumn( control, index );
            }
            else
            {
                Grid.SetRow( control, index );
            }

            grid.Children.Add( control );
        }

        return grid;
    }

    /// <summary>One of the second view's Code and Design choices (#623); the shown one is checked, and choosing the other shows it.</summary>
    private ToggleButton SecondViewChoice( SourceBuffer buffer, EditorView shown, EditorView view )
    {
        var label = view == EditorView.Design ? DocumentSurfacesText.SecondViewDesign : DocumentSurfacesText.SecondViewCode;
        // The pane is built again on every refresh, so these controls carry an element name rather than a registered one.
        var choice = new ToggleButton
        {
            Name = view == EditorView.Design ? "StudioSecondViewDesign" : "StudioSecondViewCode",
            Content = label,
            IsChecked = view == shown,
            Classes = { StudioClasses.Command }
        };
        Describe( choice, label );
        choice.Click += ( _, _ ) =>
        {
            choice.IsChecked = view == shown;
            if ( view == shown || !State.ShowSecondView( buffer.Side, buffer.Path, view ) )
                return;
            Session.Touch();
            host.Refresh();
        };
        return choice;
    }

    /// <summary>
    /// A Design view of the document's draft for its second view (#623): the blocks the first view's renderer lays out, in the
    /// same paper, fonts and direction, laid out again whenever the draft changes. It reads the draft and has its own scroll;
    /// editing stays with the first view and the Code view, so the pane's Design selection and linked sync keep one owner.
    /// </summary>
    private ScrollViewer SecondDesignView( SourceBuffer buffer, Action<Action> releaseWith )
    {
        var renderer = host.RendererFor( buffer.Side );
        var blocks = new StackPanel
        {
            Spacing = StudioLayout.Number( "Paper.ParagraphGap" )
        };
        var view = new ScrollViewer
        {
            Name = "StudioSecondDesignView",
            Content = new Border
            {
                Background = renderer.Paper,
                Padding = new( StudioLayout.Number( "Paper.OuterInset" ) ),
                Child = blocks
            }
        };
        AutomationProperties.SetName( view, Identity( buffer ) );
        var model = new OwnedDesignModel();
        var pending = false;
        var released = false;
        LayOutBlocks();
        buffer.Changed += FollowDraft;
        releaseWith( () =>
        {
            released = true;
            buffer.Changed -= FollowDraft;
        } );
        releaseWith( model.Release );
        return view;

        // Successive edits lay the blocks out once, after the edits of one dispatcher turn.
        void FollowDraft( object? sender, EventArgs args )
        {
            if ( pending )
                return;
            pending = true;
            Dispatcher.UIThread.Post( () =>
            {
                pending = false;
                if ( !released )
                {
                    LayOutBlocks();
                }
            } );
        }

        void LayOutBlocks()
        {
            var shown = model.Replace( ReadDesignModel( buffer ) );
            var zoom = State.ViewFor( buffer.Side, buffer.Path ).Zoom;
            blocks.Children.Clear();
            foreach ( var element in shown.Blocks )
            {
                var formatting = DesignDocument.Formatting( element );
                if ( CssProperties.HidesContent( formatting.GetValueOrDefault( CssProperties.Display ), formatting.GetValueOrDefault( CssProperties.Visibility ) ) )
                    continue;
                var block = renderer.CreateBlock( formatting, element.LocalName, zoom );
                renderer.ApplyDirection( block, TextDirection.IsRightToLeft( element ), formatting );
                renderer.Fill( block, element, null );
                block.IsTabStop = false;
                blocks.Children.Add( block );
            }
        }
    }

    /// <summary>
    /// Owns the one Design model the second Design view shows (#623): a new model disposes the one before it, and the view's release
    /// disposes the last.
    /// </summary>
    private sealed class OwnedDesignModel
    {
        private DesignDocument? _current;

        internal DesignDocument Replace( DesignDocument next )
        {
            var previous = _current;
            _current = next;
            previous?.Dispose();
            return next;
        }

        internal void Release() => _current?.Dispose();
    }

    /// <summary>The Design model of a draft as it reads now; the caller owns and disposes it.</summary>
    private DesignDocument ReadDesignModel( SourceBuffer buffer ) => new( buffer.ValidPreview, Session.BookFor( buffer.Side ), buffer.Path );
}
