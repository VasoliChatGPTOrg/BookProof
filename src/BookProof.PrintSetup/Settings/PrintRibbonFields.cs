using Avalonia.Automation;
using Avalonia.Collections;

namespace Vipl.BookProof.PrintSetup;

/// <summary>Binds the visible ribbon fields to the same effective values and undo history as the inspector.</summary>
/// <param name="current">The profile the fields show and edit.</param>
/// <param name="track">Takes each field the ribbon shows, by its command.</param>
/// <param name="reveal">Shows a setting in the inspector.</param>
public sealed class PrintRibbonFields( Func<PrintProfileEditor> current, Action<string, Control> track, Action<PrintSettingCategory, string?> reveal )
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

    /// <summary>
    /// A field of a setting's choices. Where the setting takes any installed font family (#592, #688), the field offers them once its
    /// list is opened, which is when they are looked for, and keeps the width its listed choices need, so that no name moves the ribbon.
    /// </summary>
    private ComboBox PrintChoiceField( PrintSettingDefinition definition )
    {
        var options = new AvaloniaList<ViewChoice<string>>( definition.Choices.Select( option => new ViewChoice<string>( option, PrintSettingText.Choice( definition, option ) ) ) );
        var choice = new ComboBox
        {
            ItemsSource = options,
            Classes = { StudioClasses.PrintFieldChoice }
        };
        choice.AttachedToVisualTree += ( _, _ ) =>
        {
            FitChoice( choice );
            choice.MaxWidth = definition.OpenChoices ? choice.MinWidth : double.PositiveInfinity;
        };
        if ( definition.OpenChoices )
        {
            // Before the list shows, not once its popup reports itself open: the popup can do that after the first layout of the list.
            choice.PropertyChanged += ( _, change ) =>
            {
                if ( change.Property == ComboBox.IsDropDownOpenProperty && choice.IsDropDownOpen )
                {
                    Offer( options, current().InstalledChoices( definition ) );
                }
            };
        }

        choice.SelectionChanged += ( _, _ ) =>
        {
            if ( choice.SelectedItem is ViewChoice<string> chosen )
            {
                EditPrintSetting( definition, PrintSettingValue.Of( chosen.Value ) );
            }
        };
        return choice;
    }

    /// <summary>Adds the choices a field does not list yet; those it lists keep their place, so its selection stays.</summary>
    private static void Offer( AvaloniaList<ViewChoice<string>> options, IEnumerable<ViewChoice<string>> offered )
    {
        var listed = options.Select( option => option.Value ).ToHashSet( StringComparer.Ordinal );
        options.AddRange( offered.Where( option => listed.Add( option.Value ) ) );
    }

    /// <summary>States what a ribbon field reports; the value the field already shows states nothing, as in the inspector.</summary>
    private void EditPrintSetting( PrintSettingDefinition definition, PrintSettingValue value )
    {
        if ( _showingPrintFields.Suppressed || current().StatusOf( definition.Key ).Effective.Value == value )
            return;
        current().Edit( definition.Key, value, definition.Key );
        RevealNeeded( definition, value );
    }

    /// <summary>Leads to what a choice needs and nobody has stated yet, as "Selection" needs the pages it stands for (#418): the ribbon has no field for them.</summary>
    private void RevealNeeded( PrintSettingDefinition definition, PrintSettingValue value )
    {
        var needed = PrintSettingRegistry.All.FirstOrDefault( setting => setting.AppliesWhen == definition.Key && setting.AppliesWhenChoice is { } choice && choice == value.Text );
        if ( needed is not null && current().StatusOf( needed.Key ).Effective.Value.Text is not { Length: > 0 } )
        {
            reveal( needed.Category, needed.Key );
        }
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
                        if ( definition.OpenChoices && choice.ItemsSource is AvaloniaList<ViewChoice<string>> options )
                        {
                            Offer( options, [ new( shown.Text, shown.Text ) ] );
                        }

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
