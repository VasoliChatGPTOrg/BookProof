namespace BookProof.App.Dialogs;

internal sealed class ConfirmationDialog : StudioDialog
{
    internal ConfirmationDialog( string name, string style, string title, string message,
        ( string Label, string Result ) primary, ( string Label, string Result ) secondary, bool fixedHeight = false )
    {
        Name = name;
        Title = title;
        SizeToContent = fixedHeight ? SizeToContent.Manual : SizeToContent.Height;
        Classes.Add( style );
        var choices = Row( ChoiceButton( primary ), ChoiceButton( secondary ), ChoiceButton( ( UiText.Cancel, "cancel" ) ) );
        var content = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Classes = { "studio-confirmation-content" },
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };
        if ( fixedHeight )
        {
            choices.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        }
        Place( content, choices, 1 );
        Content = content;
    }

    private Button ChoiceButton( ( string Label, string Result ) choice )
    {
        var button = new Button
        {
            Content = choice.Label
        };
        Avalonia.Automation.AutomationProperties.SetName( button, choice.Label );
        button.Click += ( _, _ ) => Close( choice.Result );
        return button;
    }
}
