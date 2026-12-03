using System.Globalization;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static bool AcrossDesignBlocks( DocumentSelection? selection ) => selection is { Anchor.BlockIndex: { } first, Active.BlockIndex: { } last } && first != last;

    private DocumentSelection? CurrentDesignRange => !ContentUsesCode && ActiveBuffer is { } buffer &&
        State.ViewFor( buffer.Side, buffer.Path ).Selection is { } selection && AcrossDesignBlocks( selection ) ? selection : null;

    private void AttachDesignRange( ScrollViewer scroll, BookSide side )
    {
        DocumentLocation? anchor = null;
        IPointer? pointer = null;
        Point pointerPosition = default;
        var movedAcross = false;
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds( 40 )
        };
        timer.Tick += ( _, _ ) =>
        {
            var height = scroll.Bounds.Height;
            var delta = pointerPosition.Y < 0 ? - 20 : pointerPosition.Y >= height ? 20 : 0;
            if ( anchor is null || pointer is null || delta == 0 )
                return;
            var y = Math.Clamp( scroll.Offset.Y + delta, 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
            if ( y == scroll.Offset.Y )
                return;
            scroll.Offset = new( scroll.Offset.X, y );
            scroll.UpdateLayout();
            Extend( pointerPosition, false );
        };
        scroll.DetachedFromVisualTree += ( _, _ ) => timer.Stop();
        scroll.AddHandler( PointerPressedEvent,
            ( _, args ) =>
        {
            timer.Stop();
            anchor = null;
            pointer = null;
            movedAcross = false;
            if ( !args.GetCurrentPoint( scroll ).Properties.IsLeftButtonPressed ||
                args.KeyModifiers is not ( KeyModifiers.None or KeyModifiers.Shift ) )
                return;
            pointerPosition = args.GetPosition( scroll );
            var hit = DesignRangeHit( scroll, side, pointerPosition );
            if ( hit is null )
                return;
            pointer = args.Pointer;
            anchor = args.KeyModifiers == KeyModifiers.Shift ? State.ViewFor( side, hit.Path ).Selection?.Anchor ?? hit : hit;
            if ( args.KeyModifiers == KeyModifiers.Shift && anchor.BlockIndex != hit.BlockIndex )
            {
                Extend( pointerPosition, true );
                args.Pointer.Capture( scroll );
                args.Handled = true;
            }
            timer.Start();
        },
            RoutingStrategies.Tunnel,
            true );
        scroll.AddHandler( PointerMovedEvent,
            ( _, args ) =>
        {
            if ( pointer != args.Pointer || anchor is null )
                return;
            pointerPosition = args.GetPosition( scroll );
            movedAcross |= Extend( pointerPosition, false );
            args.Handled |= movedAcross;
        },
            RoutingStrategies.Tunnel,
            true );
        scroll.AddHandler( PointerReleasedEvent,
            ( _, args ) =>
        {
            if ( pointer != args.Pointer )
                return;
            timer.Stop();
            if ( movedAcross )
            {
                Extend( args.GetPosition( scroll ), true );
                args.Pointer.Capture( null );
                args.Handled = true;
            }
            pointer = null;
            anchor = null;
        },
            RoutingStrategies.Tunnel,
            true );
        scroll.AddHandler( KeyDownEvent,
            async ( _, args ) =>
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
                var command = args.Key switch
                {
                    Key.C => "copy",
                    Key.X => "cut",
                    _ => null
                };
                if ( command is not null && AcrossDesignBlocks( range ) )
                {
                    args.Handled = true;
                    await ExecuteAsync( command );
                }
            }
            else if ( args.Key == Key.Enter && args.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift )
            {
                args.Handled = true;
                var soft = args.KeyModifiers == KeyModifiers.Shift;
                await EditDesignRangeAsync( ( source, start, end, token ) => SourceParagraphKeys.Break( source, start, end, soft, token ) );
            }
            else if ( args.KeyModifiers == KeyModifiers.None && args.Key is Key.Back or Key.Delete )
            {
                args.Handled = true;
                await ReplaceDesignRangeAsync( "" );
            }
        },
            RoutingStrategies.Tunnel );
        scroll.AddHandler( TextInputEvent,
            async ( _, args ) =>
        {
            if ( CurrentDesignRange is null || args.Text is not { Length: > 0 } value || value.Any( char.IsControl ) )
                return;
            args.Handled = true;
            await ReplaceDesignRangeAsync( value );
        },
            RoutingStrategies.Tunnel );

        bool Extend( Point point, bool focus )
        {
            if ( anchor is not { } start || DesignRangeHit( scroll, side, point ) is not { } end )
                return false;
            if ( start.Path != end.Path )
            {
                GlobalStatus.Text = UiText.DesignRangeResourceBoundary;
                return false;
            }
            if ( !movedAcross && start.BlockIndex == end.BlockIndex ||
                Session.FindBuffer( side, start.Path ) is not { } buffer )
                return false;
            movedAcross = true;
            SetDesignRange( buffer, new( start, end ), focus );
            return true;
        }
    }

    private DocumentLocation? DesignRangeHit( ScrollViewer scroll, BookSide side, Point point )
    {
        var clamped = new Point( Math.Clamp( point.X, 0, Math.Max( 0, scroll.Bounds.Width - 1 ) ),
            Math.Clamp( point.Y, 0, Math.Max( 0, scroll.Bounds.Height - 1 ) ) );
        if ( scroll.InputHitTest( clamped ) is not Visual target )
            return null;
        foreach ( var visual in target.GetSelfAndVisualAncestors().TakeWhile( item => !ReferenceEquals( item, scroll ) ) )
        {
            if ( visual is SelectableTextBlock { Tag: DocumentLocation location } display &&
                scroll.TranslatePoint( clamped, display ) is { } relative )
            {
                return location with
                {
                    TextOffset = DesignTextSelection.TextOffsetAt( display, relative ),
                    SourceOffset = null
                };
            }
            if ( visual is EditableDesignParagraph { Tag: DocumentLocation editing } paragraph &&
                paragraph.Editor.IsVisible && paragraph.Editor.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter &&
                scroll.TranslatePoint( clamped, presenter ) is { } editPoint && Session.FindBuffer( side, editing.Path ) is { } buffer )
            {
                var model = SourceLocationModel( buffer );
                if ( editing.BlockIndex is { } index && index < model.Blocks.Count )
                {
                    var position = model.EditingPosition( model.Blocks[ index ], presenter.TextLayout.HitTestPoint( editPoint ).TextPosition );
                    return editing with
                    {
                        TextOffset = position.TextOffset,
                        SourceOffset = position.SourceOffset
                    };
                }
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
                var restoring = _restoringLocations;
                _restoringLocations = true;
                try
                {
                    display.Focus();
                }
                finally
                {
                    _restoringLocations = restoring;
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
            if ( !buffer.ReadOnly && buffer.Error is null )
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
