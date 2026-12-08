using Avalonia.Automation;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// A second view of one open document, to the right of its first view or below it (#578), on the view ownership of #583. Both
/// views show the document's one draft and share its history, so an edit in either appears in the other and one Undo serves
/// both; the second view keeps its own caret and scroll position. The split is saved with the workspace.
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
        _commandRouter.Register( CloseSplitCommand, CloseDocumentSplitAsync, () => State.DocumentSplit is null ? UiText.NoDocumentIsSplit : null );
    }

    private async Task SplitActiveDocumentAsync( DocumentSplitOrientation orientation )
    {
        CaptureWorkspaceReading();
        State.DocumentSplit = new( State.ActiveSide, State.ActivePath!, orientation );
        Session.Touch();
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.DocumentSplitShown, Path.GetFileName( State.ActivePath! ) );
    }

    private async Task CloseDocumentSplitAsync()
    {
        CaptureWorkspaceReading();
        State.DocumentSplit = null;
        Session.Touch();
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.DocumentSplitClosed;
    }

    /// <summary>The split document's first view beside or above its second view, when the pane shows that one document.</summary>
    private Control WithDocumentSplit( Control first, SourceBuffer[] buffers )
    {
        if ( State.Mode != WorkMode.Edit || buffers is not [ var buffer ] || State.DocumentSplit is not { } split || split.Side != buffer.Side || split.Path != buffer.Path )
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
        var header = Row( Glyph( "split" ), Text( UiText.SecondView, "muted" ), close );
        header.Classes.Add( "studio-split-view-header" );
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
            Classes = { "studio-document-split" }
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
            ResizeDirection = right ? GridResizeDirection.Columns : GridResizeDirection.Rows,
            Classes = { "studio-document-split-divider" }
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
            Classes = { "studio-code-surface", "studio-second-view" }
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
