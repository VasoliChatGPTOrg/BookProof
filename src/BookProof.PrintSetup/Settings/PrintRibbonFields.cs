using Avalonia.Automation;

namespace Vipl.BookProof.PrintSetup;

/// <summary>Binds the visible ribbon fields to the same effective values and undo history as the inspector.</summary>
public sealed class PrintRibbonFields( Func<PrintProfileEditor> current, Action<string, Control> track )
{
    /// <summary>Set while the print ribbon fields show the profile, so that what they are given is not taken as an edit.</summary>
    private readonly SuppressionScope _showingPrintFields = new();

    /// <summary>
    /// A compact field of a print ribbon: the command's glyph, an editor for its number or choice setting, and the setting's
    /// unit. It shows the value the settings inspector resolves, and an edit states that value in the same profile, as a
    /// step of the inspector's undo history.
    /// </summary>
    public Control Create( PrintRibbonCommand command )
    {
        var definition = command.Binding.Setting!;
        Control editor = definition.Kind == PrintSettingKind.Number ? PrintNumberField( definition ) : PrintChoiceField( definition );
        editor.Tag = command.Id;
        track( command.Id, editor );
        AutomationProperties.SetHelpText( editor, PrintSettingText.Help( definition ) );
        var field = Row( Glyph( command.Icon ), editor );
        if ( definition.Unit.Length > 0 )
        {
            field.Children.Add( Text( definition.Unit, StudioClasses.Muted ) );
        }

        return field;
    }

    private NumericUpDown PrintNumberField( PrintSettingDefinition definition )
    {
        var number = new NumericUpDown
        {
            Minimum = definition.Minimum,
            Maximum = definition.Maximum,
            Increment = definition.Step,
            Classes = { StudioClasses.PrintFieldNumber }
        };
        number.ValueChanged += ( _, _ ) =>
        {
            if ( number.Value is { } typed )
            {
                EditPrintSetting( definition, PrintSettingValue.Of( typed ) );
            }
        };
        return number;
    }

    private ComboBox PrintChoiceField( PrintSettingDefinition definition )
    {
        var choice = new ComboBox
        {
            ItemsSource = definition.Choices.Select( option => new ViewChoice<string>( option, PrintSettingText.Choice( definition, option ) ) ).ToArray(),
            Classes = { StudioClasses.PrintFieldChoice }
        };
        choice.AttachedToVisualTree += ( _, _ ) => FitChoice( choice );
        choice.SelectionChanged += ( _, _ ) =>
        {
            if ( choice.SelectedItem is ViewChoice<string> chosen )
            {
                EditPrintSetting( definition, PrintSettingValue.Of( chosen.Value ) );
            }
        };
        return choice;
    }

    /// <summary>States what a ribbon field reports; the value the field already shows states nothing, as in the inspector.</summary>
    private void EditPrintSetting( PrintSettingDefinition definition, PrintSettingValue value )
    {
        if ( _showingPrintFields.Suppressed || current().StatusOf( definition.Key ).Effective.Value == value )
            return;
        current().Edit( definition.Key, value, definition.Key );
    }

    /// <summary>Shows each print ribbon field's resolved value, and where it comes from in its tooltip and item status.</summary>
    public void Refresh( IEnumerable<PrintRibbonCommand> commands, IReadOnlyDictionary<string, List<Control>> controls )
    {
        using var showing = _showingPrintFields.Enter();
        foreach ( var command in commands.Where( item => item.Binding.Action == PrintRibbonAction.Edit ) )
        {
            var definition = command.Binding.Setting!;
            var status = current().StatusOf( definition.Key );
            var shown = status.Effective.Value;
            var state = PrintSettingText.Status( status );
            foreach ( var editor in controls.GetValueOrDefault( command.Id ) ?? [] )
            {
                switch ( editor )
                {
                    case NumericUpDown number when number.Value != shown.Number:
                        number.Value = shown.Number;
                        break;
                    case ComboBox choice:
                        choice.SelectedItem = choice.Items.OfType<ViewChoice<string>>().FirstOrDefault( option => option.Value == shown.Text );
                        break;
                }

                if ( editor is not ( NumericUpDown or ComboBox ) )
                    continue;
                AutomationProperties.SetItemStatus( editor, state );
                ToolTip.SetTip( editor, ControlsText.Format( ControlsText.TwoPartDetail, PrintSettingText.LabelWithUnit( definition ), state ) );
            }
        }
    }
}
