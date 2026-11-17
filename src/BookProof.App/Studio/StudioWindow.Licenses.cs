using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private async Task ShowLicensesAsync( )
    {
        var tabs = new TabControl( );
        foreach ( var name in BundledAssets.LicenseNames )
        {
            tabs.Items.Add( new TabItem
            {
                Header = name,
                Content = new TextBox
                {
                    Text = BundledAssets.License( name ),
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness( 12 )
                }
            } );
        }

        var dialog = new Window
        {
            Title = "BookProof licenses and notices",
            Width = 820,
            Height = 640,
            MinWidth = 480,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Classes =
            {
                "studio"
            },
            Content = tabs
        };
        await dialog.ShowDialog( this );
    }
}
