using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace Vipl.BookProof.App;

/// <summary>
/// The window type of platforms with one native view. The application's windows and dialogs derive from it here instead of
/// from a native window: the first shown window fills the view, later ones are in-app panels and modal dialogs of
/// <see cref="SingleViewHost"/>. Setters of native chrome hints ignore their values; the window state and position keep
/// theirs and have no effect.
/// </summary>
public class Window : ContentControl
{
    private static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<Window, string?>( nameof( Title ) );

    /// <summary>The colours are those of the native window's theme and yield to the shared styles in the same way.</summary>
    private static readonly ControlTheme Surface = new( typeof( Window ) )
    {
        Setters =
        {
            new Setter( BackgroundProperty, new DynamicResourceExtension( "SystemControlBackgroundAltHighBrush" ) ),
            new Setter( ForegroundProperty, new DynamicResourceExtension( "SystemControlForegroundBaseHighBrush" ) ),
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

    /// <summary>What had the focus before this window opened. The system gives it back when a native window closes.</summary>
    private IInputElement? _focusedBefore;

    private readonly SuppressionScope _closing = new();
    private bool _stylingDeferred;

    public Window()
    {
        // The window joins the view before its derived constructor runs. Its own styling waits until it is shown, because
        // Avalonia refuses a new Name once an element is styled and dialogs name themselves in their constructors (#572:
        // replacing a scan with unsaved changes asks through such a dialog). Its content is styled as it is added.
        BeginInit();
        _stylingDeferred = true;
        Theme = Surface;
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
    protected WindowState WindowState { get; set; }
    public PixelPoint Position { get; set; }

    public SizeToContent SizeToContent
    {
        set => _ = value;
    }

    public bool CanResize
    {
        set => _ = value;
    }

    public bool ShowInTaskbar
    {
        set => _ = value;
    }

    public WindowStartupLocation WindowStartupLocation
    {
        set => _ = value;
    }

    public WindowDecorations WindowDecorations
    {
        set => _ = value;
    }

    public bool ExtendClientAreaToDecorationsHint
    {
        set => _ = value;
    }

    public double ExtendClientAreaTitleBarHeightHint
    {
        set => _ = value;
    }

    /// <summary>The window's own size once it is laid out; before that, the size of the view it will fill.</summary>
    public Size ClientSize => Bounds is { Width: > 0, Height: > 0 } ? Bounds.Size : SingleViewHost.Current.ViewSize;

    public double RenderScaling => TopLevel.GetTopLevel( this )?.RenderScaling ?? 1;

    public SingleViewScreens Screens => new( this );

    protected IClipboard? Clipboard => TopLevel.GetTopLevel( this )?.Clipboard;

    protected IStorageProvider StorageProvider => TopLevel.GetTopLevel( this )?.StorageProvider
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
        if ( _closing.Suppressed )
            return;
        if ( !IsOpen )
        {
            SingleViewHost.Current.Remove( this );
            return;
        }
        using ( _closing.Enter() )
        {
            var arguments = new WindowClosingEventArgs();
            Closing?.Invoke( this, arguments );
            if ( arguments.Cancel )
                return;
        }

        _result = result;
        IsOpen = false;
        var focused = IsKeyboardFocusWithin;
        SingleViewHost.Current.Remove( this );
        if ( focused && _focusedBefore?.Focus() != true )
        {
            Owner?.Focus();
        }
        _focusedBefore = null;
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
        if ( _stylingDeferred )
        {
            _stylingDeferred = false;
            EndInit();
        }

        Owner = owner;
        IsModal = modal;
        IsOpen = true;
        _focusedBefore = TopLevel.GetTopLevel( this )?.FocusManager?.GetFocusedElement();
        SingleViewHost.Current.Add( this );
        Opened?.Invoke( this, EventArgs.Empty );
        Activated?.Invoke( this, EventArgs.Empty );
    }
}

/// <summary>A cancelable close request, as the native window raises it.</summary>
public sealed class WindowClosingEventArgs : EventArgs
{
    public bool Cancel { get; set; }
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
