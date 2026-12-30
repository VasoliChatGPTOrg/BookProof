using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A number field gives the focus to the text inside it and keeps its name to itself, so a screen reader said the number and not what it is (#709).
/// The text and the two step buttons take their names from the field.
/// </summary>
public static class NumberFields
{
    /// <summary>Applies to every number field of the application. The application calls this once when it starts.</summary>
    public static void NameParts()
    {
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TextBox>( ( text, _ ) => Name( text, text.TemplatedParent as NumericUpDown ) );
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<RepeatButton>( ( step, _ ) => Name( step, ( step.TemplatedParent as ButtonSpinner )?.TemplatedParent as NumericUpDown ) );
        AutomationProperties.NameProperty.Changed.AddClassHandler<NumericUpDown>( ( field, _ ) => NameAgain( field ) );
        AutomationProperties.HelpTextProperty.Changed.AddClassHandler<NumericUpDown>( ( field, _ ) => NameAgain( field ) );
    }

    private static void NameAgain( NumericUpDown field )
    {
        foreach ( var part in field.GetVisualDescendants().OfType<Control>() )
        {
            Name( part, field );
        }
    }

    private static void Name( Control part, NumericUpDown? field )
    {
        if ( field is null || AutomationProperties.GetName( field ) is not { Length: > 0 } name )
            return;
        switch ( part )
        {
            case TextBox:
                AutomationProperties.SetName( part, name );
                AutomationProperties.SetHelpText( part, AutomationProperties.GetHelpText( field ) );
                break;
            case RepeatButton { Name: "PART_IncreaseButton" }:
                AutomationProperties.SetName( part, ControlsText.Format( ControlsText.IncreaseValue, name ) );
                break;
            case RepeatButton { Name: "PART_DecreaseButton" }:
                AutomationProperties.SetName( part, ControlsText.Format( ControlsText.DecreaseValue, name ) );
                break;
        }
    }
}
