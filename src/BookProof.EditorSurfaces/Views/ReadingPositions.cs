using Avalonia.Threading;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Captures and restores reading anchors for both book panes, including independent Code and Design viewports.</summary>
public sealed class ReadingPositions( IReadingPositionHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private DocumentViews Views => host.Views;

    private LinkedEditors Linked => host.Linked;

    public bool FocusDocument { get; set; }

    /// <summary>Draft edits already hold the current caret. Only structural edits need a fresh reading snapshot (#639).</summary>
    public void Rebuild( bool captureLocations, SuppressionScope rendering, Action rebuild )
    {
        if ( captureLocations )
        {
            CaptureWorkspaceReading();
        }

        var typing = !host.ClicksRead || Views.Blocks.Any( block => block.Value is EditableDesignParagraph { Editor.IsKeyboardFocusWithin: true } );
        try
        {
            using ( host.Restoring.Enter() )
            {
                using ( rendering.Enter() )
                {
                    rebuild();
                }
                Restore( typing );
            }
        }
        finally
        {
            FocusDocument = false;
        }

        // Linked selections must be applied after the position callbacks are enabled again.
        foreach ( var buffer in Session.Buffers )
        {
            Linked.RestoreLinkedSelection( buffer );
        }
    }

    /// <summary>Reading probes sit slightly below the top edge so a partly hidden first line is skipped.</summary>
    private const double ReadingProbeFraction = .1;

    private readonly Dictionary<( BookSide Side, EditorView Renderer ), int> _pendingViewportReads = [];
    private readonly HashSet<BookSide> _bookRevealReads = [];
    private int _viewportReadSequence;
    private readonly HashSet<BookSide> _caretViewportReads = [];

    public void ForgetPending() => _pendingViewportReads.Clear();

    public void ForgetPending( BookSide side )
    {
        _pendingViewportReads.Remove( ( side, EditorView.Code ) );
        _pendingViewportReads.Remove( ( side, EditorView.Design ) );
    }

    public void ClearReveals() => _bookRevealReads.Clear();

    public void EndReveal( BookSide side ) => _bookRevealReads.Remove( side );

    public bool Revealing( BookSide side ) => _bookRevealReads.Contains( side );

    public void SuppressCaretViewportReads( BookSide side )
    {
        _caretViewportReads.Add( side );
        _pendingViewportReads.Remove( ( side, EditorView.Code ) );
        // Layout scrolls caused by revealing a caret must not replace that caret with a viewport anchor.
        Dispatcher.UIThread.Post( () => ReleaseCaretViewportReads( side ), DispatcherPriority.Background );
    }

    /// <summary>
    /// Ends the suppression of a caret's reveal. The reveal scrolls the Code viewport in a layout pass, and every later pass can
    /// raise another scroll event at that revealed position. The pending reveal is laid out now and its viewport becomes the
    /// Code reading without navigating, so those events find the viewport unmoved and the caret keeps leading synchronization.
    /// </summary>
    private void ReleaseCaretViewportReads( BookSide side )
    {
        if ( !host.Closed )
        {
            host.UpdateLayout();
            if ( host is { Rendering: false, Restoring.Suppressed: false } && ReadCodeViewport( side ) is { } revealed )
            {
                DocumentViewport.Store( State, revealed, EditorView.Code, Linked.ReadingInput( side ) == EditorView.Code );
            }
        }

        _caretViewportReads.Remove( side );
    }

    public void SuppressBookRevealReads( BookSide side )
    {
        _bookRevealReads.Add( side );
        ForgetPending( side );
    }

    public void QueueViewportReading( BookSide side, EditorView renderer )
    {
        if ( host.Rendering || host.Restoring.Suppressed || host.Capturing.Suppressed || host.Closed || host.PdfFocused || _bookRevealReads.Contains( side ) || _caretViewportReads.Contains( side ) || State.ActiveSide != side || Linked.ReadingInput( side ) != renderer )
            return;
        var key = ( side, renderer );
        if ( _pendingViewportReads.ContainsKey( key ) )
            return;
        var sequence = ++ _viewportReadSequence;
        _pendingViewportReads[ key ] = sequence;
        Dispatcher.UIThread.Post( () =>
        {
            if ( !_pendingViewportReads.TryGetValue( key, out var pending ) || pending != sequence )
                return;
            _pendingViewportReads.Remove( key );
            if ( host.Closed || host.Rendering || host.Restoring.Suppressed || _bookRevealReads.Contains( side ) || Linked.ReadingInput( side ) != renderer )
                return;
            if ( renderer == EditorView.Code )
            {
                CaptureCodeReading( side );
            }
            else
            {
                CaptureDesignReading( side );
            }
        },
            DispatcherPriority.Background );
    }

    public void CaptureWorkspaceReading()
    {
        if ( host.Restoring.Suppressed )
            return;
        host.CapturePanels();
        _pendingViewportReads.Clear();
        using ( host.Capturing.Enter() )
        {
            foreach ( var side in Enum.GetValues<BookSide>() )
            {
                if ( Views[ side ].Book is not { } book || !ReferenceEquals( book, Session.BookFor( side ) ) )
                    continue;
                var path = State.ResourceFor( side, book );
                if ( path is null )
                    continue;
                CaptureCodeReading( side );
                CaptureDesignReading( side );
            }
            host.CaptureCompanion();
        }
    }

    public void StoreReading( ReadingPosition reading )
    {
        DocumentViewport.Store( State, reading, EditorView.Code, true );
        DocumentViewport.Store( State, reading, EditorView.Design, false );
    }

    private void CaptureDesignReading( BookSide side )
    {
        if ( host is { Rendering: false, Restoring.Suppressed: false } && ReadDesignViewport( side ) is { } reading )
        {
            PublishReading( reading, EditorView.Design );
        }
    }

    public ReadingPosition? ReadDesignViewport( BookSide side )
    {
        if ( Views[ side ].DesignScroll is not { Content: DocumentFlowPanel flow } scroll || scroll.Bounds.Height <= 0 )
            return null;
        return flow.ReadPosition( scroll.Offset.Y, Views[ side ].DesignBlocks );
    }

    private void CaptureCodeReading( BookSide side )
    {
        if ( host is { Rendering: false, Restoring.Suppressed: false } && ReadCodeViewport( side ) is { } reading )
        {
            PublishReading( reading, EditorView.Code );
        }
    }

    /// <summary>The reading at the top of a side's Code viewport; the viewport's horizontal offset is kept with its document view.</summary>
    private ReadingPosition? ReadCodeViewport( BookSide side )
    {
        var editors = Views[ side ].Editors.Values.ToArray();
        if ( editors.Length == 0 )
            return null;
        NativeCodeEditor editor;
        double offset;
        var outer = Views[ side ].CodeScroll;
        if ( outer?.Content is Control content )
        {
            editor = editors.OrderBy( e => e.TranslatePoint( default, content )?.Y ?? 0 ).FirstOrDefault( e => ( e.TranslatePoint( default, content )?.Y ?? 0 ) + e.Bounds.Height >= outer.Offset.Y ) ?? editors[ ^ 1 ];
            offset = Math.Max( 0, outer.Offset.Y - ( editor.TranslatePoint( default, content )?.Y ?? 0 ) ) + editor.VerticalOffset;
        }
        else
        {
            editor = editors[ 0 ];
            offset = editor.VerticalOffset;
        }
        var location = ( DocumentLocation ) editor.Tag!;
        var buffer = Session.FindBuffer( side, location.Path );
        if ( buffer is null )
            return null;
        var height = Math.Max( 1, editor.TextArea.TextView.DefaultLineHeight );
        var line = Math.Clamp( ( int ) ( offset / height ) + 1, 1, editor.Document.LineCount );
        var view = State.ViewFor( side, buffer.Path );
        view.SourceHorizontalOffset = editor.HorizontalOffset + ( outer?.Offset.X ?? 0 );
        var sourceLine = editor.Document.GetLineByNumber( line );
        var x = editor.HorizontalOffset;
        if ( outer?.Content is Control canvas && editor.TextArea.TextView.TranslatePoint( default, canvas ) is { } origin )
        {
            x += Math.Max( 0, outer.Offset.X - origin.X );
        }

        var hit = editor.TextArea.TextView.GetPosition( new Point( x, offset + height * ReadingProbeFraction ) );
        var raw = hit is { } position && position.Line == line ? editor.Document.GetOffset( position.Line, position.Column ) : sourceLine.Offset;
        var sourceLocation = Linked.SourceLocation( buffer, raw );
        if ( sourceLocation.BlockIndex is not null || buffer.Error is not null || Session.BookFor( side )?.FindDocument( buffer.Path ) is null )
            return new ReadingPosition( sourceLocation, offset % height / height );
        var opening = Linked.SourceLocationModel( buffer ).Blocks.Select( DesignDocument.SourceStart ).FirstOrDefault( p => p >= raw && p <= sourceLine.EndOffset );
        if ( opening is { } start )
        {
            sourceLocation = Linked.SourceLocation( buffer, start );
        }
        return new ReadingPosition( sourceLocation, offset % height / height );
    }

    /// <summary>
    /// Records a renderer's viewport reading. Only a reading that moved navigates: layout passes and restored viewports raise
    /// scroll events at an unchanged reading, and those must not replace a caret that locked synchronization follows.
    /// </summary>
    private void PublishReading( ReadingPosition reading, EditorView renderer )
    {
        var side = reading.Location.Side;
        var active = Linked.ReadingInput( side ) == renderer;
        if ( !DocumentViewport.Store( State, reading, renderer, active ) )
            return;
        Linked.FollowSplitViewport( reading, renderer );
        host.ReadingChanged( side, revealed: false );
    }

    /// <summary>Shows a place in every editor that is open for its resource. The place stays the reading position, whatever the editors scroll to.</summary>
    public void Reveal( DocumentLocation location, SourceBuffer buffer )
    {
        var ( side, path ) = ( location.Side, location.Path );
        SuppressBookRevealReads( side );
        var reading = Linked.SourceLocation( buffer, Linked.ResolveSourceOffset( buffer, location, location.SourceOffset ?? 0 ) );
        bool found;
        using ( host.Restoring.Enter() )
        {
            host.UpdateLayout();
            found = State.Editor is EditorView.Code or EditorView.Split && Linked.RevealInCode( location );
            if ( State.Editor is EditorView.Design or EditorView.Split && DesignBlockAt( location, buffer ) is var ( index, block ) )
            {
                block.BringIntoView();
                host.SelectParagraph( buffer, index );
                reading = reading with
                {
                    BlockIndex = index
                };
                found = true;
            }
            host.UpdateLayout();
        }

        State.ViewFor( side, path ).Position = location;
        if ( found )
        {
            StoreReading( new( reading ) );
        }

        host.ShowStatus( found ? ControlsText.Format( DocumentSurfacesText.LocationSelected, side, path, location.ElementId is { } id ? " #" + id : "" ) :
            DocumentSurfacesText.ThisElementHasNoVisibleDesignBlockUseCode );
        host.ReadingChanged( side, revealed: true );
    }

    private ( int Index, Control Block )? DesignBlockAt( DocumentLocation location, SourceBuffer buffer )
    {
        using var model = new DesignDocument( buffer.ValidPreview, Session.BookFor( location.Side ), location.Path );
        return model.BlockAtAnchor( location.ElementId, location.SourceOffset ) is { } index &&
            Views[ location.Side ].TryGetDesignBlock( ( location.Path, index ), out var block ) ? ( index, block ) : null;
    }

    public void RestoreWorkspaceReading() => Restore( typing: true );

    private void RestoreViewports( BookSide side )
    {
        if ( Session.BookFor( side ) is not { } book || State.ResourceFor( side, book ) is not { } active )
            return;
        var independent = Linked.HasSplit( side, active ) && !State.IsSplitScrollLinked( side );
        Linked.RestoreCodeViewport( side, DocumentViewport.Restore( State, side, book, active, EditorView.Code, independent ) );
        var design = DocumentViewport.Restore( State, side, book, active, EditorView.Design, independent );
        if ( design is { Location: { BlockIndex: null, ElementId: null } } && Session.Open( side, design.Location.Path ).Error is not null )
        {
            design = State.ViewFor( side, design.Location.Path ).DesignReading;
        }

        Linked.RestoreDesignViewport( side, design );
    }

    /// <param name="typing">Whether a paragraph that gets the focus back opens for typing.</param>
    private void Restore( bool typing )
    {
        host.UpdateLayout();
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            RestoreViewports( side );
        }

        SelectableTextBlock? read = null;
        foreach ( var ( key, target ) in Views.Blocks )
        {
            var selection = State.ViewFor( key.Side, key.Path ).Selection;
            if ( selection is null )
                continue;
            if ( selection.Anchor.BlockIndex != key.Index || selection.Active.BlockIndex != key.Index )
                continue;
            var display = EditableDesignParagraph.DisplayOf( target );
            if ( display is null )
                continue;
            DesignTextSelection.Select( display, selection.Anchor.TextOffset, selection.Active.TextOffset );
            var designFocused = State.Editor == EditorView.Design || State.Editor == EditorView.Split && State.ViewFor( key.Side, key.Path ).ActiveSubview == EditorView.Design;
            if ( !FocusDocument || State.ActiveSide != key.Side || State.ActivePath != key.Path || !designFocused || target is not EditableDesignParagraph cell )
                continue;
            if ( typing )
            {
                cell.OpenEditor( selection.Anchor.TextOffset, selection.Active.TextOffset, selection.Anchor.SourceOffset, selection.Active.SourceOffset );
            }
            else
            {
                read = display;
            }
        }
        if ( read is not null )
        {
            // The focus scrolls its paragraph into sight, and the reader may have read on since the click.
            read.Focus();
            RestoreViewports( State.ActiveSide );
        }
        if ( FocusDocument && State.ActivePath is { } selected && ( State.Editor == EditorView.Code || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, selected ).ActiveSubview == EditorView.Code ) && Views[ State.ActiveSide ].Editors.TryGetValue( selected, out var activeCode ) )
        {
            activeCode.TextArea.Focus();
        }

        host.UpdateLayout();
        host.RestoreCompanion();
        host.UpdateLayout();
    }
}
