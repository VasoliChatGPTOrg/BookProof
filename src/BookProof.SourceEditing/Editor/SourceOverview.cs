using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>A bounded, view-only source line map. It never writes or normalizes document text.</summary>
public sealed partial class SourceOverview : Control, IDisposable
{
    private const double OverviewWidth = 16;
    private const double PixelsPerLine = 3;
    private const double MinimumHeight = 60;
    private const double MaximumHeight = 320;
    private const double PixelsPerSample = 2;
    private const int MaximumSamples = 512;
    private const int PageLines = 20;

    [ StyledProperty ]
    public partial IBrush? Surface { get; set; }

    [ StyledProperty ]
    public partial IBrush? Density { get; set; }

    [ StyledProperty ]
    public partial IBrush? Accent { get; set; }

    [ StyledProperty ]
    public partial IBrush? Error { get; set; }

    private readonly TextEditor _editor;
    private readonly SourceBuffer _buffer;
    private readonly Action<int> _navigate;
    private bool _disposed;

    public int SamplesDrawn { get; private set; }

    public SourceOverview( TextEditor editor, SourceBuffer buffer, Action<int> navigate )
    {
        _editor = editor;
        _buffer = buffer;
        _navigate = navigate;
        Focusable = true;
        ClipToBounds = true;
        VerticalAlignment = VerticalAlignment.Top;
        Cursor = new Cursor( StandardCursorType.Hand );
        Tag = new DocumentLocation( buffer.Side, buffer.Path );
        editor.TextChanged += Refresh;
        editor.TextArea.Caret.PositionChanged += Refresh;
        buffer.Changed += Refresh;
        UpdateDescription();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer( this );

    private void Refresh( object? sender, EventArgs args )
    {
        if ( !Dispatcher.UIThread.CheckAccess() )
        {
            Dispatcher.UIThread.Post( () => Refresh( sender, args ) );
            return;
        }
        if ( _disposed )
            return;
        UpdateDescription();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void UpdateDescription()
    {
        var text = ControlsText.Format( SourceEditingText.SourceOverviewDescription, _buffer.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, _buffer.Path, _editor.Document.LineCount, _editor.TextArea.Caret.Line )
            + ( _buffer.Diagnostic is { } error ? ControlsText.Format( SourceEditingText.SyntaxErrorAtLineSuffix, error.Line ) : "" )
            + ( _buffer.ReadOnly ? SourceEditingText.ReadOnlyLowercaseSuffix : "" );
        AutomationProperties.SetName( this, text );
        AutomationProperties.SetHelpText( this, SourceEditingText.ClickToSelectASourceLineUpDownPage );
        ToolTip.SetTip( this, text );
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        var height = Math.Clamp( _editor.Document.LineCount * PixelsPerLine, MinimumHeight, MaximumHeight );
        return new( OverviewWidth, double.IsFinite( availableSize.Height ) ? Math.Min( height, availableSize.Height ) : height );
    }

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == SurfaceProperty || change.Property == DensityProperty || change.Property == AccentProperty || change.Property == ErrorProperty || change.Property == IsFocusedProperty )
        {
            InvalidateVisual();
        }
    }

    public override void Render( DrawingContext context )
    {
        if ( _disposed )
            return;
        var height = Bounds.Height;
        var width = Bounds.Width;
        if ( height <= 0 || width <= 0 )
            return;
        context.DrawRectangle( Surface, null, new Rect( Bounds.Size ) );
        var count = _editor.Document.LineCount;
        var samples = Math.Min( count, Math.Min( MaximumSamples, Math.Max( 1, ( int ) ( height / PixelsPerSample ) ) ) );
        SamplesDrawn = samples;
        for ( var sample = 0; sample < samples; sample ++ )
        {
            var line = 1 + ( int ) Math.Round( sample * ( count - 1d ) / Math.Max( 1, samples - 1 ) );
            var length = _editor.Document.GetLineByNumber( line ).Length;
            if ( length == 0 )
                continue;
            context.DrawRectangle( Density,
                null,
                new Rect( 2, ( line - .5 ) * height / count, Math.Max( 1, ( width - 4 ) * Math.Min( 1, length / 100d ) ), 1 ) );
        }
        var caret = ( _editor.TextArea.Caret.Line - .5 ) * height / count;
        context.DrawRectangle( null,
            Accent is null ? null : new Pen( Accent, 1.5 ),
            new Rect( 1, Math.Clamp( caret - 2, 0, Math.Max( 0, height - 4 ) ), Math.Max( 0, width - 2 ), 4 ) );
        if ( _buffer.Diagnostic is { } diagnostic && Error is not null )
        {
            var y = Math.Clamp( ( diagnostic.Line - .5 ) * height / count, 3, Math.Max( 3, height - 3 ) );
            var pen = new Pen( Error, 2 );
            context.DrawLine( pen, new Point( width - 6, y - 2 ), new Point( width - 2, y + 2 ) );
            context.DrawLine( pen, new Point( width - 6, y + 2 ), new Point( width - 2, y - 2 ) );
        }
        if ( IsFocused && Accent is not null )
        {
            context.DrawRectangle( null, new Pen( Accent, 2 ), new Rect( 1, 1, Math.Max( 0, width - 2 ), Math.Max( 0, height - 2 ) ) );
        }
    }

    protected override void OnPointerPressed( PointerPressedEventArgs e )
    {
        base.OnPointerPressed( e );
        if ( !IsEffectivelyEnabled || !e.GetCurrentPoint( this ).Properties.IsLeftButtonPressed || _disposed )
            return;
        var line = 1 + ( int ) Math.Round( Math.Clamp( e.GetPosition( this ).Y / Math.Max( 1, Bounds.Height ), 0, 1 ) * ( _editor.Document.LineCount - 1 ) );
        e.Handled = true;
        _navigate( line );
    }

    protected override void OnKeyDown( KeyEventArgs e )
    {
        base.OnKeyDown( e );
        if ( _disposed || !IsEffectivelyEnabled || e.KeyModifiers != KeyModifiers.None || e.Key is not ( Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End ) )
            return;
        var current = _editor.TextArea.Caret.Line;
        var count = _editor.Document.LineCount;
        var line = e.Key switch
        {
            Key.Up => current - 1,
            Key.Down => current + 1,
            Key.PageUp => current - PageLines,
            Key.PageDown => current + PageLines,
            Key.Home => 1,
            Key.End => count,
            _ => 0
        };
        e.Handled = true;
        _navigate( Math.Clamp( line, 1, count ) );
    }

    public void Dispose()
    {
        _disposed = true;
        _editor.TextChanged -= Refresh;
        _editor.TextArea.Caret.PositionChanged -= Refresh;
        _buffer.Changed -= Refresh;
    }
}
