namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private async Task ShowLicensesAsync()
    {
        var tabs = new TabControl();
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
                    Classes = { "studio-license-text" }
                }
            } );
        }

        var dialog = new Window
        {
            Title = UiText.BookProofLicensesAndNotices,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Classes = { "studio", "studio-licenses-dialog" },
            Content = tabs
        };
        await dialog.ShowDialog( this ).ConfigureAwait(false);
    }
}
