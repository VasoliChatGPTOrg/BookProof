using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Reading;

/// <summary>A book chapter in a reading-only view. The source and the project remain owned by the session.</summary>
public sealed class ReadingChapter : IDisposable
{
    private readonly EditingSession _session;
    private readonly Book _book;
    private readonly RenderedDesignDocument _document;
    private DesignViewport? _viewport;
    private ScrollViewer? _scroll;

    private ReadingChapter( EditingSession session, Book book, SourceBuffer buffer )
    {
        _session = session;
        _book = book;
        _document = new( buffer, book );
    }

    public static ReadingChapter? Open( EditingSession session, DocumentLocation location )
    {
        var book = session.BookFor( location.Side );
        if ( book?.FindDocument( location.Path ) is null )
            return null;
        return new( session, book, session.Open( location.Side, location.Path ) );
    }

    public bool IsCurrent => _document.IsCurrent && ReferenceEquals( _session.BookFor( _document.Buffer.Side ), _book )
        && ReferenceEquals( _session.FindBuffer( _document.Buffer.Side, _document.Buffer.Path ), _document.Buffer );

    public int BlockCount => _document.Model.Blocks.Count;

    /// <summary>Reopen after a text change. Never mount the chapter's controls in two viewports.</summary>
    public ScrollViewer? Render( Control theme, EventWork events, ReadingPreferences preferences, int virtualizationThreshold, double overscan )
    {
        if ( !IsCurrent )
            return null;
        if ( _scroll is not null )
            return _scroll;
        var state = _session.Workspace;
        var buffer = _document.Buffer;
        var paper = preferences.ApplyTo( state.PresentationFor( buffer.Side ) );
        DesignTextRenderer renderer = new( theme, buffer.Side, state.DarkPaper, null, paper, state, BookFontFaces.For( _book ), preferences );
        var panel = DocumentFlowRenderer.CreatePanel( state, _book, paper, renderer, theme );
        DocumentFlowRenderer pages = new( panel, renderer, events );
        var zoom = state.ViewFor( buffer.Side, buffer.Path ).Zoom;
        pages.Append( _document, zoom, BlockCount >= virtualizationThreshold );
        _scroll = pages.CreateScrollViewer();
        if ( panel.DeferredBlocks.Count > 0 )
        {
            _viewport = new( panel, _scroll, overscan );
        }
        return _scroll;
    }

    /// <summary>Capture a logical block and fraction so a different paper width can restore the same passage.</summary>
    public ReadingPosition? CapturePosition()
    {
        if ( !IsCurrent || _scroll is not { Content: DocumentFlowPanel flow } scroll || scroll.Bounds.Height <= 0 )
            return null;
        return flow.ReadPosition( scroll.Offset.Y, _document.DesignBlocks );
    }

    public bool RestorePosition( ReadingPosition position )
    {
        var location = position.Location;
        var buffer = _document.Buffer;
        if ( !IsCurrent || location.Side != buffer.Side || location.Path != buffer.Path || location.BlockIndex is not { } index ||
             _scroll is not { Bounds.Height: > 0 } || !double.IsFinite( position.Fraction ) )
            return false;
        return _document.ScrollDesignBlock( _scroll, index, position.Fraction, position.OffBand ) is not null;
    }

    public void Dispose()
    {
        _viewport?.Dispose();
        _document.Dispose();
    }
}
