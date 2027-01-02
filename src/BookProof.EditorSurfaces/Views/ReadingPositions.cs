using Avalonia.Threading;
using Vipl.BookProof.DocumentNavigation;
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

    private readonly Dictionary<( BookSide Side, EditorView Renderer ), int> _pendingViewportReads = [];

    /// <summary>Where a view stands that shows the place that was read last instead of its own, until the reader moves it (#727).</summary>
    private readonly Dictionary<( BookSide Side, EditorView Renderer ), ReadingPosition?> _sharedPlaces = [];
    private readonly HashSet<BookSide> _bookRevealReads = [];
    private int _viewportReadSequence;
    private readonly HashSet<BookSide> _caretViewportReads = [];

    /// <summary>The selection of each document at its last capture. While it is still the same, the focus that returns to it leaves the page where the reader has read on to (#709).</summary>
    private readonly Dictionary<( BookSide Side, string Path ), DocumentSelection?> _capturedSelections = [];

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
                _capturedSelections[ ( side, path ) ] = State.ViewFor( side, path ).Selection;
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
        if ( host is not { Rendering: false, Restoring.Suppressed: false } || ReadDesignViewport( side ) is not { } reading )
            return;
        var last = State.DesignReadingResources.GetValueOrDefault( side );
        if ( last is null || !Views[ side ].TryGetDesignBlock( ( last, 0 ), out var opening ) || !StandsAboveLastChapter( reading, last, Views[ side ].DesignScroll!, opening ) )
        {
            PublishReading( reading, EditorView.Design );
        }
    }

    /// <summary>
    /// Whether the whole book stands at its end because the chapter that is read is too short to come to the top. The chapter above it is on the screen as well, but the reader has not gone
    /// there, so it keeps its own place (#709).
    /// </summary>
    private static bool StandsAboveLastChapter( ReadingPosition reading, string last, ScrollViewer scroll, Control opening ) =>
        reading.Location.Path != last && scroll.Offset.Y >= scroll.ScrollBarMaximum.Y - 1 && opening.TranslatePoint( default, scroll ) is { Y: > 0 };

    public ReadingPosition? ReadDesignViewport( BookSide side )
    {
        if ( Views[ side ].DesignScroll is not { Content: DocumentFlowPanel flow } scroll || scroll.Bounds.Height <= 0 )
            return null;
        return flow.ReadPosition( scroll.Offset.Y, Views[ side ].DesignBlocks );
    }

    private void CaptureCodeReading( BookSide side )
    {
        if ( host is not { Rendering: false, Restoring.Suppressed: false } || ReadCodeViewport( side ) is not { } reading )
            return;
        var last = State.CodeReadingResources.GetValueOrDefault( side );
        if ( last is null || Views[ side ].CodeScroll is not { } scroll || !Views[ side ].Editors.TryGetValue( last, out var opening ) || !StandsAboveLastChapter( reading, last, scroll, opening ) )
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
        if ( Session.FindBuffer( side, location.Path ) is not { } buffer )
            return null;
        State.ViewFor( side, buffer.Path ).SourceHorizontalOffset = editor.HorizontalOffset + ( outer?.Offset.X ?? 0 );
        var x = editor.HorizontalOffset;
        if ( outer?.Content is Control canvas && editor.TextArea.TextView.TranslatePoint( default, canvas ) is { } origin )
        {
            x += Math.Max( 0, outer.Offset.X - origin.X );
        }

        return Linked.CodeReading( buffer, editor, new( x, offset ) );
    }

    /// <summary>
    /// Records a renderer's viewport reading. Only a reading that moved navigates: layout passes and restored viewports raise
    /// scroll events at an unchanged reading, and those must not replace a caret that locked synchronization follows.
    /// </summary>
    private void PublishReading( ReadingPosition reading, EditorView renderer )
    {
        var side = reading.Location.Side;
        if ( _sharedPlaces.GetValueOrDefault( ( side, renderer ) ) is { } shared && !DocumentViewport.Moved( shared, reading ) )
            return;
        _sharedPlaces[ ( side, renderer ) ] = null;
        var active = Linked.ReadingInput( side ) == renderer;
        if ( !DocumentViewport.Store( State, reading, renderer, active ) )
            return;
        Linked.FollowSplitViewport( reading, renderer );
        host.ReadingChanged( side, revealed: false );
    }

    /// <summary>
    /// Shows a place in every editor that is open for its resource, with the smallest movement. The place stays the reading position, whatever the editors scroll to.
    /// </summary>
    public void Reveal( DocumentLocation location, SourceBuffer buffer ) =>
        Show( location, buffer, Linked.SourceLocationModel( buffer ).BlockAtAnchor( location.ElementId, location.SourceOffset ), BringIntoView );

    private bool BringIntoView( DocumentLocation place )
    {
        if ( place.BlockIndex is not { } index || !Views[ place.Side ].TryGetDesignBlock( ( place.Path, index ), out var block ) )
            return false;
        // A view that is lower than the paragraph would show its beginning only, so there the line of the place counts.
        var exceeds = block.Bounds.Height > Views[ place.Side ].DesignScroll?.Viewport.Height;
        block.BringIntoView( exceeds && LineOf( block, place.TextOffset ) is { } line ? line : new( block.Bounds.Size ) );
        return true;
    }

    /// <summary>
    /// Shows the selection of a document that is out of sight, as after a step of the history whose change the reader has scrolled away from (#709). The selection and the focus stay, and the
    /// place becomes the reading position with the scroll.
    /// </summary>
    public void RevealSelection( SourceBuffer buffer )
    {
        host.UpdateLayout();
        if ( State.ViewFor( buffer.Side, buffer.Path ).Selection is not { } selection )
            return;
        var anchor = Linked.ResolveSourceOffset( buffer, selection.Anchor, 0 );
        var active = Linked.ResolveSourceOffset( buffer, selection.Active, 0 );
        if ( Views.CodeInUse( State, buffer ) is { } code && !InSight( true ) )
        {
            Linked.RevealCodeCaret( buffer.Side, code );
        }

        if ( Views[ buffer.Side ].HasDesign( buffer.Path ) && !InSight( false ) )
        {
            BringIntoView( selection.Active with
            {
                BlockIndex = Linked.BlockOf( buffer, selection.Active )
            } );
        }
        return;

        bool InSight( bool inCode ) => Linked.ShowsMark( buffer, Math.Min( anchor, active ), Math.Max( anchor, active ), inCode );
    }

    /// <summary>
    /// Goes to a place that the reader chose (#414). Its line then stands at the top of Design, and a heading shows whole. A place that names nothing in the chapter is the chapter's
    /// beginning and leaves the caret where it was; a named place that the chapter does not have is looked for from there.
    /// </summary>
    public void Go( DocumentLocation location, SourceBuffer buffer )
    {
        var ( side, path ) = ( location.Side, location.Path );
        var named = location.ElementId is not null || location.SourceOffset is not null;
        if ( named && Linked.SourceLocationModel( buffer ) is var model && model.BlockToRead( location ) is { } index )
        {
            var heading = HtmlGrammar.Headings.Contains( model.Blocks[ index ].LocalName );
            Show( location, buffer, index, place => Views[ side ].ScrollDesignBlock( path, index, heading ? 0 : ShareAbove( place ), offBand: false ) is not null );
            return;
        }

        DocumentLocation beginning = new( side, path )
        {
            BlockIndex = 0
        };
        Move( side, () =>
        {
            Linked.RestoreCodeViewport( side, new( beginning ) );
            Views[ side ].ScrollDesignBlock( path, 0, 0, offBand: false );
        } );
        Arrive( named ? location : beginning, beginning, !named );
    }

    /// <summary>
    /// The source place that the reader is at (#414), the one that the status bar names: the first whole line on the screen once the page has moved, otherwise the caret or the place of
    /// the last jump. A document in which nobody has read yet is at its beginning, and an image has no place to name.
    /// </summary>
    public ( SourceBuffer Buffer, int Offset )? PlaceRead()
    {
        var side = State.ActiveSide;
        var ( path, location, share ) = DocumentPosition.Resolve( State, side, State.ActivePath, host.IsReading( side ) );
        if ( path is null )
            return null;
        var buffer = Session.FindBuffer( side, path ) ?? ( Session.BookFor( side )?.FindDocument( path ) is null ? null : Session.Open( side, path ) );
        if ( buffer is null )
            return null;
        var place = location is null ? new( side, path )
        {
            BlockIndex = 0
        } : FirstLine( location, share );
        return ( buffer, Linked.ResolveSourceOffset( buffer, place, 0 ) );
    }

    /// <summary>Whether the last lines of the book stand on the screen, which is as far as its reader can go.</summary>
    public bool ShowsEnd()
    {
        var side = State.ActiveSide;
        if ( Linked.ReadingInput( side ) != EditorView.Design || Views[ side ].DesignScroll is not { Viewport.Height: > 0 } scroll || Session.BookFor( side ) is not { } book )
            return false;
        return scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - ReadingScreens.Tolerance &&
            ( State.ScopeFor( side, book ) == BookViewScope.EntireEpub || book.Documents is [ .., var last ] && last.Path == State.ResourceFor( side, book ) );
    }

    /// <summary>
    /// The viewport stores a page as a paragraph and the share of it above the screen. The text of that place is the first whole line on the screen, which belongs to the next paragraph
    /// when the last line of this one is cut.
    /// </summary>
    private DocumentLocation FirstLine( DocumentLocation place, double share )
    {
        var views = Views[ place.Side ];
        if ( share <= 0 || place is not { SourceOffset: null, BlockIndex: { } index } || !views.TryGetLaidOutDesignBlock( ( place.Path, index ), out var block ) ||
             EditableDesignParagraph.DisplayOf( block ) is not { IsVisible: true } display || display.TranslatePoint( default, block ) is not { } corner )
            return place;
        if ( DesignTextSelection.LineBelow( display, share * block.Bounds.Height - corner.Y ) is { } text )
        {
            return place with
            {
                TextOffset = text
            };
        }

        return !views.TryGetLaidOutDesignBlock( ( place.Path, index + 1 ), out _ ) ? place : new( place.Side, place.Path )
        {
            BlockIndex = index + 1
        };
    }

    /// <summary>The viewport of a side as it stands, for <see cref="Return"/>.</summary>
    public ReadingPosition? Viewport( BookSide side )
    {
        CaptureWorkspaceReading();
        if ( Session.BookFor( side ) is not { } book || State.ResourceFor( side, book ) is not { } path )
            return null;
        return DocumentViewport.Restore( State, side, book, path, Linked.ReadingInput( side ) ) ?? new( new( side, path ) );
    }

    /// <summary>Brings back the exact viewport that the reader left (#414). The reading goes on from there with the next scroll.</summary>
    public void Return( ReadingPosition reading )
    {
        var side = reading.Location.Side;
        Move( side, () =>
        {
            StoreReading( reading );
            RestoreViewports( side );
        } );
        EndReveal( side );
        host.ReadingChanged( side, revealed: false );
    }

    private void Show( DocumentLocation location, SourceBuffer buffer, int? block, Func<DocumentLocation, bool> showBlock )
    {
        var reading = Linked.SourceLocation( buffer, Linked.ResolveSourceOffset( buffer, location, location.SourceOffset ?? 0 ) );
        var found = false;
        Move( location.Side, ShowInEditors );
        Arrive( location, found ? reading : null, found );
        return;

        void ShowInEditors()
        {
            // An invalid draft has no elements, so there only a source offset moves the caret.
            var caret = location with
            {
                SourceOffset = location.SourceOffset ?? ( buffer.Error is null ? reading.SourceOffset : null )
            };
            found = State.Editor is EditorView.Code or EditorView.Split && Linked.RevealInCode( caret );
            if ( State.Editor is not ( EditorView.Design or EditorView.Split ) || block is not { } index )
                return;
            var place = reading with
            {
                BlockIndex = index
            };
            if ( !showBlock( place ) )
                return;
            host.SelectParagraph( buffer, index );
            reading = place;
            found = true;
        }
    }

    /// <summary>Moves the editors of a side without taking their scrolling for the reader's. The place that they show stays in charge until the reader moves on.</summary>
    private void Move( BookSide side, Action move )
    {
        SuppressBookRevealReads( side );
        using ( host.Restoring.Enter() )
        {
            host.UpdateLayout();
            move();
            host.UpdateLayout();
        }
    }

    private void Arrive( DocumentLocation place, DocumentLocation? reading, bool found )
    {
        State.ViewFor( place.Side, place.Path ).Position = place;
        if ( reading is not null )
        {
            StoreReading( new( reading ) );
        }

        host.ShowStatus( found ? ControlsText.Format( DocumentSurfacesText.LocationSelected, place.Side, place.Path, place.ElementId is { } id ? " #" + id : "" ) :
            DocumentSurfacesText.ThisElementHasNoVisibleDesignBlockUseCode );
        host.ReadingChanged( place.Side, revealed: true );
    }

    /// <summary>The share of a paragraph above the line that holds a place, or none for its first line.</summary>
    private double ShareAbove( DocumentLocation place ) =>
        place.BlockIndex is { } index && Views[ place.Side ].TryGetDesignBlock( ( place.Path, index ), out var block ) &&
        LineOf( block, 0 ) is { } first && LineOf( block, place.TextOffset ) is { } line && line.Top > first.Top ? line.Top / Math.Max( 1, block.Bounds.Height ) : 0;

    /// <summary>The line of a paragraph that holds a text offset, in the coordinates of its block.</summary>
    private static Rect? LineOf( Control block, int offset )
    {
        if ( EditableDesignParagraph.DisplayOf( block ) is not { IsVisible: true } display || display.TranslatePoint( new( display.Padding.Left, display.Padding.Top ), block ) is not { } corner )
            return null;
        return display.TextLayout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, offset ) ).Translate( corner );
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
        RememberSharedPlaces( side, !independent && !State.IsSplitScrollLinked( side ) );
    }

    /// <summary>
    /// Code or Design alone comes up where the reader was last, in either of them. Where the two scroll apart, that is no place of the view that shows it until the reader moves it, and the
    /// split gets both places back (#727).
    /// </summary>
    private void RememberSharedPlaces( BookSide side, bool shared )
    {
        _sharedPlaces[ ( side, EditorView.Code ) ] = shared ? ReadCodeViewport( side ) : null;
        _sharedPlaces[ ( side, EditorView.Design ) ] = shared ? ReadDesignViewport( side ) : null;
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
        TextBox? typed = null;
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
                typed = cell.Editor;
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
        if ( State.ActivePath is { } active && State.ViewFor( State.ActiveSide, active ).Selection is { } unchanged && _capturedSelections.GetValueOrDefault( ( State.ActiveSide, active ) ) == unchanged )
        {
            if ( typed is not null )
            {
                Views[ State.ActiveSide ].DesignFlow?.KeepPlaceFrom( typed );
            }

            RestoreViewports( State.ActiveSide );
        }

        host.RestoreCompanion();
        host.UpdateLayout();
    }
}
