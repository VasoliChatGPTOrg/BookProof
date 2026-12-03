using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>
/// The print settings inspector: every setting of the registry by category, found by search or narrowed to the changed
/// ones. It edits the profile it is shown and reports each accepted edit; it never applies a setting to any output.
/// </summary>
internal sealed class PrintSettingsPanel
{
    /// <summary>What a setting's row shows: its editor, the line that says where the value comes from, and its reset.</summary>
    private sealed record Row( Control Editor, TextBlock State, Button Reset );

    private readonly Dictionary<string, Row> _rows = new( StringComparer.Ordinal );
    private readonly Dictionary<string, PaperPicker> _paperPickers = new( StringComparer.Ordinal );
    private readonly PaperFavorites _paperFavorites;
    private string _listedQuery = "";
    private readonly StackPanel _fields;
    private readonly SuppressionScope _showing = new();

    /// <summary>The setting whose unit the paper pickers show and take custom dimensions in.</summary>
    private const string UnitKey = "unit";

    internal PrintSettingsPanel( INameScope names, PaperFavorites paperFavorites )
    {
        _paperFavorites = paperFavorites;
        Profile = PrintProfiles.Create( PrintProfiles.NewId(), UiText.PrintProfileDefaultName );
        Search = RegisterControl( names, "StudioPrintSettingsSearch", new TextBox
        {
            PlaceholderText = UiText.PrintSettingsSearch
        } );
        Describe( Search, UiText.PrintSettingsSearch );
        ModifiedOnly = RegisterControl( names, "StudioPrintSettingsModifiedOnly", new ToggleButton
        {
            Content = Glyph( "filter" ),
            Classes = { "studio-command-surface", "studio-icon-command" }
        } );
        Describe( ModifiedOnly, UiText.PrintSettingsModifiedOnly );
        KeepCategory = RegisterControl( names, "StudioPrintSettingsKeepCategory", new ToggleButton
        {
            Content = Glyph( "pin" ),
            Classes = { "studio-command-surface", "studio-icon-command" }
        } );
        Describe( KeepCategory, UiText.PrintSettingsKeepCategory );
        Category = RegisterControl( names,
            "StudioPrintSettingsCategory",
            new ComboBox
            {
                ItemsSource = Enum.GetValues<PrintSettingCategory>().Select( category => new ViewChoice<PrintSettingCategory>( category, PrintSettingText.Category( category ) ) ).ToArray(),
                SelectedIndex = 0,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            } );
        Describe( Category, UiText.PrintSettingsCategoryLabel );
        Status = RegisterControl( names, "StudioPrintSettingsStatus", WrappedText( "" ) );
        Status.Classes.Add( "studio-muted" );
        _fields = RegisterControl( names, "StudioPrintSettingsFields", new StackPanel
        {
            Classes = { "studio-print-settings-fields" }
        } );
        ResetCategory = RegisterControl( names, "StudioPrintSettingsResetCategory", new Button
        {
            Content = UiText.PrintSettingsResetCategory,
            Classes = { "studio-command-surface", "studio-command" }
        } );
        Search.TextChanged += ( _, _ ) =>
        {
            // A text box reports a change after the call that made it, so a search Reveal cleared is reported once it was listed.
            if ( ListedQuery != _listedQuery )
            {
                Render();
            }
        };
        ModifiedOnly.IsCheckedChanged += ( _, _ ) => Render();
        Category.SelectionChanged += ( _, _ ) => Render();
        ResetCategory.Click += ( _, _ ) => Edit( PrintProfiles.Reset( Profile, ShownCategory ) );
        var top = new Grid
        {
            ColumnDefinitions = new( "*,Auto,Auto" ),
            Classes = { "studio-print-settings-top" },
            Children = { Search }
        };
        Place( top, ModifiedOnly, 0, 1 );
        Place( top, KeepCategory, 0, 2 );
        Root = new StackPanel
        {
            Classes = { "studio-inspector-detail", "studio-print-settings" },
            Children =
            {
                top, Category, Status, _fields, ResetCategory
            }
        };
        Render();
    }

    internal Control Root { get; }
    internal TextBox Search { get; }
    internal ToggleButton ModifiedOnly { get; }
    internal ToggleButton KeepCategory { get; }
    internal ComboBox Category { get; }
    internal TextBlock Status { get; }
    internal Button ResetCategory { get; }

    /// <summary>The profile as edited so far.</summary>
    internal PrintProfile Profile { get; private set; }

    /// <summary>Raised with the profile after each edit a setting accepted.</summary>
    internal event Action<PrintProfile>? Edited;

    private string ListedQuery => Search.Text?.Trim() ?? "";

    internal PrintSettingCategory ShownCategory => ( Category.SelectedItem as ViewChoice<PrintSettingCategory> )?.Value ?? default;

    /// <summary>The settings listed now, in order.</summary>
    internal IReadOnlyList<string> ShownKeys => [ .. _rows.Keys ];

    internal Control? Editor( string key ) => _rows.GetValueOrDefault( key )?.Editor;

    internal PaperPicker? PaperPickerOf( string key ) => _paperPickers.GetValueOrDefault( key );

    internal string? StateOf( string key ) => _rows.GetValueOrDefault( key )?.State.Text;

    internal Button? ResetOf( string key ) => _rows.GetValueOrDefault( key )?.Reset;

    /// <summary>Shows another profile, or the same one after a command changed it, keeping the search and the category.</summary>
    internal void Show( PrintProfile profile )
    {
        Profile = profile;
        Render();
    }

    /// <summary>Lists a category without a search or filter in the way, and moves the focus to one of its settings when named.</summary>
    internal void Reveal( PrintSettingCategory category, string? key = null )
    {
        using ( _showing.Enter() )
        {
            Search.Text = "";
            ModifiedOnly.IsChecked = false;
            Category.SelectedItem = Category.Items.OfType<ViewChoice<PrintSettingCategory>>().Single( choice => choice.Value == category );
        }

        Render();
        if ( key is not null && Editor( key ) is { } editor )
        {
            editor.BringIntoView();
            ( PaperPickerOf( key )?.Formats ?? editor ).Focus();
        }
    }

    /// <summary>
    /// Follows the print ribbon that was opened: lists the first of its categories unless one of them is listed already,
    /// the category is kept in place, or a search or filter is narrowing the list.
    /// </summary>
    internal void Follow( IReadOnlyList<PrintSettingCategory> categories )
    {
        if ( KeepCategory.IsChecked == true || !Category.IsEnabled || categories.Count == 0 || categories.Contains( ShownCategory ) )
            return;
        Category.SelectedItem = Category.Items.OfType<ViewChoice<PrintSettingCategory>>().Single( choice => choice.Value == categories[ 0 ] );
    }

    private void Edit( PrintProfile edited )
    {
        Profile = edited;
        Render();
        Edited?.Invoke( edited );
    }

    /// <summary>
    /// States a value from a field. A field that only reports the value it already shows states nothing: text fields
    /// report their first text after they are listed. A refused value leaves the profile alone and is explained on the field's own line.
    /// </summary>
    private void State( PrintSettingDefinition definition, PrintSettingValue value )
    {
        if ( _showing.Suppressed || PrintProfiles.Value( Profile, definition.Key ) == value || !_rows.ContainsKey( definition.Key ) )
            return;
        var row = _rows[ definition.Key ];
        try
        {
            Profile = PrintProfiles.Set( Profile, definition.Key, value );
        }
        catch ( InvalidDataException refused )
        {
            row.State.Text = refused.Message;
            row.State.Classes.Set( "studio-error", true );
            return;
        }

        ShowState( definition, row );
        ShowStatus();
        Edited?.Invoke( Profile );
    }

    private void Render()
    {
        if ( _showing.Suppressed )
            return;
        using ( _showing.Enter() )
        {
            var query = _listedQuery = ListedQuery;
            var narrowed = query.Length > 0 || ModifiedOnly.IsChecked == true;
            var listed = PrintSettingRegistry.All
                .Where( definition => narrowed ? Matches( definition, query ) : definition.Category == ShownCategory )
                .Where( definition => ModifiedOnly.IsChecked != true || PrintProfiles.IsModified( Profile, definition.Key ) )
                .ToArray();
            _rows.Clear();
            _paperPickers.Clear();
            _fields.Children.Clear();
            foreach ( var category in listed.GroupBy( definition => definition.Category ) )
            {
                if ( narrowed )
                {
                    _fields.Children.Add( PropertySection( PrintSettingText.Category( category.Key ) ) );
                }

                _fields.Children.AddRange( category.Select( Field ) );
            }

            if ( !narrowed && ShownCategory == PrintSettingCategory.TransformRules )
            {
                _fields.Children.Add( WrappedText( UiText.Format( UiText.PrintSettingsRulesSummary, Profile.Rules.Length ) ) );
            }
            else if ( listed.Length == 0 )
            {
                _fields.Children.Add( Text( UiText.PrintSettingsNoMatch, "muted" ) );
            }

            Category.IsEnabled = !narrowed;
        }

        ShowStatus();
    }

    /// <summary>Names the profile and offers the category reset while the listed category states something.</summary>
    private void ShowStatus()
    {
        Status.Text = UiText.Format( UiText.PrintSettingsStoredNotApplied, Profile.Name );
        ResetCategory.IsEnabled = Category.IsEnabled && ( ShownCategory == PrintSettingCategory.TransformRules
            ? !Profile.Rules.IsEmpty
            : PrintSettingRegistry.In( ShownCategory ).Any( definition => PrintProfiles.States( Profile, definition.Key ) ) );
    }

    private static bool Matches( PrintSettingDefinition definition, string query ) => query.Length == 0
        || new[]
        {
            PrintSettingText.Label( definition ), PrintSettingText.Help( definition ), PrintSettingText.Category( definition.Category ), definition.Key
        }
            .Any( text => text?.Contains( query, StringComparison.CurrentCultureIgnoreCase ) == true );

    private Control Field( PrintSettingDefinition definition )
    {
        var label = PrintSettingText.LabelWithUnit( definition );
        var editor = EditorFor( definition );
        editor.Name = "PrintSetting_" + definition.Key;
        Describe( editor, label, PrintSettingText.Help( definition ) );
        var reset = new Button
        {
            Content = Glyph( "undo" ),
            Classes = { "studio-command-surface", "studio-icon-command" }
        };
        Describe( reset, UiText.Format( UiText.PrintSettingsResetField, PrintSettingText.Label( definition ) ) );
        reset.Click += ( _, _ ) => Edit( PrintProfiles.Reset( Profile, definition.Key ) );
        var row = new Row( editor, Text( "", "muted" ), reset );
        _rows[ definition.Key ] = row;
        ShowState( definition, row );
        var line = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children = { editor }
        };
        Place( line, reset, 0, 1 );
        var field = new StackPanel
        {
            Classes = { "studio-print-setting" }
        };
        if ( definition.Kind != PrintSettingKind.Toggle )
        {
            field.Children.Add( Text( label ) );
        }

        field.Children.Add( line );
        field.Children.Add( row.State );
        if ( PrintSettingText.Help( definition ) is { } help )
        {
            var explained = WrappedText( help );
            explained.Classes.Add( "studio-muted" );
            field.Children.Add( explained );
        }

        return field;
    }

    private Control EditorFor( PrintSettingDefinition definition )
    {
        var value = PrintProfiles.Value( Profile, definition.Key );
        switch ( definition.Kind )
        {
            case PrintSettingKind.Toggle:
                var toggle = new CheckBox
                {
                    Content = PrintSettingText.Label( definition ),
                    IsChecked = value.Flag
                };
                toggle.IsCheckedChanged += ( _, _ ) => State( definition, PrintSettingValue.Of( toggle.IsChecked == true ) );
                return toggle;
            case PrintSettingKind.Number:
                var number = new NumericUpDown
                {
                    Minimum = definition.Minimum,
                    Maximum = definition.Maximum,
                    Increment = definition.Step,
                    Value = value.Number,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
                };
                number.ValueChanged += ( _, _ ) =>
                {
                    if ( number.Value is { } typed )
                    {
                        State( definition, PrintSettingValue.Of( typed ) );
                    }
                };
                return number;
            case PrintSettingKind.Choice:
                return ChoiceBox( definition, definition.Choices.Select( choice => new ViewChoice<string>( choice, PrintSettingText.Choice( definition, choice ) ) ), value );
            case PrintSettingKind.Device:
                var input = definition.Key == DeviceProfileCatalog.InputSettingKey;
                var devices = input ? DeviceProfileCatalog.Inputs : DeviceProfileCatalog.Outputs;
                return ChoiceBox( definition, devices.Select( device => new ViewChoice<string>( device.Id, PrintSettingText.Device( device, input ) ) ), value );
            case PrintSettingKind.Paper:
                var unit = PaperUnits.Parse( PrintProfiles.Value( Profile, UnitKey ).Text ) ?? PaperUnit.Millimeter;
                var paper = new PaperPicker( value.Text, unit, _paperFavorites, stated => State( definition, stated ) );
                _paperPickers[ definition.Key ] = paper;
                return paper.Root;
            default:
                var text = new TextBox
                {
                    Text = value.Text,
                    AcceptsReturn = definition.Kind == PrintSettingKind.LongText,
                    TextWrapping = definition.Kind == PrintSettingKind.LongText ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MaxLength = PrintSettingDefinition.MaximumTextLength
                };
                if ( definition.Kind == PrintSettingKind.LongText )
                {
                    text.Classes.Add( "studio-print-setting-long" );
                }

                text.TextChanged += ( _, _ ) => State( definition, PrintSettingValue.Of( text.Text ?? "" ) );
                return text;
        }
    }

    private ComboBox ChoiceBox( PrintSettingDefinition definition, IEnumerable<ViewChoice<string>> options, PrintSettingValue value )
    {
        var choices = options.ToArray();
        var choice = new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.FirstOrDefault( option => option.Value == value.Text ),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        choice.SelectionChanged += ( _, _ ) =>
        {
            if ( choice.SelectedItem is ViewChoice<string> chosen )
            {
                State( definition, PrintSettingValue.Of( chosen.Value ) );
            }
        };
        return choice;
    }

    /// <summary>Says where the row's value comes from: inherited with the default, stated, or changed from the default.</summary>
    private void ShowState( PrintSettingDefinition definition, Row row )
    {
        var original = PrintSettingText.Value( definition, definition.Default );
        row.State.Classes.Set( "studio-error", false );
        row.State.Text = !PrintProfiles.States( Profile, definition.Key ) ? UiText.Format( UiText.PrintSettingStateInherited, original )
            : PrintProfiles.IsModified( Profile, definition.Key ) ? UiText.Format( UiText.PrintSettingStateChanged, original )
            : UiText.PrintSettingStateStated;
        row.Reset.IsEnabled = PrintProfiles.States( Profile, definition.Key );
    }
}
