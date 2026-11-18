namespace BookProof.App.Dialogs;

internal sealed class ConfirmationDialog : StudioDialog
{
    internal ConfirmationDialog( string name, string style, string title, string message,
        ( string Label, string Result ) primary, ( string Label, string Result ) secondary )
    {
        Name = name;
        Title = title;
        SizeToContent = SizeToContent.Height;
        Classes.Add( style );
        var choices = Row( ChoiceButton( primary ), ChoiceButton( secondary ), ChoiceButton( ( UiText.Cancel, "cancel" ) ) );
        Content = new StackPanel
        {
            Classes = { "studio-confirmation-content" },
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap
                },
                choices
            }
        };
    }

    private Button ChoiceButton( ( string Label, string Result ) choice )
    {
        var button = new Button
        {
            Content = choice.Label
        };
        button.Click += ( _, _ ) => Close( choice.Result );
        return button;
    }
}
