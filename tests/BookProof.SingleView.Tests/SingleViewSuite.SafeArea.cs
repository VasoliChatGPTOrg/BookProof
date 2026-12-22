using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Vipl.BookProof.App;
using Vipl.BookProof.Shell.Themes;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>Checks a phone, its rotation and a small tablet whose bars are reserved at the edges of the view (#651).</summary>
    internal void SafeArea()
    {
        TouchTest( 390,
            844,
            true,
            ( view, host, studio ) =>
    {
        // The headless platform has no insets manager, so the check writes the property as the top level does on a phone.
        Assert.True( TopLevel.GetAutoSafeAreaPadding( host ), "The top level would not report its safe area to the view" );
        IDisposable? reserved = null;

        // An iPhone in portrait: the status bar with its camera cutout above, the home indicator below.
        Reserve( new( 0, 59, 0, 34 ) );
        CheckInside( studio, new( 0, 59, 390, 751 ) );
        Assert.True( ReferenceEquals( Layer( studio ).Background, studio.Background ), "The workspace's colour ends at the status bar" );
        report?.Add( view, "single-view-phone-safe-area", "single-view", "light" );

        var ( dialog, _ ) = ShowFixture( studio, 2000 );
        Settle( view );
        CheckInside( dialog, new( 12, 71, 366, 727 ) );
        Assert.True( Layer( dialog ) is { Background: not null } scrim && scrim.Bounds.Size == view.ClientSize, "The scrim leaves a bright strip behind the status bar" );
        report?.Add( view, "single-view-phone-safe-area-dialog", "single-view", "light" );

        // Turned, the cutout is at the side: both windows follow without being opened again.
        Resize( 844, 390, new( 59, 0, 59, 21 ) );
        CheckInside( studio, new( 59, 0, 726, 369 ) );
        CheckInside( dialog, new( 71, 12, 702, 345 ) );
        dialog.Close();

        // The width of the smallest tablet is its shorter side here; the bars that reduce it do not make it a phone.
        Resize( 960, 600, new( 0, 24, 0, 48 ) );
        Assert.True( host.FormFactor == WorkspaceFormFactor.Tablet, "System bars turned a tablet into a " + host.FormFactor );
        CheckInside( studio, new( 0, 24, 960, 528 ) );

        Reserve( default );
        CheckInside( studio, new( 0, 0, 960, 600 ) );
        return;

        void Reserve( Thickness safeArea )
        {
            reserved?.Dispose();
            reserved = host.SetValue( TemplatedControl.PaddingProperty, safeArea, BindingPriority.Style );
            Settle( view );
        }

        void Resize( int width, int height, Thickness safeArea )
        {
            ( view.Width, view.Height ) = ( width, height );
            Reserve( safeArea );
            var idle = studio.WhenIdleAsync();
            Wait( () => idle );
            Settle( view );
        }

        Panel Layer( Vipl.BookProof.App.Window window ) => host.Children.OfType<Panel>().Single( layer => layer.GetVisualDescendants().Contains( window ) );
    } );
    }

    private static void CheckInside( Vipl.BookProof.App.Window window, Rect expected )
    {
        var shown = OnScreen( window );
        Assert.True( Math.Abs( shown.X - expected.X ) < 1 && Math.Abs( shown.Y - expected.Y ) < 1 && Math.Abs( shown.Right - expected.Right ) < 1 && Math.Abs( shown.Bottom - expected.Bottom ) < 1,
            window.GetType().Name + " covers " + shown + " instead of " + expected );
    }
}
