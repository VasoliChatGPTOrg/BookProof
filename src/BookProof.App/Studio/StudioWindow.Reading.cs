using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Threading;
using BookProof.Core;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<BookSide, ScrollViewer> _codeBookScrolls = [ ];
    private readonly Dictionary<BookSide, Book> _renderedBooks = [ ];
    private bool _restoringLocations, _focusRestoredDocument, _capturingWorkspaceReading;
    private readonly Dictionary<( BookSide Side, EditorView Renderer ), int> _pendingViewportReads = [ ];
    private readonly HashSet<BookSide> _bookRevealReads = [ ];
    private int _viewportReadSequence;
    private void SuppressBookRevealReads( BookSide side )
    {
        _bookRevealReads.Add( side );
        _pendingViewportReads.Remove( ( side, EditorView.Code ) );
        _pendingViewportReads.Remove( ( side, EditorView.Design ) );
    }
    private void QueueViewportReading( BookSide side, EditorView renderer )
    {
        if ( _rendering || _restoringLocations || _capturingWorkspaceReading || _closed || _pdfFocused || _bookRevealReads.Contains( side ) || State.ActiveSide != side || ReadingInput( side ) != renderer )
            return;
        var key = ( side, renderer );
        if ( _pendingViewportReads.ContainsKey( key ) )
            return;
        var sequence = ++ _viewportReadSequence;
        _pendingViewportReads[ key ] = sequence;
        Dispatcher.UIThread.Post( ( )=>
        {
            if ( ! _pendingViewportReads.TryGetValue( key, out var pending ) || pending != sequence )
                return;
            _pendingViewportReads.Remove( key );
            if ( _closed || _rendering || _restoringLocations || _bookRevealReads.Contains( side ) || ReadingInput( side ) != renderer )
                return;
            if ( renderer == EditorView.Code )
            {
                CaptureCodeReading( side );
            }
            else if ( _scrolls.FirstOrDefault( p=>p.Key.StartsWith( side + ":", StringComparison.Ordinal ) ).Value is { } scroll )
            {
                CaptureDesignReading( side, scroll );
            }
        },
DispatcherPriority.Background );
    }
    private async Task SetBookScopeAsync( BookViewScope scope )
    {
        CaptureWorkspaceReading( );
        if ( scope == BookViewScope.CurrentHtml )
        {
            foreach ( var ( side, path ) in State.ReadingResources )
            {
                if ( _syncReading.GetValueOrDefault( side ) && Session.BookFor( side ) is { } book && WorkspaceState.IsTextResource( book, path ) )
                {
                    State.ActiveResources[ side ] = path;
                    if ( State.ActiveSide == side )
                    {
                        State.ActivePath = path;
                    }
                }
            }
        }

        State.Scope = scope;
        await RefreshLiveAsync( false );
    }

    private void CaptureWorkspaceReading( )
    {
        if ( _restoringLocations || Mockup )
            return;
        if ( ! _restoringToolLayout )
        {
            CaptureToolLayout( );
        }

        CaptureToolDockState( );
        _pendingViewportReads.Clear( );
        _capturingWorkspaceReading = true;
        try
        {
            foreach ( var side in Enum.GetValues<BookSide>( ) )
            {
                if ( ! _renderedBooks.TryGetValue( side, out var book ) || ! ReferenceEquals( book, Session.BookFor( side ) ) )
                    continue;
                var path = State.ResourceFor( side, book );
                if ( path == null )
                    continue;
                var code = CodeEditors.Values.Where( c=>c.Tag is DocumentLocation l && l.Side == side ).ToArray( );
                if ( code.Length > 0 )
                {
                    CaptureCodeReading( side );
                }

                if ( _scrolls.FirstOrDefault( p=>p.Key.StartsWith( side + ":", StringComparison.Ordinal ) ).Value is { } scroll )
                {
                    CaptureDesignReading( side, scroll );
                }
            }
            CapturePdfReading( );
        }
        finally
        {
            _capturingWorkspaceReading = false;
        }
    }
    private void StoreReading( ReadingPosition reading )
    {
        State.ViewFor( reading.Location.Side, reading.Location.Path ).Reading = reading;
        State.ReadingResources[ reading.Location.Side ] = reading.Location.Path;
        StoreRendererReading( reading, EditorView.Code, false );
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
        if ( logical )
        {
            view.Reading = reading;
            State.ReadingResources[ side ] = path;
        }
    }
    private void CaptureDesignReading( BookSide side, ScrollViewer scroll )
    {
        if ( _rendering || _restoringLocations || scroll.Content is not DocumentFlowPanel flow || scroll.Bounds.Height <= 0 )
            return;
        var candidates = _designAnchors.Where( p=>p.Key.Side == side && p.Value.GetVisualAncestors( ).Contains( flow ) )
            .Select( p=>( p.Key, Control:p.Value, Top:p.Value.TranslatePoint( default, flow )?.Y ?? 0 ) ).OrderBy( p=>p.Top ).ToArray( );
        var target = candidates.FirstOrDefault( p=>p.Top + p.Control.Bounds.Height >= scroll.Offset.Y );
        if ( target.Control == null )
            return;
        var location = ( DocumentLocation ) target.Control.Tag !;
        var reading = new ReadingPosition( location with
        {
            BlockIndex = target.Key.Index,
            SourceOffset = null
        },
Math.Clamp( ( scroll.Offset.Y - target.Top ) / Math.Max( 1, target.Control.Bounds.Height ), 0, 1 ) );
        var active = ReadingInput( side ) == EditorView.Design;
        StoreRendererReading( reading, EditorView.Design, active );
        if ( active )
        {
            FollowSplitViewport( reading, EditorView.Design );
            NavigationChanged( side, true );
            if ( ! _capturingWorkspaceReading )
            {
                QueuePositionStatus( );
            }
        }
    }
    private void CaptureCodeReading( BookSide side )
    {
        if ( _rendering || _restoringLocations )
            return;
        var editors = CodeEditors.Values.Where( c=>c.Tag is DocumentLocation l && l.Side == side ).ToArray( );
        if ( editors.Length == 0 )
            return;
        NativeCodeEditor editor;
        double offset;
        if ( _codeBookScrolls.TryGetValue( side, out var outer ) && outer.Content is Control content )
        {
            editor = editors.OrderBy( e=>e.TranslatePoint( default, content )?.Y ?? 0 ).FirstOrDefault( e=>( e.TranslatePoint( default, content )?.Y ?? 0 ) + e.Bounds.Height >= outer.Offset.Y ) ?? editors[ ^ 1 ];
            offset = Math.Max( 0, outer.Offset.Y - ( editor.TranslatePoint( default, content )?.Y ?? 0 ) ) + editor.VerticalOffset;
        }
        else
        {
            editor = editors[ 0 ];
            offset = editor.VerticalOffset;
        }
        var location = ( DocumentLocation ) editor.Tag !;
        var buffer = Session.Buffers.FirstOrDefault( b=>b.Side == side && b.Path == location.Path );
        if ( buffer == null )
            return;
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

        var hit = editor.TextArea.TextView.GetPosition( new Point( x, offset + height * .1 ) );
        var raw = hit is { } position && position.Line == line ? editor.Document.GetOffset( position.Line, position.Column ):sourceLine.Offset;
        var sourceLocation = SourceLocation( buffer, raw );
        if ( sourceLocation.BlockIndex == null && buffer.Error == null && Session.BookFor( side )?.AllDocuments.Any( d=>d.Path == buffer.Path ) == true )
        {
            var opening = SourceLocationModel( buffer ).Blocks.Select( b=>b.SourceReference?.Position.Index ).FirstOrDefault( p=>p >= raw && p <= sourceLine.EndOffset );
            if ( opening is { } start )
            {
                sourceLocation = SourceLocation( buffer, start );
            }
        }
        var reading = new ReadingPosition( sourceLocation, ( offset % height ) / height );
        var active = ReadingInput( side ) == EditorView.Code;
        StoreRendererReading( reading, EditorView.Code, active );
        if ( active )
        {
            FollowSplitViewport( reading, EditorView.Code );
            NavigationChanged( side, true );
            if ( ! _capturingWorkspaceReading )
            {
                QueuePositionStatus( );
            }
        }
    }
    private void CapturePdfReading( )
    {
        if ( _rendering || _restoringLocations || _restoringPdf || _livePdfRendering || _livePdfRenderError != null || _livePdfViewport == null || _livePdfImage == null || ! double.IsFinite( _livePdfImage.Width ) || ! double.IsFinite( _livePdfImage.Height ) || _livePdfImage.Width <= 0 || _livePdfImage.Height <= 0 )
            return;
        State.PdfView = new( )
        {
            NightColors = State.PdfView.NightColors,
            Zoom = _livePdfZoom,
            FitWidth = _pdfFitWidth,
            FitPage = _pdfFitPage,
            Page = Session.Project.PdfPage,
            ViewportX = Math.Clamp( _livePdfViewport.Offset.X / _livePdfImage.Width, 0, 1 ),
            ViewportY = Math.Clamp( _livePdfViewport.Offset.Y / _livePdfImage.Height, 0, 1 )
        };
    }

    private void RestoreWorkspaceReading( )
    {
        UpdateLayout( );
        foreach ( var side in Enum.GetValues<BookSide>( ) )
        {
            var book = Session.BookFor( side );
            if ( book == null )
                continue;
            var active = State.ResourceFor( side, book );
            if ( active == null )
                continue;
            var path = State.Scope == BookViewScope.EntireEpub && State.ReadingResources.TryGetValue( side, out var remembered ) && book.AllDocuments.Any( d=>d.Path == remembered ) ? remembered:active;
            var view = State.ViewFor( side, path );
            var reading = view.Reading ?? ( view.Position == null ? null:new ReadingPosition( view.Position ) );
            var independent = HasSplit( side, active ) && ! State.IsSplitScrollLinked( side );
            ReadingPosition? RendererReading( EditorView renderer )
            {
                if ( ! independent )
                    return reading;
                var resources = renderer == EditorView.Code ? State.CodeReadingResources:State.DesignReadingResources;
                var resource = State.Scope == BookViewScope.EntireEpub && resources.TryGetValue( side, out var saved ) && book.AllDocuments.Any( d=>d.Path == saved ) ? saved:active;
                var preference = State.ViewFor( side, resource );
                return ( renderer == EditorView.Code ? preference.CodeReading:preference.DesignReading ) ?? reading;
            }
            RestoreCodeViewport( side, RendererReading( EditorView.Code ) );
            var design = RendererReading( EditorView.Design );
            if ( design is { Location:{ BlockIndex:null, ElementId:null } } && Session.Open( side, design.Location.Path ).Error != null )
            {
                design = State.ViewFor( side, design.Location.Path ).DesignReading;
            }

            RestoreDesignViewport( side, design );
        }
        foreach ( var ( key, target ) in _designAnchors )
        {
            var selection = State.ViewFor( key.Side, key.Path ).Selection;
            if ( selection == null )
                continue;
            if ( selection.Anchor.BlockIndex != key.Index || selection.Active.BlockIndex != key.Index )
                continue;
            var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>( ).FirstOrDefault( );
            if ( display == null )
                continue;
            display.SelectionStart = selection.Anchor.TextOffset;
            display.SelectionEnd = selection.Active.TextOffset;
            var designFocused = State.Editor == EditorView.Design || State.Editor == EditorView.Split && State.ViewFor( key.Side, key.Path ).ActiveSubview == EditorView.Design;
            if ( _focusRestoredDocument && State.ActiveSide == key.Side && State.ActivePath == key.Path && designFocused && target is Grid cell && cell.Children.OfType<TextBox>( ).FirstOrDefault( ) is { } edit )
            {
                display.IsVisible = false;
                edit.IsVisible = true;
                edit.Focus( );
                edit.SelectionStart = selection.Anchor.TextOffset;
                edit.SelectionEnd = selection.Active.TextOffset;
                edit.CaretIndex = selection.Active.TextOffset;
            }
        }
        if ( _focusRestoredDocument && State.ActivePath is { } selected && ( State.Editor == EditorView.Code || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, selected ).ActiveSubview == EditorView.Code ) && CodeEditors.TryGetValue( State.ActiveSide + ":" + selected, out var activeCode ) )
        {
            activeCode.TextArea.Focus( );
        }

        UpdateLayout( );
        RestorePdfReading( );
        UpdateLayout( );
    }
    private void RestorePdfReading( )
    {
        if ( _livePdfViewport != null && _livePdfImage != null && double.IsFinite( _livePdfImage.Width ) && double.IsFinite( _livePdfImage.Height ) && State.PdfView.Page == Session.Project.PdfPage )
        {
            _livePdfViewport.Offset = new( State.PdfView.ViewportX * Math.Max( 0, _livePdfImage.Width ), State.PdfView.ViewportY * Math.Max( 0, _livePdfImage.Height ) );
        }
    }
}
