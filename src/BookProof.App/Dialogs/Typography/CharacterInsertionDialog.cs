namespace BookProof.App.Dialogs.Typography;

internal sealed class CharacterInsertionDialog : StudioDialog
{
    internal CharacterInsertionDialog( string title, IReadOnlyList<ViewChoice<string>> characters )
    {
        Title = title;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var choice = new ComboBox
        {
            ItemsSource = characters,
            SelectedIndex = 0
        };
        StudioControls.Describe( choice, title );
        Content = ScrollingForm( [ DialogTitle( title ) ], PrimaryButton( UiText.Insert, () => ( choice.SelectedItem as ViewChoice<string> )?.Value ), choice );
    }
}
