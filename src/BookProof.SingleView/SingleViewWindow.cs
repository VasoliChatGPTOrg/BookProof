using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace Vipl.BookProof.App;

/// <summary>
/// The window type of platforms with one native view. The application's windows and dialogs derive from it here instead of
/// from a native window: the first shown window fills the view, later ones are in-app panels and modal dialogs of
/// <see cref="SingleViewHost"/>. Members that describe native chrome keep their values and have no effect.
/// </summary>
public class Window : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<Window, string?>( nameof( Title ) );

    private static readonly ControlTheme Surface = new( typeof( Window ) )
    {
        Setters =
        {
            new Setter( TemplateProperty,
                new FuncControlTemplate<Window>( ( _, _ ) => new Border
            {
                [ !Border.BackgroundProperty ] = new Avalonia.Data.TemplateBinding( BackgroundProperty ),
                Child = new VisualLayerManager
                {
                    Child = new ContentPresenter
                    {
                        Name = "PART_ContentPresenter",
                        [ !ContentPresenter.ContentProperty ] = new Avalonia.Data.TemplateBinding( ContentProperty ),
                        [ !ContentPresenter.PaddingProperty ] = new Avalonia.Data.TemplateBinding( PaddingProperty )
                    }
                }
            } ) )
        }
    };

    private TaskCompletionSource<object?>? _dialog;
    private object? _result;
    private bool _closing;

    public Window()
    {
        Theme = Surface;
        this[ !BackgroundProperty ] = this.GetResourceObservable( "SystemControlBackgroundAltHighBrush" ).ToBinding();
        this[ !ForegroundProperty ] = this.GetResourceObservable( "SystemControlForegroundBaseHighBrush" ).ToBinding();
        Focusable = true;
        SingleViewHost.Current.Adopt( this );
    }

    /// <summary>Theme styles that select a window by class keep applying.</summary>
    protected override Type StyleKeyOverride => typeof( Avalonia.Controls.Window );

    public string? Title
    {
        get => GetValue( TitleProperty );
        set => SetValue( TitleProperty, value );
    }

    public Window? Owner { get; private set; }
    public bool IsModal { get; private set; }
    public bool IsOpen { get; private set; }
    public SizeToContent SizeToContent { get; set; }
    public bool CanResize { get; set; } = true;
    public bool ShowInTaskbar { get; set; } = true;
    public bool Topmost { get; set; }
    public WindowStartupLocation WindowStartupLocation { get; set; }
    public WindowState WindowState { get; set; }
    public WindowDecorations WindowDecorations { get; set; }
    public bool ExtendClientAreaToDecorationsHint { get; set; }
    public double ExtendClientAreaTitleBarHeightHint { get; set; }
    public PixelPoint Position { get; set; }

    /// <summary>The window's own size once it is laid out; before that, the size of the view it will fill.</summary>
    public Size ClientSize => Bounds is { Width: > 0, Height: > 0 } ? Bounds.Size : SingleViewHost.Current.ViewSize;

    public double RenderScaling => TopLevel.GetTopLevel( this )?.RenderScaling ?? 1;

    public SingleViewScreens Screens => new( this );

    public IClipboard? Clipboard => TopLevel.GetTopLevel( this )?.Clipboard;

    public IStorageProvider StorageProvider => TopLevel.GetTopLevel( this )?.StorageProvider
        ?? throw new InvalidOperationException( "The window is not attached to a view with file access." );

    public event EventHandler? Opened;

    public event EventHandler? Closed;

    public event EventHandler? Activated;

    public event EventHandler? Deactivated;

    public event EventHandler<WindowClosingEventArgs>? Closing;

    /// <summary>Shows the workspace window in the view; a later workspace window replaces it.</summary>
    public void Show() => Open( null, modal: false );

    /// <summary>Shows a tool window as an in-app panel above its owner.</summary>
    public void Show( Window owner ) => Open( owner, modal: false );

    public Task ShowDialog( Window owner ) => ShowDialog<object?>( owner );

    public async Task<TResult> ShowDialog<TResult>( Window owner )
    {
        _dialog = new( TaskCreationOptions.RunContinuationsAsynchronously );
        Open( owner, modal: true );
        return await _dialog.Task is TResult result ? result : default!;
    }

    public void Close() => Close( null );

    public void Close( object? result )
    {
        if ( _closing )
            return;
        if ( !IsOpen )
        {
            SingleViewHost.Current.Remove( this );
            return;
        }
        _closing = true;
        try
        {
            var arguments = new WindowClosingEventArgs();
            Closing?.Invoke( this, arguments );
            if ( arguments.Cancel )
                return;
        }
        finally
        {
            _closing = false;
        }

        _result = result;
        IsOpen = false;
        SingleViewHost.Current.Remove( this );
        Deactivated?.Invoke( this, EventArgs.Empty );
        Closed?.Invoke( this, EventArgs.Empty );
        _dialog?.TrySetResult( _result );
        _dialog = null;
    }

    public void Activate()
    {
        if ( !IsOpen )
            return;
        SingleViewHost.Current.BringToFront( this );
        Focus();
        Activated?.Invoke( this, EventArgs.Empty );
    }

    private void Open( Window? owner, bool modal )
    {
        if ( IsOpen )
        {
            Activate();
            return;
        }
        Owner = owner;
        IsModal = modal;
        IsOpen = true;
        SingleViewHost.Current.Add( this );
        Opened?.Invoke( this, EventArgs.Empty );
        Activated?.Invoke( this, EventArgs.Empty );
    }
}

/// <summary>A cancelable close request, as the native window raises it.</summary>
public sealed class WindowClosingEventArgs : EventArgs
{
    public bool Cancel { get; set; }

    public bool IsProgrammatic => true;
}

/// <summary>The one view stands in for the screen that floating tool panels must stay within.</summary>
public sealed class SingleViewScreens( Window window )
{
    public IReadOnlyList<SingleViewScreen> All
    {
        get
        {
            var size = SingleViewHost.Current.ViewSize;
            var scaling = window.RenderScaling;
            return [ new( new PixelRect( 0, 0, ( int ) ( size.Width * scaling ), ( int ) ( size.Height * scaling ) ), scaling ) ];
        }
    }
}

public sealed record SingleViewScreen( PixelRect WorkingArea, double Scaling );
