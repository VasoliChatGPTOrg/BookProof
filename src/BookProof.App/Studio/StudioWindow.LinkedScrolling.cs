using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using BookProof.Core;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    // AvaloniaEdit 12's offset methods only apply its template. Use the actual viewport.
    private static void SetSourceViewport( NativeCodeEditor editor, double? x = null, double? y = null )
    {
        editor.ApplyTemplate( );
        var scroll = editor.TextArea.GetVisualAncestors( ).OfType<ScrollViewer>( ).FirstOrDefault( s=>s.GetVisualAncestors( ).Contains( editor ) );
        if ( scroll != null )
        {
            scroll.Offset = new( x ?? scroll.Offset.X, y ?? scroll.Offset.Y );
        }
    }
    private bool HasSplit( BookSide side, string path )=>CodeEditors.ContainsKey( side + ":" + path ) && _designRenderRevisions.ContainsKey( ( side, path ) );
    private EditorView ReadingInput( BookSide side )
    {
        var path = State.ActiveResources.GetValueOrDefault( side );
        if ( path == null )
            return EditorView.Design;
        if ( ! CodeEditors.ContainsKey( side + ":" + path ) )
            return EditorView.Design;
        return ! HasSplit( side, path ) ? EditorView.Code:State.ViewFor( side, path ).ActiveSubview;
    }
    private void ActivateRenderedSubview( BookSide side, string path, EditorView renderer )
    {
        var view = State.ViewFor( side, path );
        view.ActiveSubview = renderer;
        if ( _rendering || _restoringLocations )
            return;
        _bookRevealReads.Remove( side );
        view.Editor = HasSplit( side, path ) ? EditorView.Split:renderer;
        ActivateBookSource( side, path );
        UpdateActiveDocumentTabs( );
    }
    private void ToggleSplitScrolling( )
    {
        if ( SplitScrollingUnavailable( ) is { } unavailable )
        {
            GlobalStatus.Text = unavailable;
            return;
        }
        State.SplitScrollLinks[ State.ActiveSide ] = ! State.IsSplitScrollLinked( State.ActiveSide );
        UpdateSyncControls( );
        GlobalStatus.Text = State.IsSplitScrollLinked( State.ActiveSide ) ? "Code and Design scrolling linked for this source":"Code and Design scroll independently for this source";
    }
    private string? SplitScrollingUnavailable( )=>_pdfFocused || State.ActivePath is not { } path || ! HasSplit( State.ActiveSide, path ) ? "Use Split in a book source to link its Code and Design viewports.":null;

    private void FollowSplitViewport( ReadingPosition reading, EditorView from )
    {
        var location = reading.Location;
        var side = location.Side;
        if ( _rendering || _restoringLocations || _capturingWorkspaceReading || _closed || FileWriteInProgress || _pdfFocused || State.ActiveSide != side || ! State.IsSplitScrollLinked( side ) || ! HasSplit( side, location.Path ) )
            return;
        if ( ! SelectedChangeTask.IsCompleted && _changeWork.IsRunning )
            return;
        if ( Session.Buffers.Any( b=>b.Side == side && b.Path == State.ActiveResources.GetValueOrDefault( side ) && b.Error != null ) )
            return;
        var buffer = Session.Open( side, location.Path );
        if ( ! CanLinkSelection( buffer ) || location.BlockIndex is not { } block || ! _designAnchors.TryGetValue( ( side, location.Path, block ), out var target ) )
            return;
        var scroll = target.GetVisualAncestors( ).OfType<ScrollViewer>( ).FirstOrDefault( );
        if ( scroll?.Content is not Control surface )
            return;
        var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>( ).FirstOrDefault( );
        var model = SourceLocationModel( buffer );
        var length = model.Blocks[ block ].TextContent.Length;
        _restoringLocations = true;
        try
        {
            if ( from == EditorView.Code )
            {
                var rect = display?.TextLayout.HitTestTextPosition( Math.Clamp( location.TextOffset, 0, length ) ) ?? default;
                var within = rect.Top + reading.Fraction * Math.Max( 1, rect.Height );
                scroll.Offset = new( scroll.Offset.X, ( target.TranslatePoint( default, surface )?.Y ?? 0 ) + within );
                StoreRendererReading( new( location with
                {
                    SourceOffset = null,
                    TextOffset = 0
                }, Math.Clamp( within / Math.Max( 1, target.Bounds.Height ), 0, 1 ) ),
EditorView.Design,
false );
            }
            else
            {
                var y = reading.Fraction * target.Bounds.Height;
                var top = 0d;
                var text = 0;
                var fraction = 0d;
                if ( display?.IsVisible == true )
                {
                    foreach ( var line in display.TextLayout.TextLines )
                    {
                        if ( y < top + line.Height )
                        {
                            text = line.FirstTextSourceIndex;
                            fraction = Math.Clamp( ( y - top ) / Math.Max( 1, line.Height ), 0, 1 );
                            break;
                        }
                        top += line.Height;
                        text = line.FirstTextSourceIndex;
                    }
                }

                var semantic = location with
                {
                    TextOffset = Math.Clamp( text, 0, length ),
                    SourceOffset = null
                };
                var raw = model.SourceOffsetAtLocation( semantic );
                if ( raw == null )
                    return;
                var code = CodeEditors[ side + ":" + location.Path ];
                var position = code.Document.GetLocation( raw.Value );
                code.ScrollTo( position.Line, position.Column );
                UpdateLayout( );
                var textView = code.TextArea.TextView;
                var point = textView.GetVisualPosition( new TextViewPosition( position.Line, position.Column ), VisualYPosition.LineTop );
                if ( _codeBookScrolls.TryGetValue( side, out var outer ) && outer.Content is Control content && textView.TranslatePoint( point - textView.ScrollOffset, content ) is { } translated )
                {
                    outer.Offset = new( Math.Max( 0, translated.X - outer.Viewport.Width / 2 ), Math.Max( 0, translated.Y + fraction * textView.DefaultLineHeight ) );
                }
                else
                {
                    SetSourceViewport( code, y:point.Y + fraction * textView.DefaultLineHeight );
                }

                StoreRendererReading( new( SourceLocation( buffer, raw.Value ), fraction ), EditorView.Code, false );
            }
            UpdateLayout( );
        }
        finally
        {
            _restoringLocations = false;
        }
    }
    private void RestoreCodeViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading == null || ! CodeEditors.TryGetValue( side + ":" + reading.Location.Path, out var code ) )
            return;
        var buffer = Session.Open( side, reading.Location.Path );
        var offset = ResolveSourceOffset( buffer, reading.Location, 0 );
        var line = code.Document.GetLineByOffset( offset ).LineNumber;
        var y = ( line - 1 + reading.Fraction ) * code.TextArea.TextView.DefaultLineHeight;
        var x = State.ViewFor( side, reading.Location.Path ).SourceHorizontalOffset;
        if ( _codeBookScrolls.TryGetValue( side, out var outer ) && outer.Content is Control content )
        {
            SetSourceViewport( code, x:0 );
            outer.Offset = new( x, ( code.TranslatePoint( default, content )?.Y ?? 0 ) + y );
        }
        else
        {
            SetSourceViewport( code, x, y );
        }
    }
    private void RestoreDesignViewport( BookSide side, ReadingPosition? reading )
    {
        if ( reading == null )
            return;
        var location = reading.Location;
        var view = State.ViewFor( side, location.Path );
        var semantic = location.BlockIndex == null && location.ElementId == null && view.Position is { BlockIndex:not null } caret ? caret:location;
        var index = semantic.BlockIndex;
        if ( index == null && Session.Open( side, location.Path ).Error == null )
        {
            index = SourceLocationModel( Session.Open( side, location.Path ) ).BlockAtAnchor( semantic.ElementId, semantic.SourceOffset );
        }

        if ( index is { } block && _designAnchors.TryGetValue( ( side, location.Path, block ), out var target ) && target.GetVisualAncestors( ).OfType<ScrollViewer>( ).FirstOrDefault( ) is { } scroll && scroll.Content is Control surface )
        {
            scroll.Offset = new( scroll.Offset.X, ( target.TranslatePoint( default, surface )?.Y ?? 0 ) + reading.Fraction * target.Bounds.Height );
        }
    }
}
