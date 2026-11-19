namespace BookProof.App.Dialogs;

/// <summary>Outcome of a confirmation prompt; closing the window without a choice yields the default, Cancel.</summary>
internal enum ConfirmationChoice
{
    Cancel, Save, Discard, Replace
}

internal sealed class ConfirmationDialog : StudioDialog
{
    internal ConfirmationDialog( string name, string style, string title, string message,
        ( string Label, ConfirmationChoice Result ) primary, ( string Label, ConfirmationChoice Result ) secondary, bool fixedHeight = false )
    {
        Name = name;
        Title = title;
        SizeToContent = fixedHeight ? SizeToContent.Manual : SizeToContent.Height;
        Classes.Add( style );
        var choices = Row( ChoiceButton( primary ), ChoiceButton( secondary ), ChoiceButton( ( UiText.Cancel, ConfirmationChoice.Cancel ) ) );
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

    private Button ChoiceButton( ( string Label, ConfirmationChoice Result ) choice )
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
