namespace Vipl.BookProof.App.Dialogs.Typography;

internal class FindingNavigationDialog<T> : StudioDialog
{
    protected FindingNavigationDialog( string title, string scope, string help, ViewChoice<T>[] findings )
    {
        Title = title;
        Classes.Add( StudioClasses.StyleUsageDialog );
        var list = new ListBox
        {
            ItemsSource = findings,
            SelectedIndex = findings.Length > 0 ? 0 : - 1
        };
        Describe( list, ControlsText.StyleUsageLocations );
        var navigate = PrimaryButton( ControlsText.StyleUsageGoTo, () => list.SelectedItem is ViewChoice<T> choice ? choice.Value : null );
        navigate.IsEnabled = list.SelectedIndex >= 0;
        list.SelectionChanged += ( _, _ ) => navigate.IsEnabled = list.SelectedIndex >= 0;
        Content = ScrollingForm( [ DialogTitle( title ), WrappedText( scope ), WrappedText( help ) ], navigate, list );
    }
}
