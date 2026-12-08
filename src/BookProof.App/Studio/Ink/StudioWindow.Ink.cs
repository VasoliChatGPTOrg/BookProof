using System.Runtime.CompilerServices;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>What the pointer does on Design text while ink is on: draw with a brush, or erase whole strokes.</summary>
    internal enum InkMode
    {
        Pen, Pencil, Marker, Eraser
    }

    /// <summary>The brush of a drawing mode: its tool, color and width at normal zoom.</summary>
    private sealed record InkBrush( InkTool Tool, string Color, double Width );

    /// <summary>The Design block a control shows, so ink drawn on the control is anchored to that block.</summary>
    private sealed record InkTarget( RenderedDesignDocument Document, int Index, double Zoom );

    /// <summary>How near a stroke the eraser must be, in pixels, beyond half the stroke's width.</summary>
    private const double InkEraserTolerance = 6;

    private static readonly ( InkMode Mode, string Command )[] InkCommands = [ ( InkMode.Pen, "ink-pen" ), ( InkMode.Pencil, "ink-pencil" ), ( InkMode.Marker, "ink-marker" ), ( InkMode.Eraser, "ink-eraser" ) ];

    private static readonly Dictionary<InkMode, InkBrush> InkBrushes = new()
    {
        [ InkMode.Pen ] = new( InkTool.Pen, "#1A73E8", 2 ),
        [ InkMode.Pencil ] = new( InkTool.Pencil, "#444444", 1.5 ),
        [ InkMode.Marker ] = new( InkTool.Marker, "#FFD54F", 14 )
    };

    private readonly ConditionalWeakTable<DesignTextBlock, InkTarget> _inkTargets = [];
    private readonly ConditionalWeakTable<RenderedDesignDocument, ILookup<int, InkStroke>> _inkByBlock = [];
    private ( DesignTextBlock Block, List<InkPoint> Points )? _inkInProgress;

    /// <summary>The active ink mode; null while the pointer selects text as usual.</summary>
    internal InkMode? ActiveInkMode { get; private set; }

    private void RegisterInkCommands()
    {
        foreach ( var ( mode, command ) in InkCommands )
        {
            _commandRouter.Register( command, () => ToggleInkMode( mode ), DesignViewUnavailable );
        }
    }

    /// <summary>The ink tools as a row of icon buttons for the Annotations panel; the active tool is shown pressed.</summary>
    private StackPanel InkToolControls()
    {
        var tools = ContentCommandControls( InkCommands.Select( entry => entry.Command ) );
        ShowActiveInkTool();
        return tools;
    }

    private void ShowActiveInkTool()
    {
        foreach ( var ( candidate, command ) in InkCommands )
        {
            foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
            {
                control.Classes.Set( StudioClasses.PanelShown, ActiveInkMode == candidate );
            }
        }
    }

    /// <summary>Turns a mode on, or off when it is already on; while a mode is on the pointer draws or erases and selects nothing.</summary>
    private Task ToggleInkMode( InkMode mode )
    {
        ActiveInkMode = ActiveInkMode == mode ? null : mode;
        _inkInProgress = null;
        foreach ( var ( block, _ ) in _inkTargets )
        {
            block.TakesInk = ActiveInkMode is not null;
        }

        ShowActiveInkTool();
        GlobalStatus.Text = ActiveInkMode switch
        {
            null => UiText.InkModeOff,
            InkMode.Eraser => UiText.InkEraserOn,
            _ => UiText.InkDrawingOn
        };
        return Task.CompletedTask;
    }

    /// <summary>The strokes of a rendered document by the source start of the block each is anchored to; orphans are left out.</summary>
    private ILookup<int, InkStroke> InkOf( RenderedDesignDocument document ) => _inkByBlock.GetValue( document,
        rendered =>
    {
        var buffer = rendered.Buffer;
        var strokes = ReadingInk.In( State.Ink, buffer.Side, buffer.Path, Session.BookFor( buffer.Side )?.Name ).ToArray();
        var source = strokes.Length == 0 ? null : rendered.Model.Source;
        return strokes
            .Select( stroke => ( Stroke: stroke, Place: ReadingInk.Resolve( stroke, source ) ) )
            .Where( entry => entry.Place.State != BookmarkState.Missing )
            .ToLookup( entry => entry.Place.Offset, entry => entry.Stroke );
    } );

    private InkStroke[] InkOn( InkTarget target ) => target.Document.Model.BlockSourceRange( target.Index ) is { } range ? [ .. InkOf( target.Document )[ range.Start ] ] : [];

    /// <summary>Gives a Design block the strokes anchored to it and takes pointer input for it while an ink mode is on.</summary>
    private void AttachInk( RenderedDesignDocument document, int index, SelectableTextBlock display, double zoom )
    {
        if ( display is not DesignTextBlock block )
            return;
        var target = new InkTarget( document, index, zoom );
        _inkTargets.AddOrUpdate( block, target );
        block.TakesInk = ActiveInkMode is not null;
        ShowInkOn( block, target );
        block.AddHandler( PointerPressedEvent, ( _, e ) => BeginInk( block, e ), RoutingStrategies.Tunnel, true );
        block.AddHandler( PointerMovedEvent, ( _, e ) => ContinueInk( block, e ), RoutingStrategies.Tunnel, true );
        block.AddHandler( PointerReleasedEvent, ( _, e ) => EndInk( block, e ), RoutingStrategies.Tunnel, true );
        block.PointerCaptureLost += ( _, _ ) => CancelInk( block );
    }

    private void ShowInkOn( DesignTextBlock block, InkTarget target, InkMark? drawing = null )
    {
        var marks = InkOn( target ).Select( stroke => new InkMark( stroke.Points, stroke.Tool, new SolidColorBrush( Color.Parse( stroke.Color ) ), stroke.Width * target.Zoom ) );
        block.Strokes = [ .. drawing is { } mark ? marks.Append( mark ) : marks ];
    }

    /// <summary>Redraws the ink of every open Design block after the strokes changed.</summary>
    private void ShowInk()
    {
        _inkByBlock.Clear();
        foreach ( var ( block, target ) in _inkTargets.Where( entry => entry.Value.Document.IsOpen ) )
        {
            ShowInkOn( block, target );
        }
    }

    private static InkPoint InkPointAt( DesignTextBlock block, PointerEventArgs e )
    {
        var position = e.GetPosition( block );
        var pressure = e.Pointer.Type == PointerType.Mouse ? InkPoint.FullPressure : e.GetCurrentPoint( block ).Properties.Pressure;
        return new( position.X / Math.Max( 1, block.Bounds.Width ), position.Y / Math.Max( 1, block.Bounds.Height ), pressure );
    }

    private void BeginInk( DesignTextBlock block, PointerPressedEventArgs e )
    {
        if ( ActiveInkMode is not { } mode || !e.GetCurrentPoint( block ).Properties.IsLeftButtonPressed )
            return;
        e.Handled = true;
        if ( mode == InkMode.Eraser )
        {
            EraseInkAt( block, InkPointAt( block, e ) );
            return;
        }

        e.Pointer.Capture( block );
        _inkInProgress = ( block, [ InkPointAt( block, e ) ] );
    }

    private void ContinueInk( DesignTextBlock block, PointerEventArgs e )
    {
        if ( _inkInProgress is not { } stroke || !ReferenceEquals( stroke.Block, block ) || ActiveInkMode is not { } mode || !_inkTargets.TryGetValue( block, out var target ) )
            return;
        e.Handled = true;
        stroke.Points.Add( InkPointAt( block, e ) );
        var brush = InkBrushes[ mode ];
        ShowInkOn( block, target, new InkMark( [ .. stroke.Points ], brush.Tool, new SolidColorBrush( Color.Parse( brush.Color ) ), brush.Width * target.Zoom ) );
    }

    private void EndInk( DesignTextBlock block, PointerReleasedEventArgs e )
    {
        if ( _inkInProgress is not { } stroke || !ReferenceEquals( stroke.Block, block ) )
            return;
        e.Handled = true;
        _inkInProgress = null;
        e.Pointer.Capture( null );
        DrawInk( block, stroke.Points );
    }

    private void CancelInk( DesignTextBlock block )
    {
        if ( _inkInProgress is not { } stroke || !ReferenceEquals( stroke.Block, block ) )
            return;
        _inkInProgress = null;
        ShowInk();
    }

    /// <summary>
    /// Adds a stroke with the active brush to the block a control shows, as one Undo step. Nothing is added while no
    /// drawing mode is on or for a block that has no place in the source.
    /// </summary>
    internal bool DrawInk( DesignTextBlock block, IReadOnlyList<InkPoint> points )
    {
        if ( ActiveInkMode is not { } mode || !InkBrushes.TryGetValue( mode, out var brush ) || !_inkTargets.TryGetValue( block, out var target ) || !target.Document.IsOpen
            || target.Document.Model.BlockSourceRange( target.Index ) is not { } range )
        {
            ShowInk();
            return false;
        }

        var buffer = target.Document.Buffer;
        var stroke = ReadingInk.Create( brush.Tool,
            brush.Color,
            brush.Width,
            buffer.Side,
            buffer.Path,
            target.Document.Model.Source,
            range.Start,
            range.End,
            points,
            Session.BookFor( buffer.Side )?.Name );
        Session.ChangeInk( State.Ink, State.Ink.Add( stroke ) );
        ShowInk();
        GlobalStatus.Text = UiText.InkStrokeDrawn;
        return true;
    }

    /// <summary>Erases the stroke drawn last among those the eraser touches at a point of a block, as one Undo step.</summary>
    internal bool EraseInkAt( DesignTextBlock block, InkPoint at )
    {
        if ( !_inkTargets.TryGetValue( block, out var target ) || !target.Document.IsOpen
            || ReadingInk.Hit( InkOn( target ), at, block.Bounds.Width, block.Bounds.Height, InkEraserTolerance ) is not { } stroke )
        {
            GlobalStatus.Text = UiText.InkNothingToErase;
            return false;
        }

        Session.ChangeInk( State.Ink, ReadingInk.Erase( State.Ink, stroke.Id ) );
        ShowInk();
        GlobalStatus.Text = UiText.InkStrokeErased;
        return true;
    }
}
