using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Set while the print ribbon fields show the profile, so that what they are given is not taken as an edit.</summary>
    private readonly SuppressionScope _showingPrintFields = new();

    /// <summary>The drop-down button's column of a choice field's template, beside the chosen text.</summary>
    private const double PrintChoiceButtonWidth = 32;

    /// <summary>
    /// A compact field of a print ribbon: the command's glyph, an editor for its number or choice setting, and the setting's
    /// unit. It shows the value the settings inspector resolves, and an edit states that value in the same profile, as a
    /// step of the inspector's undo history.
    /// </summary>
    private Control PrintField( string id )
    {
        var command = _printCommands[ id ];
        var definition = command.Binding.Setting!;
        Control editor = definition.Kind == PrintSettingKind.Number ? PrintNumberField( definition ) : PrintChoiceField( definition );
        editor.Tag = id;
        Track( id, editor );
        Titled( editor );
        AutomationProperties.SetHelpText( editor, PrintSettingText.Help( definition ) );
        var field = Row( Glyph( command.Icon ), editor );
        if ( definition.Unit.Length > 0 )
        {
            field.Children.Add( Text( definition.Unit, "muted" ) );
        }

        field.Classes.Add( "studio-print-field" );
        return field;
    }

    private NumericUpDown PrintNumberField( PrintSettingDefinition definition )
    {
        var number = new NumericUpDown
        {
            Minimum = definition.Minimum,
            Maximum = definition.Maximum,
            Increment = definition.Step,
            Classes = { "studio-print-field-number" }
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
            Classes = { "studio-print-field-choice" }
        };
        choice.AttachedToVisualTree += ( _, _ ) => FitPrintChoice( choice );
        choice.SelectionChanged += ( _, _ ) =>
        {
            if ( choice.SelectedItem is ViewChoice<string> chosen )
            {
                EditPrintSetting( definition, PrintSettingValue.Of( chosen.Value ) );
            }
        };
        return choice;
    }

    /// <summary>
    /// Makes a choice field as wide as its longest choice in the font the ribbon gives it, in the interface language, so
    /// that no choice is cut off and choosing another one does not move the ribbon's groups.
    /// </summary>
    private static void FitPrintChoice( ComboBox choice )
    {
        var probe = new TextBlock
        {
            FontSize = choice.FontSize,
            FontFamily = choice.FontFamily,
            FontWeight = choice.FontWeight
        };
        var widest = choice.Items.Select( option => option?.ToString() ?? "" ).Max( caption =>
        {
            probe.Text = caption;
            probe.Measure( Size.Infinity );
            return probe.DesiredSize.Width;
        } );
        choice.MinWidth = Math.Ceiling( widest + choice.Padding.Left + choice.Padding.Right + choice.BorderThickness.Left + choice.BorderThickness.Right + PrintChoiceButtonWidth );
    }

    /// <summary>States what a ribbon field reports; the value the field already shows states nothing, as in the inspector.</summary>
    private void EditPrintSetting( PrintSettingDefinition definition, PrintSettingValue value )
    {
        if ( _showingPrintFields.Suppressed || PrintSettings.StatusOf( definition.Key ).Effective.Value == value )
            return;
        StatePrintSetting( definition.Key, value, definition.Key );
    }

    /// <summary>Shows each print ribbon field's resolved value, and where it comes from in its tooltip and item status.</summary>
    private void ShowPrintRibbonFields()
    {
        using var showing = _showingPrintFields.Enter();
        foreach ( var command in _printCommands.Values.Where( command => command.Binding.Action == PrintRibbonAction.Edit ) )
        {
            var definition = command.Binding.Setting!;
            var status = PrintSettings.StatusOf( definition.Key );
            var shown = status.Effective.Value;
            var state = PrintSettingText.Status( status );
            foreach ( var editor in Commands.GetValueOrDefault( command.Id ) ?? [] )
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
                ToolTip.SetTip( editor, UiText.Format( UiText.TwoPartDetail, PrintSettingText.LabelWithUnit( definition ), state ) );
            }
        }
    }
}
