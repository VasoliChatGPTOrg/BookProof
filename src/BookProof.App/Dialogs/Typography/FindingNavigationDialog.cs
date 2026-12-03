namespace Vipl.BookProof.App.Dialogs.Typography;

internal class FindingNavigationDialog<T> : StudioDialog
{
    protected FindingNavigationDialog( string title, string scope, string help, ViewChoice<T>[] findings )
    {
        Title = title;
        Classes.Add( "studio-style-usage-dialog" );
        var list = new ListBox
        {
            Classes = { "studio-style-usage-uses" },
            ItemsSource = findings,
            SelectedIndex = findings.Length > 0 ? 0 : - 1
        };
        StudioControls.Describe( list, UiText.StyleUsageLocations );
        var navigate = PrimaryButton( UiText.StyleUsageGoTo, () => list.SelectedItem is ViewChoice<T> choice ? ( object? ) choice.Value : null );
        navigate.IsEnabled = list.SelectedIndex >= 0;
        list.SelectionChanged += ( _, _ ) => navigate.IsEnabled = list.SelectedIndex >= 0;
        Content = ScrollingForm( [ DialogTitle( title ), StudioControls.WrappedText( scope ), StudioControls.WrappedText( help ) ], navigate, list );
    }
}
