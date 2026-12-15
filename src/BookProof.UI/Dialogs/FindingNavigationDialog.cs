namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// Lists the findings of one check with its scope and a note, and closes with the place of the chosen finding so the
/// host can go there. Proofing, script and accessibility checks show their findings this way.
/// </summary>
public class FindingNavigationDialog<T> : DialogView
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
        var navigate = Forms.PrimaryButton( ControlsText.StyleUsageGoTo, () => list.SelectedItem is ViewChoice<T> choice ? choice.Value : null );
        navigate.IsEnabled = list.SelectedIndex >= 0;
        list.SelectionChanged += ( _, _ ) => navigate.IsEnabled = list.SelectedIndex >= 0;
        Content = Forms.ScrollingForm( [ DialogForms.DialogTitle( title ), WrappedText( scope ), WrappedText( help ) ], navigate, list );
    }
}
