namespace Vipl.BookProof.App.Dialogs;

internal sealed class TextChoiceDialog : StudioDialog
{
    internal TextChoiceDialog( string title, IReadOnlyList<ViewChoice<string>> options, string apply )
    {
        Title = title;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var choice = new ComboBox
        {
            ItemsSource = options,
            SelectedIndex = 0
        };
        StudioControls.Describe( choice, title );
        Content = ScrollingForm( [ DialogTitle( title ) ], PrimaryButton( apply, () => ( choice.SelectedItem as ViewChoice<string> )?.Value ), choice );
    }
}
