using static Vipl.BookProof.UI.Dialogs.DialogForms;

namespace Vipl.BookProof.UI.Dialogs;

public sealed class TextChoiceDialog : DialogView
{
    public TextChoiceDialog( string title, IReadOnlyList<ViewChoice<string>> options, string apply )
    {
        CanResize = true;
        Title = title;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var choice = new ComboBox
        {
            ItemsSource = options,
            SelectedIndex = 0
        };
        Describe( choice, title );
        Content = Forms.ScrollingForm( [ DialogTitle( title ) ], Forms.PrimaryButton( apply, () => ( choice.SelectedItem as ViewChoice<string> )?.Value ), choice );
    }
}
