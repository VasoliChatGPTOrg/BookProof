using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// A second view of one open document, to the right of its first view or below it (#578), on the view ownership of #583. Both
/// views show the document's one draft and share its history, so an edit in either appears in the other and one Undo serves
/// both; the second view keeps its own caret and scroll position. Each open document keeps its own split (#623), shown while
/// it is the pane's document, and the splits are saved with the workspace.
/// </summary>
public sealed partial class StudioWindow
{
    private const string CloseSplitCommand = "close-document-split";

    /// <summary>The second view of the split document while it is shown.</summary>
    internal NativeCodeEditor? SecondDocumentView { get; private set; }

    private void RegisterDocumentSplitCommands()
    {
        _commandRouter.Register( [ "split-document-right", "split-document-down" ],
            id => SplitActiveDocumentAsync( id == "split-document-right" ? DocumentSplitOrientation.Right : DocumentSplitOrientation.Down ),
            _ => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToSplit );
        _commandRouter.Register( CloseSplitCommand, CloseDocumentSplitAsync, () => ActiveSplit is null ? UiText.NoDocumentIsSplit : null );
    }

    /// <summary>The split of the active document, or null when it is not split.</summary>
    private DocumentSplitView? ActiveSplit => State.ActivePath is { } path ? State.SplitOf( State.ActiveSide, path ) : null;

    private async Task SplitActiveDocumentAsync( DocumentSplitOrientation orientation )
    {
        CaptureWorkspaceReading();
        State.Split( State.ActiveSide, State.ActivePath!, orientation );
        Session.Touch();
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.DocumentSplitShown, Path.GetFileName( State.ActivePath! ) );
    }

    private async Task CloseDocumentSplitAsync()
    {
        CaptureWorkspaceReading();
        State.Unsplit( State.ActiveSide, State.ActivePath! );
        Session.Touch();
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.DocumentSplitClosed;
    }

    /// <summary>The split document's first view beside or above its second view, when the pane shows that one document.</summary>
    private Control WithDocumentSplit( Control first, SourceBuffer[] buffers )
    {
        // In the entire-EPUB scope the pane shows every document; the second view is the active document's (#623).
        var buffer = buffers is [ var only ] ? only : buffers.FirstOrDefault( candidate => candidate.Side == State.ActiveSide && candidate.Path == State.ActivePath );
        if ( State.Mode != WorkMode.Edit || buffer is null || State.SplitOf( buffer.Side, buffer.Path ) is not { } split )
            return first;

        Control second;
        if ( split.View == EditorView.Design )
        {
            second = SecondDesignView( buffer, Views.Register );
        }
        else
        {
            var code = SecondCodeView( buffer, Views.Register );
            SecondDocumentView = code;
            Views.Register( () =>
            {
                if ( ReferenceEquals( SecondDocumentView, code ) )
                {
                    SecondDocumentView = null;
                }
            } );
            second = code;
        }

        var close = IconCommand( CloseSplitCommand, UiText.CloseSecondView, "close" );
        var header = Row( Glyph( "split" ),
            Text( UiText.SecondView, StudioClasses.Muted ),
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
        AutomationProperties.SetName( splitter, UiText.SecondView );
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
        var label = view == EditorView.Design ? UiText.SecondViewDesign : UiText.SecondViewCode;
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
            Events.Start( RefreshAfterStructureChangeAsync );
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
        var renderer = NewDesignRenderer( buffer.Side, _runtime.Reading.Current.ApplyTo( State.PresentationFor( buffer.Side ) ), null );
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
        AutomationProperties.SetName( view, UiText.Format( UiText.SecondViewIdentity, UiText.Caption( buffer.Side ), buffer.Path ) );
        var model = new OwnedDesignModel();
        var pending = false;
        LayOutBlocks();
        buffer.Changed += FollowDraft;
        releaseWith( () => buffer.Changed -= FollowDraft );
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
                LayOutBlocks();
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

    /// <summary>
    /// A Code view of the document's draft that is not its first view, released with the owner <paramref name="releaseWith"/>
    /// registers it with: it writes every edit to the shared draft and follows the
    /// draft when the other view or a command changes it, keeping its own caret where the text allows.
    /// </summary>
    private NativeCodeEditor SecondCodeView( SourceBuffer buffer, Action<Action> releaseWith )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        var syntax = SourceEditingSession.GrammarFor( Session.BookFor( buffer.Side )!.GetResource( buffer.Path ) );
        var view = new NativeCodeEditor
        {
            Text = buffer.Draft,
            IsReadOnly = buffer.ReadOnly,
            ShowLineNumbers = true,
            FontFamily = Mono,
            FontSize = state.SourceFontSize * state.SourceZoom * state.Zoom,
            WordWrap = false,
            Tag = new DocumentLocation( buffer.Side, buffer.Path ),
            Classes = { StudioClasses.CodeSurface }
        };
        ApplySourceTheme( view, syntax );
        ApplyCodeGuides( view );
        view.Document.UndoStack.SizeLimit = 0;
        AttachDraftHistory( view, buffer, EditorView.Code );
        var name = UiText.Format( UiText.SecondViewIdentity, UiText.Caption( buffer.Side ), buffer.Path );
        AutomationProperties.SetName( view, name );
        AutomationProperties.SetName( view.TextArea, name );
        view.TextChanged += ( _, _ ) =>
        {
            if ( _rendering.Suppressed || buffer.ReadOnly || view.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, view.Text );
        };
        buffer.Changed += FollowDraft;
        releaseWith( () => buffer.Changed -= FollowDraft );
        return view;

        void FollowDraft( object? sender, EventArgs args )
        {
            if ( view.Text == buffer.Draft )
                return;
            var selection = SourceSelection.Capture( view );
            view.Text = buffer.Draft;
            var length = view.Document.TextLength;
            new SourceSelection( Math.Min( selection.Anchor, length ), Math.Min( selection.Active, length ) ).Restore( view );
        }
    }
}
