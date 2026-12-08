using Avalonia.Layout;


namespace Vipl.BookProof.App;

/// <summary>
/// The application's main view on platforms with one native view. It shows the workspace window edge to edge and stacks
/// tool panels and modal dialogs above it, each within the view's bounds.
/// </summary>
public sealed class SingleViewHost : Panel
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
        SizeChanged += ( _, _ ) =>
        {
            foreach ( var ( window, layer ) in _layers.Where( entry => entry.Value.IsVisible ).ToArray() )
            {
                Fit( window, layer );
            }
        };
    }

    internal static SingleViewHost Current => _current ?? throw new InvalidOperationException( "The single-view host has not been created." );

    /// <summary>The view's size, or a tablet-sized assumption until the platform has measured it.</summary>
    internal Size ViewSize => Bounds is { Width: > 0, Height: > 0 } ? Bounds.Size : UnmeasuredViewSize;

    /// <summary>The workspace window that currently fills the view.</summary>
    public Window? Workspace { get; private set; }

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
    }

    internal void Add( Window window )
    {
        var layer = _layers[ window ];
        if ( window.Owner is null )
        {
            ShowWorkspace( window, layer );
        }
        else
        {
            // The scrim keeps pointer input away from the workspace while a modal dialog is open.
            layer.Background = window.IsModal ? Scrim : null;
            BringToFront( window );
        }
        Fit( window, layer );
        layer.IsVisible = true;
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

    private void ShowWorkspace( Window window, Panel layer )
    {
        if ( Workspace is { } previous && _layers.TryGetValue( previous, out var replaced ) )
        {
            replaced.IsVisible = false;
        }
        Workspace = window;
        Children.Remove( layer );
        Children.Insert( 0, layer );
    }

    /// <summary>
    /// Sizes a window for the view. The workspace fills it and a dialog stays inside it; a window whose minimum size exceeds
    /// the view is laid out at that minimum and scaled down, so a phone shows the whole surface instead of cutting it off.
    /// </summary>
    private void Fit( Window window, Panel layer )
    {
        var workspace = ReferenceEquals( window, Workspace );
        var inset = workspace ? 0 : DialogInset * 2;
        var available = new Size( Math.Max( 1, ViewSize.Width - inset ), Math.Max( 1, ViewSize.Height - inset ) );
        var scale = Math.Min( 1, Math.Min( Ratio( available.Width, window.MinWidth ), Ratio( available.Height, window.MinHeight ) ) );
        var transform = ( LayoutTransformControl ) layer.Children[ 0 ];
        transform.LayoutTransform = scale < 1 ? new ScaleTransform( scale, scale ) : null;
        transform.HorizontalAlignment = workspace ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        transform.VerticalAlignment = workspace ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        if ( workspace )
        {
            window.Width = available.Width / scale;
            window.Height = available.Height / scale;
        }
        else
        {
            window.MaxWidth = available.Width / scale;
            window.MaxHeight = available.Height / scale;
        }

        static double Ratio( double space, double minimum ) => minimum > 0 && double.IsFinite( minimum ) ? space / minimum : 1;
    }
}
