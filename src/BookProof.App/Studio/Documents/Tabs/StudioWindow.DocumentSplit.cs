using Avalonia.Automation;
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
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.DocumentSplitShown, Path.GetFileName( State.ActivePath! ) );
    }

    private async Task CloseDocumentSplitAsync()
    {
        CaptureWorkspaceReading();
        State.Unsplit( State.ActiveSide, State.ActivePath! );
        Session.Touch();
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.DocumentSplitClosed;
    }

    /// <summary>The split document's first view beside or above its second view, when the pane shows that one document.</summary>
    private Control WithDocumentSplit( Control first, SourceBuffer[] buffers )
    {
        // In the entire-EPUB scope the pane shows every document; the second view is the active document's (#623).
        var buffer = buffers is [ var only ] ? only : buffers.FirstOrDefault( candidate => candidate.Side == State.ActiveSide && candidate.Path == State.ActivePath );
        if ( State.Mode != WorkMode.Edit || buffer is null || State.SplitOf( buffer.Side, buffer.Path ) is not { } split )
            return first;

        var second = SecondCodeView( buffer, Views.Register );
        SecondDocumentView = second;
        Views.Register( () =>
        {
            if ( ReferenceEquals( SecondDocumentView, second ) )
            {
                SecondDocumentView = null;
            }
        } );
        var close = IconCommand( CloseSplitCommand, UiText.CloseSecondView, "close" );
        var header = Row( Glyph( "split" ), Text( UiText.SecondView, StudioClasses.Muted ), close );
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

    /// <summary>
    /// A Code view of the document's draft that is not its first view, released with the owner <paramref name="releaseWith"/>
    /// registers it with: it writes every edit to the shared draft and follows the
    /// draft when the other view or a command changes it, keeping its own caret where the text allows.
    /// </summary>
    private NativeCodeEditor SecondCodeView( SourceBuffer buffer, Action<Action> releaseWith )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        var syntax = SourceSyntax.GrammarFor( Session.BookFor( buffer.Side )!.GetResource( buffer.Path ) );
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
        var name = UiText.Format( UiText.SecondViewIdentity, SideCaption( buffer.Side ), buffer.Path );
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
