using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Vipl.BookProof.Shell.Themes;
using Vipl.BookProof.UI.Controls;

namespace Vipl.BookProof.App;

/// <summary>
/// The application's main view on platforms with one native view. The workspace window fills it, and tool panels and modal
/// dialogs are stacked above, each inside the part of the view that the system leaves free.
/// </summary>
public sealed partial class SingleViewHost : Panel
{
    /// <summary>Space kept between an in-app dialog and the edge of the view.</summary>
    private const double DialogInset = 12;
    private static readonly Size UnmeasuredViewSize = new( 1024, 768 );
    private static SingleViewHost? _current;

    private static readonly IBrush Scrim = new SolidColorBrush( Colors.Black, 0.35 );

    private readonly Dictionary<Window, Panel> _layers = [];

    public SingleViewHost()
    {
        _current = this;
        AddHandler( PointerPressedEvent, NoticeTouch, RoutingStrategies.Tunnel, true );
        SizeChanged += ( _, _ ) => FitWindows();
    }

    internal static SingleViewHost Current => _current ?? throw new InvalidOperationException( "The single-view host has not been created." );

    /// <summary>
    /// The edges that system bars or a display cutout cover. The top level writes its safe area to this property of the view
    /// it shows (#651). Windows stay inside it; the workspace's colour and the scrim of a dialog reach the view's edges.
    /// </summary>
    [ StyledProperty( typeof( Decorator ) ) ]
    public partial Thickness Padding { get; set; }

    /// <summary>The space windows can use: the view without the edges that the system covers.</summary>
    internal Size ViewSize => FullSize.Deflate( Padding );

    /// <summary>The whole view's size, its top level's before the view is laid out, or a tablet-sized assumption until either is measured.</summary>
    private Size FullSize => Bounds is { Width: > 0, Height: > 0 } ? Bounds.Size
        : TopLevel.GetTopLevel( this )?.ClientSize is { Width: > 0, Height: > 0 } client ? client : UnmeasuredViewSize;

    /// <summary>
    /// Whether the view takes touch input: Android and iOS from the start, the browser from the first touch. Issue #573:
    /// touch screens get the touch layout of the shared workspace.
    /// </summary>
    internal bool TouchInput
    {
        get;
        set
        {
            field = value;
            UpdateFormFactor();
        }
    } = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    /// <summary>The layout the view's size and input currently call for.</summary>
    internal WorkspaceFormFactor FormFactor { get; private set; }

    /// <summary>The workspace window that currently fills the view.</summary>
    public Window? Workspace { get; private set; }

    /// <summary>The smallest size at which the form factor lays the workspace out. The window itself takes less height above the on-screen keyboard.</summary>
    private Size _smallestWorkspace;

    /// <summary>
    /// Places a new window in the view before it is shown, so that it resolves application resources and its content is
    /// styled while its constructor builds it; the window's own styling follows when it is shown. A window that is never
    /// shown leaves when it is closed.
    /// </summary>
    internal void Adopt( Window window )
    {
        var layer = new Panel
        {
            IsVisible = false,
            Children =
            {
                new LayoutTransformControl
                {
                    Child = window
                }
            }
        };
        _layers[ window ] = layer;
        Children.Add( layer );
        window.Classes.Set( StudioClasses.Touch, FormFactor != WorkspaceFormFactor.Desktop );
    }

    internal void Add( Window window )
    {
        var layer = _layers[ window ];
        if ( window.Owner is null )
        {
            ShowWorkspace( window, layer );
            ApplyFormFactor( window );
        }
        else
        {
            // The scrim keeps pointer input away from the workspace while a modal dialog is open.
            layer.Background = window.IsModal ? Scrim : null;
            BringToFront( window );
        }
        layer.IsVisible = true;
        FitWindows();
        window.Focus();
    }

    internal void Remove( Window window )
    {
        if ( ReferenceEquals( window, Workspace ) )
        {
            Workspace = null;
        }
        if ( _layers.Remove( window, out var layer ) )
        {
            Children.Remove( layer );
            FitWindows();
        }
    }

    internal void BringToFront( Window window )
    {
        if ( _layers.TryGetValue( window, out var layer ) && !ReferenceEquals( Children[ ^ 1 ], layer ) )
        {
            Children.Remove( layer );
            Children.Add( layer );
        }
    }

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == PaddingProperty )
        {
            FitWindows();
        }
    }

    private void FitWindows()
    {
        UpdateFormFactor();
        foreach ( var ( window, layer ) in _layers.Where( entry => entry.Value.IsVisible ).ToArray() )
        {
            Fit( window, layer );
        }
    }

    /// <summary>
    /// Chooses the form factor for the view's current size and input and, when it changes, gives the view that form
    /// factor's layout metrics and lays the workspace out for it. Dialogs share the view's metrics. The size is the whole
    /// view's, because system bars that move when a device turns do not make a tablet a phone.
    /// </summary>
    internal void UpdateFormFactor()
    {
        var formFactor = WorkspaceFormFactors.Classify( FullSize, TouchInput );
        if ( formFactor == FormFactor )
            return;
        FormFactor = formFactor;
        WorkspaceFormFactors.Apply( Resources, formFactor );
        foreach ( var window in _layers.Keys )
        {
            window.Classes.Set( StudioClasses.Touch, formFactor != WorkspaceFormFactor.Desktop );
        }

        if ( Workspace is { } workspace )
        {
            ApplyFormFactor( workspace );
            Fit( workspace, _layers[ workspace ] );
        }
    }

    private void ApplyFormFactor( Window workspace )
    {
        ( workspace as StudioWindow )?.ApplyFormFactor( FormFactor );
        _smallestWorkspace = new( workspace.MinWidth, workspace.MinHeight );
    }

    private void NoticeTouch( object? sender, PointerPressedEventArgs e )
    {
        if ( e.Pointer.Type == PointerType.Touch && !TouchInput )
        {
            TouchInput = true;
        }
    }

    private void ShowWorkspace( Window window, Panel layer )
    {
        if ( Workspace is { } previous && _layers.TryGetValue( previous, out var replaced ) )
        {
            replaced.IsVisible = false;
        }
        Workspace = window;
        layer[ !BackgroundProperty ] = window[ !TemplatedControl.BackgroundProperty ];
        Children.Remove( layer );
        Children.Insert( 0, layer );
    }

    /// <summary>
    /// Sizes a window for the free part of the view. The workspace fills it and a dialog stays inside it; a window whose
    /// minimum size exceeds it is laid out at that minimum and scaled down, so a phone shows the whole surface instead of
    /// cutting it off. The on-screen keyboard takes height from the workspace and leaves its scale, so that the text does not
    /// change its size under the typing.
    /// </summary>
    private void Fit( Window window, Panel layer )
    {
        var workspace = ReferenceEquals( window, Workspace );
        var inset = workspace ? 0 : DialogInset * 2;
        var covered = CoveredEdges( layer );
        var available = Available( covered );
        var ( space, smallest ) = workspace ? ( Available( Padding ), _smallestWorkspace ) : ( available, new( window.MinWidth, window.MinHeight ) );
        var scale = Math.Min( 1, Math.Min( Ratio( space.Width, smallest.Width ), Ratio( space.Height, smallest.Height ) ) );
        var transform = ( LayoutTransformControl ) layer.Children[ 0 ];
        transform.Margin = covered;
        transform.LayoutTransform = scale < 1 ? new ScaleTransform( scale, scale ) : null;
        transform.HorizontalAlignment = workspace ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        transform.VerticalAlignment = workspace ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        if ( workspace )
        {
            var height = available.Height / scale;
            window.MinHeight = Math.Min( smallest.Height, height );
            ( window as StudioWindow )?.MakeRoomForTyping( covered != Padding && height < StudioLayout.Number( "Workspace.FoldBelow", window ) );
            window.Width = available.Width / scale;
            window.Height = height;
        }
        else
        {
            window.MaxWidth = available.Width / scale;
            window.MaxHeight = available.Height / scale;
        }

        return;

        Size Available( Thickness edges )
        {
            var free = FullSize.Deflate( edges );
            return new( Math.Max( 1, free.Width - inset ), Math.Max( 1, free.Height - inset ) );
        }

        static double Ratio( double space, double minimum ) => minimum > 0 && double.IsFinite( minimum ) ? space / minimum : 1;
    }
}
