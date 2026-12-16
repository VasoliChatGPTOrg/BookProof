using Avalonia.Threading;
using Avalonia.VisualTree;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Reading probes sit slightly below the top edge so a partly hidden first line is skipped.</summary>
    private const double ReadingProbeFraction = .1;

    /// <summary>Readings of one anchor closer than this share of its height come from the same scroll position, differing only by rounding.</summary>
    private const double UnmovedReadingFraction = 1e-6;

    private readonly SuppressionScope _restoringLocations = new();
    private bool _focusRestoredDocument;
    private readonly SuppressionScope _capturingWorkspaceReading = new();
    private readonly Dictionary<( BookSide Side, EditorView Renderer ), int> _pendingViewportReads = [];
    private readonly HashSet<BookSide> _bookRevealReads = [];
    private int _viewportReadSequence;
    private readonly HashSet<BookSide> _caretViewportReads = [];

    private void SuppressCaretViewportReads( BookSide side )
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
        if ( !_closed )
        {
            UpdateLayout();
            if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && ReadCodeViewport( side ) is { } revealed )
            {
                StoreRendererReading( revealed, EditorView.Code, Linked.ReadingInput( side ) == EditorView.Code );
            }
        }

        _caretViewportReads.Remove( side );
    }

    private void SuppressBookRevealReads( BookSide side )
    {
        _bookRevealReads.Add( side );
        _pendingViewportReads.Remove( ( side, EditorView.Code ) );
        _pendingViewportReads.Remove( ( side, EditorView.Design ) );
    }

    private void QueueViewportReading( BookSide side, EditorView renderer )
    {
        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _capturingWorkspaceReading.Suppressed || _closed || PdfFocused || _bookRevealReads.Contains( side ) || _caretViewportReads.Contains( side ) || State.ActiveSide != side || Linked.ReadingInput( side ) != renderer )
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
            if ( _closed || _rendering.Suppressed || _restoringLocations.Suppressed || _bookRevealReads.Contains( side ) || Linked.ReadingInput( side ) != renderer )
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

    private async Task SetBookScopeAsync( BookViewScope scope )
    {
        CaptureWorkspaceReading();
        if ( scope == BookViewScope.CurrentHtml )
        {
            foreach ( var ( side, path ) in State.ReadingResources )
            {
                if ( !_syncReading.GetValueOrDefault( side ) || Session.BookFor( side ) is not { } book || !WorkspaceState.IsTextResource( book, path ) )
                    continue;
                RememberSideDocument( side, path );
            }
        }

        State.Scope = scope;
        await RefreshAfterDraftEditAsync();
    }

    private void CaptureWorkspaceReading()
    {
        if ( _restoringLocations.Suppressed )
            return;
        if ( !_restoringToolLayout.Suppressed )
        {
            CaptureToolLayout();
        }

        CaptureToolDockState();
        _pendingViewportReads.Clear();
        using ( _capturingWorkspaceReading.Enter() )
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
            CapturePdfReading();
        }
    }

    private void StoreReading( ReadingPosition reading )
    {
        StoreRendererReading( reading, EditorView.Code, true );
        StoreRendererReading( reading, EditorView.Design, false );
    }

    private void StoreRendererReading( ReadingPosition reading, EditorView renderer, bool logical )
    {
        var side = reading.Location.Side;
        var path = reading.Location.Path;
        var view = State.ViewFor( side, path );
        if ( renderer == EditorView.Code )
        {
            view.CodeReading = reading;
            State.CodeReadingResources[ side ] = path;
        }
        else
        {
            view.DesignReading = reading;
            State.DesignReadingResources[ side ] = path;
        }
        if ( !logical )
            return;
        view.Reading = reading;
        State.ReadingResources[ side ] = path;
    }

    private void CaptureDesignReading( BookSide side )
    {
        if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && ReadDesignViewport( side ) is { } reading )
        {
            PublishReading( reading, EditorView.Design );
        }
    }

    private ReadingPosition? ReadDesignViewport( BookSide side )
    {
        if ( Views[ side ].DesignScroll is not { Content: DocumentFlowPanel flow } scroll || scroll.Bounds.Height <= 0 )
            return null;
        if ( flow.ReadColumn() is { } column )
            return column;
        var target = Views[ side ].DesignBlocks
            .Where( entry => entry.Value.GetVisualAncestors().Contains( flow ) )
            .Select( entry => ( entry.Key, Control: entry.Value, Top: entry.Value.TranslatePoint( default, flow )?.Y ?? 0 ) )
            .Where( entry => entry.Top + entry.Control.Bounds.Height >= scroll.Offset.Y )
            .OrderBy( entry => entry.Top ).FirstOrDefault();
        if ( target.Control is null )
            return null;
        var location = ( DocumentLocation ) target.Control.Tag!;
        return new( location with
        {
            BlockIndex = target.Key.Index,
            SourceOffset = null
        },
            Math.Clamp( ( scroll.Offset.Y - target.Top ) / Math.Max( 1, target.Control.Bounds.Height ), 0, 1 ) );
    }

    private void CaptureCodeReading( BookSide side )
    {
        if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && ReadCodeViewport( side ) is { } reading )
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

    private ReadingPosition? LastRendererReading( BookSide side, EditorView renderer )
    {
        var resources = renderer == EditorView.Code ? State.CodeReadingResources : State.DesignReadingResources;
        if ( !resources.TryGetValue( side, out var path ) )
            return null;
        var view = State.ViewFor( side, path );
        return renderer == EditorView.Code ? view.CodeReading : view.DesignReading;
    }

    private static bool SameViewportReading( ReadingPosition? previous, ReadingPosition current ) =>
        previous is not null && previous.Location == current.Location && Math.Abs( previous.Fraction - current.Fraction ) < UnmovedReadingFraction;

    /// <summary>
    /// Records a renderer's viewport reading. Only a reading that moved navigates: layout passes and restored viewports raise
    /// scroll events at an unchanged reading, and those must not replace a caret that locked synchronization follows.
    /// </summary>
    private void PublishReading( ReadingPosition reading, EditorView renderer )
    {
        var side = reading.Location.Side;
        var active = Linked.ReadingInput( side ) == renderer;
        var moved = !SameViewportReading( LastRendererReading( side, renderer ), reading );
        StoreRendererReading( reading, renderer, active );
        if ( !active || !moved )
            return;
        Linked.FollowSplitViewport( reading, renderer );
        NavigationChanged( side, true );
        QueuePositionStatus();
    }

    private void CapturePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            if ( !_rendering.Suppressed && !_restoringLocations.Suppressed && !_restoringPdf.Suppressed )
            {
                CaptureContinuousPdfReading( continuous );
            }

            return;
        }

        if ( _rendering.Suppressed || _restoringLocations.Suppressed || _restoringPdf.Suppressed || _scan.Rendering || _scan.RenderError is not null || _livePdfViewport is null || _livePdfImage is null || !double.IsFinite( _livePdfImage.Width ) || !double.IsFinite( _livePdfImage.Height ) || _livePdfImage.Width <= 0 || _livePdfImage.Height <= 0 )
            return;
        var view = State.PdfView;
        view.Page = Session.Project.PdfPage;
        view.ViewportX = Math.Clamp( _livePdfViewport.Offset.X / _livePdfImage.Width, 0, 1 );
        view.ViewportY = Math.Clamp( _livePdfViewport.Offset.Y / _livePdfImage.Height, 0, 1 );
    }

    private void RestoreWorkspaceReading()
    {
        UpdateLayout();
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            var book = Session.BookFor( side );
            if ( book is null )
                continue;
            var active = State.ResourceFor( side, book );
            if ( active is null )
                continue;
            var path = ReadingResource( State.ReadingResources );
            var view = State.ViewFor( side, path );
            var reading = view.Reading ?? ( view.Position is null ? null : new ReadingPosition( view.Position ) );
            var independent = Linked.HasSplit( side, active ) && !State.IsSplitScrollLinked( side );
            Linked.RestoreCodeViewport( side, RendererReading( EditorView.Code ) );
            var design = RendererReading( EditorView.Design );
            if ( design is { Location: { BlockIndex: null, ElementId: null } } && Session.Open( side, design.Location.Path ).Error is not null )
            {
                design = State.ViewFor( side, design.Location.Path ).DesignReading;
            }

            Linked.RestoreDesignViewport( side, design );
            continue;

            string ReadingResource( IReadOnlyDictionary<BookSide, string> resources ) =>
                State.ScopeFor( side, book ) == BookViewScope.EntireEpub && resources.TryGetValue( side, out var remembered ) &&
                book.FindDocument( remembered ) is not null ? remembered : active;

            ReadingPosition? RendererReading( EditorView renderer )
            {
                if ( !independent )
                    return reading;
                var resources = renderer == EditorView.Code ? State.CodeReadingResources : State.DesignReadingResources;
                var preference = State.ViewFor( side, ReadingResource( resources ) );
                return ( renderer == EditorView.Code ? preference.CodeReading : preference.DesignReading ) ?? reading;
            }
        }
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
            if ( _focusRestoredDocument && State.ActiveSide == key.Side && State.ActivePath == key.Path && designFocused && target is EditableDesignParagraph cell )
            {
                cell.OpenEditor( selection.Anchor.TextOffset, selection.Active.TextOffset, selection.Anchor.SourceOffset, selection.Active.SourceOffset );
            }
        }
        if ( _focusRestoredDocument && State.ActivePath is { } selected && ( State.Editor == EditorView.Code || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, selected ).ActiveSubview == EditorView.Code ) && Views[ State.ActiveSide ].Editors.TryGetValue( selected, out var activeCode ) )
        {
            activeCode.TextArea.Focus();
        }

        UpdateLayout();
        RestorePdfReading();
        UpdateLayout();
    }

    private void RestorePdfReading()
    {
        if ( _livePdfContinuous is { } continuous )
        {
            continuous.ScrollToPage( Session.Project.PdfPage, State.PdfView.Page == Session.Project.PdfPage ? State.PdfView.ViewportY : 0 );
            return;
        }

        if ( _livePdfViewport is not null && _livePdfImage is not null && double.IsFinite( _livePdfImage.Width ) && double.IsFinite( _livePdfImage.Height ) && State.PdfView.Page == Session.Project.PdfPage )
        {
            _livePdfViewport.Offset = new( State.PdfView.ViewportX * Math.Max( 0, _livePdfImage.Width ), State.PdfView.ViewportY * Math.Max( 0, _livePdfImage.Height ) );
        }
    }
}
