using System.Globalization;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static bool AcrossDesignBlocks( DocumentSelection? selection ) => selection is { Anchor.BlockIndex: { } first, Active.BlockIndex: { } last } && first != last;

    private DocumentSelection? CurrentDesignRange => !ContentUsesCode && ActiveBuffer is { } buffer &&
        State.ViewFor( buffer.Side, buffer.Path ).Selection is { } selection && AcrossDesignBlocks( selection ) ? selection : null;

    /// <summary>
    /// One Design pane's pointer drag across blocks: the pane, where the drag started, which pointer holds it and whether it has
    /// crossed into another block.
    /// </summary>
    private sealed class DesignRangeDrag( ScrollViewer scroll, BookSide side )
    {
        internal ScrollViewer Scroll { get; } = scroll;
        internal BookSide Side { get; } = side;
        internal DocumentLocation? Anchor { get; set; }
        internal IPointer? Pointer { get; set; }
        internal bool MovedAcross { get; set; }

        internal void Reset()
        {
            Anchor = null;
            Pointer = null;
            MovedAcross = false;
        }
    }

    private void AttachDesignRange( ScrollViewer scroll, BookSide side )
    {
        var drag = new DesignRangeDrag( scroll, side );
        var autoscroll = new DragAutoscroll( scroll, point => ExtendDesignDrag( drag, point, false ) );
        scroll.AddHandler( PointerPressedEvent, ( _, args ) => BeginDesignDrag( drag, autoscroll, args ), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerMovedEvent, ( _, args ) => MoveDesignDrag( drag, autoscroll, args ), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerReleasedEvent, ( _, args ) => EndDesignDrag( drag, autoscroll, args ), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( KeyDownEvent, ( _, args ) => Events.Start( () => DesignRangeKeyDownAsync( side, args ) ), RoutingStrategies.Tunnel );
        scroll.AddHandler( TextInputEvent, ( _, args ) => Events.Start( () => DesignRangeTextInputAsync( args ) ), RoutingStrategies.Tunnel );
    }

    private void BeginDesignDrag( DesignRangeDrag drag, DragAutoscroll autoscroll, PointerPressedEventArgs args )
    {
        autoscroll.Stop();
        drag.Reset();
        if ( !args.GetCurrentPoint( drag.Scroll ).Properties.IsLeftButtonPressed ||
            args.KeyModifiers is not ( KeyModifiers.None or KeyModifiers.Shift ) )
            return;
        var position = args.GetPosition( drag.Scroll );
        if ( DesignRangeHit( drag.Scroll, drag.Side, position ) is not { } hit )
            return;

        var extending = args.KeyModifiers == KeyModifiers.Shift;
        drag.Pointer = args.Pointer;
        drag.Anchor = extending ? State.ViewFor( drag.Side, hit.Path ).Selection?.Anchor ?? hit : hit;
        if ( extending && drag.Anchor.BlockIndex != hit.BlockIndex )
        {
            ExtendDesignDrag( drag, position, true );
            args.Pointer.Capture( drag.Scroll );
            args.Handled = true;
        }

        autoscroll.Start( position );
    }

    private void MoveDesignDrag( DesignRangeDrag drag, DragAutoscroll autoscroll, PointerEventArgs args )
    {
        if ( drag.Pointer != args.Pointer || drag.Anchor is null )
            return;
        var position = args.GetPosition( drag.Scroll );
        autoscroll.Track( position );
        drag.MovedAcross |= ExtendDesignDrag( drag, position, false );
        args.Handled |= drag.MovedAcross;
    }

    private void EndDesignDrag( DesignRangeDrag drag, DragAutoscroll autoscroll, PointerReleasedEventArgs args )
    {
        if ( drag.Pointer != args.Pointer )
            return;
        autoscroll.Stop();
        if ( drag.MovedAcross )
        {
            ExtendDesignDrag( drag, args.GetPosition( drag.Scroll ), true );
            args.Pointer.Capture( null );
            args.Handled = true;
        }

        drag.Reset();
    }

    /// <summary>Extends the drag's range to the block under <paramref name="point"/>; returns whether the range now crosses blocks.</summary>
    private bool ExtendDesignDrag( DesignRangeDrag drag, Point point, bool focus )
    {
        if ( drag.Anchor is not { } start || DesignRangeHit( drag.Scroll, drag.Side, point ) is not { } end )
            return false;
        if ( start.Path != end.Path )
        {
            GlobalStatus.Text = UiText.DesignRangeResourceBoundary;
            return false;
        }
        if ( !drag.MovedAcross && start.BlockIndex == end.BlockIndex ||
            Session.FindBuffer( drag.Side, start.Path ) is not { } buffer )
            return false;
        drag.MovedAcross = true;
        SetDesignRange( buffer, new( start, end ), focus );
        return true;
    }

    private async Task DesignRangeKeyDownAsync( BookSide side, KeyEventArgs args )
    {
        if ( args.Handled || ActiveBuffer is not { } buffer || buffer.Side != side || ContentUsesCode ||
            State.ViewFor( side, buffer.Path ).Selection is not { } range )
            return;
        if ( TryExtendDesignRange( buffer, range, args ) )
            return;
        if ( !AcrossDesignBlocks( range ) && args.Key != Key.A )
            return;

        if ( ShortcutConvention.Current.IsCommand( args.KeyModifiers ) && !args.KeyModifiers.HasFlag( KeyModifiers.Shift ) )
        {
            await CopyOrCutDesignRangeAsync( range, args );
            return;
        }

        switch ( args )
        {
            case { Key: Key.Enter, KeyModifiers: KeyModifiers.None or KeyModifiers.Shift }:
                args.Handled = true;
                var soft = args.KeyModifiers == KeyModifiers.Shift;
                await EditDesignRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.Break( source, start, end, soft, token ) );
                break;
            case { KeyModifiers: KeyModifiers.None, Key: Key.Back or Key.Delete }:
                args.Handled = true;
                await ReplaceDesignRangeAsync( "" );
                break;
        }
    }

    /// <summary>Runs the copy or cut command for its key when the range spans blocks.</summary>
    private async Task CopyOrCutDesignRangeAsync( DocumentSelection range, KeyEventArgs args )
    {
        var command = args.Key switch
        {
            Key.C => "copy",
            Key.X => "cut",
            _ => null
        };
        if ( command is null || !AcrossDesignBlocks( range ) )
            return;
        args.Handled = true;
        await ExecuteAsync( command );
    }

    private async Task DesignRangeTextInputAsync( TextInputEventArgs args )
    {
        if ( CurrentDesignRange is null || args.Text is not { Length: > 0 } value || value.Any( char.IsControl ) )
            return;
        args.Handled = true;
        await ReplaceDesignRangeAsync( value );
    }

    private DocumentLocation? DesignRangeHit( ScrollViewer scroll, BookSide side, Point point )
    {
        var clamped = new Point( Math.Clamp( point.X, 0, Math.Max( 0, scroll.Bounds.Width - 1 ) ),
            Math.Clamp( point.Y, 0, Math.Max( 0, scroll.Bounds.Height - 1 ) ) );
        if ( scroll.InputHitTest( clamped ) is not Visual target )
            return null;
        foreach ( var visual in target.GetSelfAndVisualAncestors().TakeWhile( item => !ReferenceEquals( item, scroll ) ) )
        {
            switch ( visual )
            {
                case SelectableTextBlock { Tag: DocumentLocation location } display when scroll.TranslatePoint( clamped, display ) is { } relative:
                    return location with
                    {
                        TextOffset = DesignTextSelection.TextOffsetAt( display, relative ),
                        SourceOffset = null
                    };
                case EditableDesignParagraph { Tag: DocumentLocation editing, Editor.IsVisible: true } paragraph
                    when paragraph.Editor.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter &&
                        scroll.TranslatePoint( clamped, presenter ) is { } editPoint && Session.FindBuffer( side, editing.Path ) is { } buffer:
                    var model = SourceLocationModel( buffer );
                    if ( editing.BlockIndex is not { } index || index >= model.Blocks.Count )
                        continue;
                    var position = model.EditingPosition( model.Blocks[ index ], presenter.TextLayout.HitTestPoint( editPoint ).TextPosition );
                    return editing with
                    {
                        TextOffset = position.TextOffset,
                        SourceOffset = position.SourceOffset
                    };
            }
        }
        return null;
    }

    private void SetDesignRange( SourceBuffer buffer, DocumentSelection range, bool focus )
    {
        var view = State.ViewFor( buffer.Side, buffer.Path );
        view.Selection = range;
        view.Position = range.Active;
        view.ActiveSubview = EditorView.Design;
        if ( range.Active.BlockIndex is { } index )
        {
            SelectParagraph( buffer, index, preserveSelection: true );
            if ( focus && Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var target ) &&
                EditableDesignParagraph.DisplayOf( target ) is { } display )
            {
                using ( _restoringLocations.Enter() )
                {
                    display.Focus();
                }
            }
        }
        HighlightDesignSelection( buffer, expandCaretElement: false );
        LinkDesignSelection( buffer, navigate: false );
        UpdateDocumentStatus();
    }

    private bool TryExtendDesignRange( SourceBuffer buffer, DocumentSelection range, KeyEventArgs args )
    {
        var shift = args.KeyModifiers.HasFlag( KeyModifiers.Shift );
        var command = ShortcutConvention.Current.IsCommand( args.KeyModifiers );
        var blocks = SourceLocationModel( buffer ).Blocks;
        if ( blocks.Count == 0 || range.Active.BlockIndex is not { } index || index >= blocks.Count || args.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
            return false;
        if ( command && args.Key == Key.A )
        {
            args.Handled = true;
            SetDesignRange( buffer, new( Position( 0, 0 ), Position( blocks.Count - 1, blocks[ ^ 1 ].TextContent.Length ) ), true );
            return true;
        }
        if ( args.Key is not ( Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End ) )
            return false;

        var active = range.Active;
        var text = blocks[ index ].TextContent;
        var offset = Math.Clamp( active.TextOffset, 0, text.Length );
        var backward = args.Key is Key.Left or Key.Up or Key.Home;
        var across = AcrossDesignBlocks( range );
        if ( !shift )
        {
            if ( !across || command )
                return false;
            var collapseToAnchor = backward == ( range.Direction == SelectionDirection.Forward );
            var edge = collapseToAnchor ? range.Anchor : active;
            args.Handled = true;
            SetDesignRange( buffer, new( edge, edge ), true );
            if ( buffer is { ReadOnly: false, Error: null } )
            {
                ResumeContentParagraph( buffer );
            }
            return true;
        }
        if ( args.Key is Key.Up or Key.Down )
        {
            if ( VisualRangeStep( buffer, index, offset, backward, out var row ) )
            {
                if ( !across && row.Index == index )
                    return false;
                ( index, offset ) = row;
            }
            else
            {
                return false;
            }
        }
        else if ( command && args.Key is Key.Home or Key.End )
        {
            index = backward ? 0 : blocks.Count - 1;
            offset = backward ? 0 : blocks[ index ].TextContent.Length;
        }
        else if ( args.Key is Key.Home or Key.End )
        {
            if ( !across )
                return false;
            offset = backward ? 0 : text.Length;
        }
        else if ( backward ? offset == 0 : offset == text.Length )
        {
            var next = index + ( backward ? - 1 : 1 );
            if ( next >= 0 && next < blocks.Count )
            {
                index = next;
                offset = backward ? blocks[ index ].TextContent.Length : 0;
            }
        }
        else
        {
            if ( !across && !command )
                return false;
            offset = HorizontalRangeStep( text, offset, backward, command );
        }

        args.Handled = true;
        SetDesignRange( buffer, new( range.Anchor, Position( index, offset ) ), true );
        return true;

        DocumentLocation Position( int block, int caret ) => new( buffer.Side, buffer.Path, blocks[ block ].Id, caret )
        {
            BlockIndex = block
        };
    }

    private bool VisualRangeStep( SourceBuffer buffer, int index, int offset, bool backward, out ( int Index, int Offset ) position )
    {
        position = ( index, offset );
        var pane = Views[ buffer.Side ];
        if ( !pane.TryGetDesignBlock( ( buffer.Path, index ), out var control ) || EditableDesignParagraph.DisplayOf( control ) is not { } display )
            return false;
        var layout = display.TextLayout;
        var caret = layout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, offset ) );
        var nextY = caret.Y + caret.Height * ( backward ? - .5 : 1.5 );
        if ( nextY < 0 || nextY >= layout.Height )
        {
            index += backward ? - 1 : 1;
            if ( !pane.TryGetDesignBlock( ( buffer.Path, index ), out var neighboring ) || EditableDesignParagraph.DisplayOf( neighboring ) is not { } next )
                return false;
            display = next;
            layout = display.TextLayout;
            nextY = backward ? Math.Max( 0, layout.Height - 1 ) : 0;
        }
        var hit = layout.HitTestPoint( new Point( caret.X, nextY ) );
        position = ( index, DesignTextSelection.TextOffset( display, hit.TextPosition ) );
        return true;
    }

    private static int HorizontalRangeStep( string text, int offset, bool backward, bool word )
    {
        IEnumerable<int> boundaries = StringInfo.ParseCombiningCharacters( text );
        if ( word )
        {
            boundaries = boundaries.Where( index => char.IsLetterOrDigit( text, index ) &&
                ( index == 0 || !char.IsLetterOrDigit( text, index - 1 ) ) );
        }
        return backward ? boundaries.LastOrDefault( item => item < offset ) : boundaries.FirstOrDefault( item => item > offset, text.Length );
    }

    private Task ReplaceDesignRangeAsync( string value ) =>
        EditDesignRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.ReplaceAcrossBlocks( source, start, end, value, token ) );

    private async Task EditDesignRangeAsync( Func<string, int, int, CancellationToken, SourceStructureResult> transform )
    {
        if ( CurrentDesignRange is null )
            return;
        if ( ContentEditingUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var input = CaptureContentSelection();
        try
        {
            if ( await TransformContentAsync( input, transform, UiText.DesignRangeEdited ) )
            {
                ResumeContentParagraph( input.Source.Buffer );
            }
        }
        catch ( InvalidDataException error )
        {
            GlobalStatus.Text = error.Message;
        }
    }
}
