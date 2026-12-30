using Avalonia.Automation;
using static Vipl.BookProof.UI.Dialogs.DialogForms;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>Outcome of a confirmation prompt; closing the window without a choice yields the default, Cancel.</summary>
public enum ConfirmationChoice
{
    Cancel, Save, Discard, Replace
}

public sealed class ConfirmationDialog : DialogView
{
    public ConfirmationDialog( string name, string style, string title, string message,
        ( string Label, ConfirmationChoice Result ) primary, ( string Label, ConfirmationChoice Result )? secondary = null, bool fixedHeight = false )
    {
        CanResize = true;
        Name = name;
        Title = title;
        SizeToContent = fixedHeight ? SizeToContent.Manual : SizeToContent.Height;
        Classes.Add( style );
        var cancel = ChoiceButton( ( ControlsText.Cancel, ConfirmationChoice.Cancel ) );
        cancel.IsCancel = true;
        // V18 (#709) marks the action the prompt is about. Enter does not choose it by itself, because some of these actions remove something.
        var asked = ChoiceButton( primary );
        asked.Classes.Add( StudioClasses.Primary );
        // The shell's order: an alternative first, then Cancel, then the action the prompt is about.
        Button[] choices = secondary is { } alternative ? [ ChoiceButton( alternative ), cancel, asked ] : [ cancel, asked ];
        Content = ChoiceForm( [ WrappedText( message ) ], null, choices );
    }

    private Button ChoiceButton( ( string Label, ConfirmationChoice Result ) choice )
    {
        var button = new Button
        {
            Content = choice.Label
        };
        AutomationProperties.SetName( button, choice.Label );
        button.Click += ( _, _ ) => Close( choice.Result );
        return button;
    }
}
