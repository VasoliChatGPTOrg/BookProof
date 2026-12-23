using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The print settings inspector: every setting of the registry by group and category, found by search or narrowed to
/// the changed ones. Each field says where its effective value comes from, resolved with the book's CSS, and what the
/// profile keeps without applying (refused values and fields of a newer file) is listed, a refused value with its field.
/// Every edit and every field, category or group reset is one profile change that undo returns; the inspector never
/// applies a setting to any output. Issue #443 (contextual dependencies, engine-not-applied status, diagnostics): a field
/// says when the print does not apply it yet, when it conflicts with or waits for a toggle, and lists what the print takes
/// no part of in its value; switching on a toggle switches off the one it excludes, and fields whose value follows an edit
/// show their new value at once.
/// </summary>
public sealed class PrintSettingsPanel
{
    /// <summary>
    /// What a setting's row shows: its editor, the line that says where the value comes from, and its reset. The row
    /// remembers the value its editor shows, so that an editor reporting that value back states nothing. The problems line
    /// lists what the print takes no part of in the stated value, and is hidden while there is none. Issue #587: the computed
    /// line says what the print makes of the value together with the other settings and the book, hidden while it has nothing to add.
    /// </summary>
    private sealed class Row( PrintSettingDefinition definition, Control editor, TextBlock state, TextBlock problems, TextBlock computed, Button reset, PrintSettingValue shown )
    {
        public PrintSettingDefinition Definition { get; } = definition;
        public Control Editor { get; } = editor;
        public TextBlock State { get; } = state;
        public TextBlock Problems { get; } = problems;
        public TextBlock Computed { get; } = computed;
        public Button Reset { get; } = reset;
        public PrintSettingValue Shown { get; set; } = shown;
    }

    private readonly Dictionary<string, Row> _rows = new( StringComparer.Ordinal );
    private readonly Dictionary<string, PaperPicker> _paperPickers = new( StringComparer.Ordinal );
    private readonly Dictionary<string, MarginPicker> _marginPickers = new( StringComparer.Ordinal );
    private readonly Dictionary<string, PrintFileField> _fileFields = new( StringComparer.Ordinal );
    private readonly IPaperFavorites _paperFavorites;
    private readonly IPaperRecents? _paperRecents;
    private readonly Func<Task<string?>>? _pickImage;
    private readonly Lazy<PrintFontCatalog> _fonts;
    private readonly PrintProfileHistory _history = new();
    private string _listedQuery = "";
    private readonly StackPanel _fields;
    private readonly SuppressionScope _showing = new();
    private PrintAuthorStyle _bookStyle = PrintAuthorStyle.None;
    private bool _bookOpen;

    /// <summary>The setting whose unit the paper and margin pickers show and take custom dimensions in.</summary>
    private const string UnitKey = "unit";

    /// <param name="names">The window's name scope the inspector's controls are registered in.</param>
    /// <param name="paperFavorites">The person's favorite paper formats.</param>
    /// <param name="pickImage">Asks for an image file for a file setting (#593), or returns null when the person cancels; without it, a path is typed.</param>
    /// <param name="fonts">
    /// The font families the print can use on this system (#592), asked for when a font field is first shown; without it,
    /// the font fields offer their listed choices and report no missing or restricted family.
    /// </param>
    /// <param name="paperRecents">The sizes the person chose last (#415); without it, the paper menus offer the favorites and the common formats.</param>
    public PrintSettingsPanel( INameScope names, IPaperFavorites paperFavorites, Func<Task<string?>>? pickImage = null, Func<PrintFontCatalog>? fonts = null, IPaperRecents? paperRecents = null )
    {
        _paperFavorites = paperFavorites;
        _paperRecents = paperRecents;
        _pickImage = pickImage;
        _fonts = new( fonts ?? ( () => PrintFontCatalog.Empty ) );
        Profile = PrintProfiles.Create( PrintProfiles.NewId(), PrintSetupText.PrintProfileDefaultName );
        Search = RegisterControl( names, "StudioPrintSettingsSearch", new TextBox
        {
            PlaceholderText = PrintSetupText.PrintSettingsSearch
        } );
        Describe( Search, PrintSetupText.PrintSettingsSearch );
        ModifiedOnly = RegisterControl( names, "StudioPrintSettingsModifiedOnly", IconToggle( "filter", PrintSetupText.PrintSettingsModifiedOnly ) );
        KeepCategory = RegisterControl( names, "StudioPrintSettingsKeepCategory", IconToggle( "pin", PrintSetupText.PrintSettingsKeepCategory ) );
        Undo = RegisterControl( names, "StudioPrintSettingsUndo", IconButton( "undo", PrintSetupText.PrintSettingsUndo ) );
        Redo = RegisterControl( names, "StudioPrintSettingsRedo", IconButton( "redo", PrintSetupText.PrintSettingsRedo ) );
        Group = RegisterControl( names,
            "StudioPrintSettingsGroup",
            new ComboBox
            {
                ItemsSource = Enum.GetValues<PrintSettingGroup>().Select( group => new ViewChoice<PrintSettingGroup>( group, PrintSettingText.Group( group ) ) ).ToArray(),
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch
            } );
        Describe( Group, PrintSetupText.PrintSettingsGroupLabel );
        Category = RegisterControl( names,
            "StudioPrintSettingsCategory",
            new ComboBox
            {
                ItemsSource = CategoryChoices( PrintSettingGroup.PageLayout ),
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch
            } );
        Describe( Category, PrintSetupText.PrintSettingsCategoryLabel );
        Status = RegisterControl( names, "StudioPrintSettingsStatus", WrappedText( "" ) );
        Status.Classes.Add( StudioClasses.Muted );
        BookStyle = RegisterControl( names, "StudioPrintSettingsBookStyle", WrappedText( "" ) );
        BookStyle.Classes.Add( StudioClasses.Muted );
        Findings = new( names, ( setting, focus ) => Reveal( setting.Category, setting.Key, focus ) );
        _fields = RegisterControl( names, "StudioPrintSettingsFields", new StackPanel
        {
            Classes = { StudioClasses.PrintSettingsFields }
        } );
        ResetCategory = RegisterControl( names, "StudioPrintSettingsResetCategory", new Button
        {
            Content = PrintSetupText.PrintSettingsResetCategory,
            Classes = { StudioClasses.CommandSurface, StudioClasses.Command }
        } );
        ResetGroup = RegisterControl( names, "StudioPrintSettingsResetGroup", new Button
        {
            Content = PrintSetupText.PrintSettingsResetGroup,
            Classes = { StudioClasses.CommandSurface, StudioClasses.Command }
        } );
        Search.TextChanged += ( _, _ ) =>
        {
            // A text box reports a change after the call that made it, so a search Reveal cleared is reported once it was listed.
            if ( ListedQuery != _listedQuery )
            {
                Render();
            }
        };
        Search.AddHandler( InputElement.KeyDownEvent, SearchKeyDown, RoutingStrategies.Tunnel );
        ModifiedOnly.IsCheckedChanged += ( _, _ ) => Render();
        Group.SelectionChanged += ( _, _ ) =>
        {
            if ( _showing.Suppressed || Group.SelectedItem is not ViewChoice<PrintSettingGroup> chosen || chosen.Value == ShownGroup )
                return;
            SelectCategory( PrintSettingGroups.Categories( chosen.Value ).First() );
            Render();
        };
        Category.SelectionChanged += ( _, _ ) => Render();
        ResetCategory.Click += ( _, _ ) => Change( PrintProfiles.Reset( Profile, ShownCategory ), ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Category( ShownCategory ) ) );
        ResetGroup.Click += ( _, _ ) => Change( PrintProfiles.Reset( Profile, ShownGroup ), ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Group( ShownGroup ) ) );
        Undo.Click += ( _, _ ) => UndoChange();
        Redo.Click += ( _, _ ) => RedoChange();
        // The search takes the whole width of a narrow inspector; the filters and the history sit on the line below it.
        var top = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,*,Auto,Auto" ),
            RowDefinitions = new( "Auto,Auto" ),
            Classes = { StudioClasses.PrintSettingsTop },
            Children = { Search }
        };
        Grid.SetColumnSpan( Search, 5 );
        Place( top, ModifiedOnly, 1 );
        Place( top, KeepCategory, 1, 1 );
        Place( top, Undo, 1, 3 );
        Place( top, Redo, 1, 4 );
        var resets = new WrapPanel
        {
            Classes = { StudioClasses.PrintSettingsResets },
            Children = { ResetCategory, ResetGroup }
        };
        Root = new StackPanel
        {
            Classes = { StudioClasses.InspectorDetail, StudioClasses.PrintSettings },
            Children =
            {
                top, Group, Category, Status, BookStyle, Findings.Root, _fields, resets
            }
        };
        Root.AddHandler( InputElement.KeyDownEvent, HistoryKeyDown );
        Render();
    }

    public Control Root { get; }
    public TextBox Search { get; }
    public ToggleButton ModifiedOnly { get; }
    public ToggleButton KeepCategory { get; }
    public Button Undo { get; }
    public Button Redo { get; }
    public ComboBox Group { get; }
    public ComboBox Category { get; }
    public TextBlock Status { get; }
    public TextBlock BookStyle { get; }
    public Button ResetCategory { get; }
    public Button ResetGroup { get; }

    /// <summary>The profile as edited so far.</summary>
    public PrintProfile Profile { get; private set; }

    /// <summary>The last change of the profile that undo would return.</summary>
    public PrintProfileChange? LastChange => _history.NextUndo;

    /// <summary>The last change of the profile that changed the print, which can be compared with the print of the profile before it (#591).</summary>
    public PrintProfileChange? LastLayoutChange => _history.LastLayoutChange;

    /// <summary>
    /// Raised once with the profile after each committed change: a field's edit or reset, a category or group reset, a
    /// <see cref="Change"/> from a command or ribbon field, undo and redo. <see cref="Show"/> shows the project's own profile
    /// and raises nothing.
    /// </summary>
    public event Action<PrintProfile>? Edited;

    private string ListedQuery => Search.Text?.Trim() ?? "";

    public PrintSettingCategory ShownCategory => ( Category.SelectedItem as ViewChoice<PrintSettingCategory> )?.Value ?? default;

    public PrintSettingGroup ShownGroup => PrintSettingGroups.Of( ShownCategory );

    /// <summary>The settings listed now, in order.</summary>
    public IReadOnlyList<string> ShownKeys => [ .. _rows.Keys ];

    /// <summary>What the profile keeps without applying, as the inspector lists it.</summary>
    public PrintProfileFindings Findings { get; }

    /// <summary>The places of the fields the profile keeps without applying, as the inspector lists them.</summary>
    public IReadOnlyList<string> FindingsShown => Findings.Root.IsVisible ? [ .. Findings.Shown.Select( finding => finding.Path ) ] : [];

    public Control? Editor( string key ) => _rows.GetValueOrDefault( key )?.Editor;

    public PaperPicker? PaperPickerOf( string key ) => _paperPickers.GetValueOrDefault( key );

    /// <summary>Issue #416: the editor of a listed margin setting, with its presets and editable edges.</summary>
    public MarginPicker? MarginPickerOf( string key ) => _marginPickers.GetValueOrDefault( key );

    /// <summary>Issue #593: the editor of a listed file setting, with its Browse button and image preview.</summary>
    public PrintFileField? FileFieldOf( string key ) => _fileFields.GetValueOrDefault( key );

    public string? StateOf( string key ) => _rows.GetValueOrDefault( key )?.State.Text;

    /// <summary>What a listed field's problems line shows, or null while it shows none.</summary>
    public string? ProblemsOf( string key ) => _rows.GetValueOrDefault( key )?.Problems is { IsVisible: true } problems ? problems.Text : null;

    /// <summary>Issue #587: what a listed field's computed line shows, or null while it shows none.</summary>
    public string? ComputedOf( string key ) => _rows.GetValueOrDefault( key )?.Computed is { IsVisible: true } computed ? computed.Text : null;

    public Button? ResetOf( string key ) => _rows.GetValueOrDefault( key )?.Reset;

    /// <summary>Where a setting's effective value comes from, with the book's CSS the inspector was last given.</summary>
    public PrintSettingStatus StatusOf( string key )
    {
        var definition = PrintSettingRegistry.Find( key )!;
        return PrintSettingStatuses.Of( Profile, definition, _bookStyle, PrintFontStyle.NamesFamily( definition ) ? _fonts.Value : null );
    }

    /// <summary>The paper a paper setting resolves to, as its own orientation setting lays it.</summary>
    internal PaperChoice PaperOf( string key ) =>
        new( PaperCatalog.Resolve( StatusOf( key ).Effective.Value.Text )!, PrintPageSizes.IsLandscape( StatusOf( PrintPageSizes.OrientationKeyOf( key ) ).Effective.Value ) );

    /// <summary>The page the profile prints on, whose paper the book's CSS may state.</summary>
    internal PrintPageSize Page => PrintPageSizes.Trim( Profile, _bookStyle );

    /// <summary>The few sizes a paper menu offers (#415): the favorites, those used last and the common formats.</summary>
    internal IEnumerable<( PaperFormat Format, bool Favorite )> OfferedPapers =>
        PaperCatalog.ShortList( _paperFavorites.Ids, _paperRecents?.Ids ?? [] ).Select( format => ( format, _paperFavorites.Contains( format.Id ) ) );

    /// <summary>What the paper catalog is opened with for a paper setting.</summary>
    internal PaperCatalogRequest PaperRequest( string key, PaperCatalogStart start ) => new( PrintSettingRegistry.Find( key )!, PaperOf( key ), UnitOf( Profile ), _paperFavorites, start );

    /// <summary>Counts a size among those used last, which the paper menus offer.</summary>
    internal void UsePaper( string id ) => _paperRecents?.Use( id );

    /// <summary>
    /// Shows another project's profile, or the same one after the window changed its view of it, keeping the search and the
    /// category. The undo steps belong to the profile shown before, so they are forgotten.
    /// </summary>
    public void Show( PrintProfile profile )
    {
        if ( profile != Profile )
        {
            _history.Clear();
        }

        Profile = profile;
        Render();
    }

    /// <summary>
    /// Takes a profile a command, a ribbon field or the inspector itself changed as one step that undo returns, shows it and
    /// reports it through <see cref="Edited"/>, the one notification of every committed change (TD-78, #625). Changes with
    /// the merge key of the last step, such as the values a ribbon field reports while a person types, extend it; a field's
    /// key is its setting's. A profile equal to the shown one is no step and reports nothing.
    /// </summary>
    public void Change( PrintProfile profile, string description, string? mergeKey = null )
    {
        if ( profile == Profile )
        {
            Render();
            return;
        }

        _history.Record( Profile, profile, description, mergeKey );
        Step( profile );
    }

    /// <summary>Resolves the fields again with what the book's CSS states; without an open book they inherit from the device and the defaults.</summary>
    public void ShowBookStyle( PrintAuthorStyle bookStyle, bool bookOpen )
    {
        _bookStyle = bookStyle;
        _bookOpen = bookOpen;
        Render();
    }

    /// <summary>Returns the profile before the last change; false when there is nothing to undo.</summary>
    public bool UndoChange() => Step( _history.Undo() );

    /// <summary>Repeats the last undone change; false when there is nothing to redo.</summary>
    public bool RedoChange() => Step( _history.Redo() );

    /// <summary>
    /// Lists a category without a search or filter in the way, and shows one of its settings when named, moving the focus
    /// to it unless <paramref name="focus"/> is false.
    /// </summary>
    public void Reveal( PrintSettingCategory category, string? key = null, bool focus = true )
    {
        using ( _showing.Enter() )
        {
            Search.Text = "";
            ModifiedOnly.IsChecked = false;
            SelectCategory( category );
        }

        Render();
        if ( key is null || Editor( key ) is not { } editor )
            return;
        editor.BringIntoView();
        if ( focus )
        {
            FocusTarget( key, editor ).Focus();
        }
    }

    /// <summary>The control that takes the focus of a setting: the main field of an editor made of several.</summary>
    private Control FocusTarget( string key, Control editor ) => PaperPickerOf( key )?.Formats ?? MarginPickerOf( key )?.Presets ?? FileFieldOf( key )?.Path ?? editor;

    /// <summary>The unit a profile measures paper and margins in.</summary>
    internal static PaperUnit UnitOf( PrintProfile profile ) => PaperUnits.Parse( PrintProfiles.Value( profile, UnitKey ).Text ) ?? PaperUnit.Millimeter;

    /// <summary>
    /// Follows the print ribbon that was opened: lists the first of its categories unless one of them is listed already,
    /// the category is kept in place, or a search or filter is narrowing the list.
    /// </summary>
    public void Follow( IReadOnlyList<PrintSettingCategory> categories )
    {
        if ( KeepCategory.IsChecked == true || !Category.IsEnabled || categories.Count == 0 || categories.Contains( ShownCategory ) )
            return;
        SelectCategory( categories[ 0 ] );
        Render();
    }

    private static ViewChoice<PrintSettingCategory>[] CategoryChoices( PrintSettingGroup group ) =>
        [ .. PrintSettingGroups.Categories( group ).Select( category => new ViewChoice<PrintSettingCategory>( category, PrintSettingText.Category( category ) ) ) ];

    /// <summary>Chooses a category and its group in the two pickers without listing anything yet.</summary>
    private void SelectCategory( PrintSettingCategory category )
    {
        using ( _showing.Enter() )
        {
            var group = PrintSettingGroups.Of( category );
            Group.SelectedItem = Group.Items.OfType<ViewChoice<PrintSettingGroup>>().Single( choice => choice.Value == group );
            var choices = CategoryChoices( group );
            Category.ItemsSource = choices;
            Category.SelectedItem = choices.Single( choice => choice.Value == category );
        }
    }

    internal static ToggleButton IconToggle( string glyph, string name )
    {
        var toggle = new ToggleButton
        {
            Content = Glyph( glyph ),
            Classes = { StudioClasses.CommandSurface, StudioClasses.IconCommand }
        };
        Describe( toggle, name );
        return toggle;
    }

    internal static Button IconButton( string glyph, string name )
    {
        var button = new Button
        {
            Content = Glyph( glyph ),
            Classes = { StudioClasses.CommandSurface, StudioClasses.IconCommand }
        };
        Describe( button, name );
        return button;
    }

    /// <summary>Enter moves from the search to the first listed field; Escape clears a search before anything else reacts to it.</summary>
    private void SearchKeyDown( object? sender, KeyEventArgs e )
    {
        if ( e.KeyModifiers != KeyModifiers.None )
            return;
        switch ( e )
        {
            case { Key: Key.Escape } when ListedQuery.Length > 0:
                Search.Text = "";
                e.Handled = true;
                break;
            case { Key: Key.Enter } when _rows.Values.FirstOrDefault() is { } first:
                first.Editor.BringIntoView();
                FocusTarget( first.Definition.Key, first.Editor ).Focus( NavigationMethod.Tab );
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// The undo and redo keys step through the profile's changes while the focus is in the inspector outside a text field,
    /// which keeps its own text undo; they never reach the book's draft history from here.
    /// </summary>
    private void HistoryKeyDown( object? sender, KeyEventArgs e )
    {
        if ( !ShortcutConvention.Current.IsHistoryKey( e.KeyModifiers, e.Key, out var redo ) )
            return;
        e.Handled = true;
        _ = redo ? RedoChange() : UndoChange();
    }

    private bool Step( PrintProfile? profile )
    {
        if ( profile is null )
            return false;
        Profile = profile;
        Render();
        Edited?.Invoke( profile );
        return true;
    }

    /// <summary>
    /// States a value from a field as a person's edit, which switches off a toggle it excludes. A field that only reports the
    /// value it already shows states nothing: text fields report their first text after they are listed. Successive values
    /// of one field are one undoable step. A refused value leaves the profile alone and is explained on the field's own line.
    /// When another listed field's value follows the edit, or the unit they are measured in changed (#416: "custom units"),
    /// the fields are listed again with the focus kept where it was.
    /// </summary>
    private void State( PrintSettingDefinition definition, PrintSettingValue value )
    {
        if ( _showing.Suppressed || !_rows.TryGetValue( definition.Key, out var row ) || row.Shown == value )
            return;
        PrintProfile edited;
        try
        {
            edited = PrintProfiles.Edit( Profile, definition.Key, value );
        }
        catch ( InvalidDataException refused )
        {
            row.State.Text = refused.Message;
            row.State.Classes.Set( StudioClasses.FileError, true );
            return;
        }

        _history.Record( Profile, edited, ControlsText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( definition ) ), definition.Key );
        Profile = edited;
        row.Shown = value;
        if ( definition.Key == UnitKey || _rows.Values.Any( listed => listed != row && StatusOf( listed.Definition.Key ).Effective.Value != listed.Shown ) )
        {
            var focused = row.Editor.IsKeyboardFocusWithin;
            Render();
            if ( focused )
            {
                Editor( definition.Key )?.Focus();
            }
        }
        else
        {
            foreach ( var listed in _rows.Values )
            {
                ShowState( listed );
            }

            if ( PrintPageSizes.SettingKeys.Contains( definition.Key ) )
            {
                // Proportional margins keep their value on another page and have other lengths there (#416).
                foreach ( var margins in _marginPickers.Values )
                {
                    margins.Show();
                }
            }

            ShowStatus();
        }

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
                .ToLookup( definition => definition.Category );
            var rulesListed = narrowed ? RulesMatch( query ) : ShownCategory == PrintSettingCategory.TransformRules;
            _rows.Clear();
            _paperPickers.Clear();
            _marginPickers.Clear();
            _fileFields.Clear();
            _fields.Children.Clear();
            PrintSettingGroup? heading = null;
            foreach ( var category in Enum.GetValues<PrintSettingCategory>() )
            {
                var rules = rulesListed && category == PrintSettingCategory.TransformRules;
                if ( !listed[ category ].Any() && !rules )
                    continue;
                if ( narrowed )
                {
                    ListSection( category, ref heading );
                }

                _fields.Children.AddRange( listed[ category ].Select( Field ) );
                if ( rules )
                {
                    _fields.Children.Add( WrappedText( ControlsText.Format( PrintSetupText.PrintSettingsRulesSummary, Profile.Rules.Length ) ) );
                }
            }

            if ( _fields.Children.Count == 0 )
            {
                _fields.Children.Add( Text( PrintSetupText.PrintSettingsNoMatch, StudioClasses.Muted ) );
            }

            Group.IsEnabled = Category.IsEnabled = !narrowed;
        }

        ShowStatus();
    }

    /// <summary>Heads a found category with its group the first time the group comes up, so that search results read by group.</summary>
    private void ListSection( PrintSettingCategory category, ref PrintSettingGroup? heading )
    {
        var group = PrintSettingGroups.Of( category );
        if ( heading != group )
        {
            heading = group;
            _fields.Children.Add( Heading( PrintSettingText.Group( group ) ) );
        }

        _fields.Children.Add( PropertySection( PrintSettingText.Category( category ) ) );
    }

    /// <summary>
    /// Names the profile, what the book's CSS states and that its pages run from right to left (#618), lists what the profile
    /// keeps without supporting, and offers the resets, undo and redo while they would change something.
    /// </summary>
    private void ShowStatus()
    {
        Status.Text = ControlsText.Format( PrintSetupText.PrintSettingsStored, Profile.Name );
        string[] notApplied = [ .. PrintSettingRegistry.All.Where( definition => !definition.Printed && PrintProfiles.States( Profile, definition.Key ) ).Select( PrintSettingText.Label ) ];
        if ( notApplied.Length > 0 )
        {
            Status.Text += " " + ControlsText.Format( PrintSetupText.PrintSettingsStatesNotApplied, notApplied.Length, string.Join( ", ", notApplied ) );
        }

        string[] fromBook = [ .. PrintSettingStatuses.StatedByBookCss( _bookStyle ).Select( PrintSettingText.Label ) ];
        BookStyle.Text = !_bookOpen ? PrintSetupText.PrintSettingsNoBook
            : fromBook.Length == 0 ? PrintSetupText.PrintSettingsBookCssNone
            : ControlsText.Format( PrintSetupText.PrintSettingsBookCssStates, string.Join( ", ", fromBook ) );
        if ( _bookOpen && _bookStyle.TooLargeStylesheets > 0 )
        {
            BookStyle.Text += " " + ControlsText.Format( PrintSetupText.PrintSettingsBookCssTooLarge, _bookStyle.TooLargeStylesheets, PrintAuthorStyle.MaximumStylesheetLength );
        }

        if ( _bookStyle.Find( PrintMargins.BindingKey ) is not null )
        {
            BookStyle.Text += " " + PrintSetupText.PrintSettingsPagesRightToLeft;
        }

        Findings.Show( Profile );
        ResetCategory.IsEnabled = Category.IsEnabled && StatesAny( [ ShownCategory ] );
        ResetGroup.IsEnabled = Category.IsEnabled && StatesAny( PrintSettingGroups.Categories( ShownGroup ) );
        Describe( ResetCategory, ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Category( ShownCategory ) ) );
        Describe( ResetGroup, ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Group( ShownGroup ) ) );
        Undo.IsEnabled = _history.NextUndo is not null;
        Redo.IsEnabled = _history.NextRedo is not null;
        Describe( Undo, _history.NextUndo is { } undo ? ControlsText.Format( PrintSetupText.PrintSettingsUndoNamed, undo.Description ) : PrintSetupText.PrintSettingsUndo );
        Describe( Redo, _history.NextRedo is { } redo ? ControlsText.Format( PrintSetupText.PrintSettingsRedoNamed, redo.Description ) : PrintSetupText.PrintSettingsRedo );
    }

    /// <summary>Whether the profile states or holds a refused value for a setting of the categories, or a rule where the rule category is among them.</summary>
    private bool StatesAny( IEnumerable<PrintSettingCategory> categories ) => categories.Any( category => category == PrintSettingCategory.TransformRules
        ? !Profile.Rules.IsEmpty
        : PrintSettingRegistry.In( category ).Any( definition => PrintProfiles.Holds( Profile, definition.Key ) ) );

    private static bool Matches( PrintSettingDefinition definition, string query ) => query.Length == 0
        || new[]
        {
            PrintSettingText.Label( definition ), PrintSettingText.Help( definition ), PrintSettingText.Category( definition.Category ),
            PrintSettingText.Group( PrintSettingGroups.Of( definition.Category ) ), definition.Key
        }
            .Any( text => Contains( text, query ) );

    /// <summary>Whether a search lists the transform rules: it names their category or their group, and the filter keeps them while the profile has rules.</summary>
    private bool RulesMatch( string query ) => ( ModifiedOnly.IsChecked != true || !Profile.Rules.IsEmpty )
        && ( Contains( PrintSettingText.Category( PrintSettingCategory.TransformRules ), query ) || Contains( PrintSettingText.Group( PrintSettingGroup.Preparation ), query ) );

    private static bool Contains( string? text, string query ) => text?.Contains( query, StringComparison.CurrentCultureIgnoreCase ) == true;

    private Control Field( PrintSettingDefinition definition )
    {
        var label = PrintSettingText.LabelWithUnit( definition );
        var shown = StatusOf( definition.Key ).Effective.Value;
        var editor = EditorFor( definition, shown );
        editor.Name = "PrintSetting_" + definition.Key;
        Describe( editor, label, PrintSettingText.Help( definition ) );
        var reset = new Button
        {
            Content = Glyph( "undo" ),
            Classes = { StudioClasses.CommandSurface, StudioClasses.IconCommand }
        };
        Describe( reset, ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Label( definition ) ) );
        reset.Click += ( _, _ ) => Change( PrintProfiles.Reset( Profile, definition.Key ), ControlsText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Label( definition ) ) );
        var problems = WrappedText( "" );
        problems.Name = "PrintSettingProblems_" + definition.Key;
        problems.Classes.Add( StudioClasses.FileError );
        var computed = WrappedText( "" );
        computed.Name = "PrintSettingComputed_" + definition.Key;
        computed.Classes.Add( StudioClasses.Muted );
        var row = new Row( definition, editor, Text( "", StudioClasses.Muted ), problems, computed, reset, shown )
        {
            State =
            {
                TextWrapping = TextWrapping.Wrap
            }
        };
        _rows[ definition.Key ] = row;
        ShowState( row );
        var line = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children = { editor }
        };
        Place( line, reset, 0, 1 );
        var field = new StackPanel
        {
            Classes = { StudioClasses.PrintSetting }
        };
        if ( definition.Kind != PrintSettingKind.Toggle )
        {
            // A long label such as the exact line height wraps at the inspector width instead of being cut off (#587, #689).
            field.Children.Add( WrappedText( label ) );
        }

        field.Children.Add( line );
        field.Children.Add( row.State );
        field.Children.Add( row.Computed );
        field.Children.Add( row.Problems );
        if ( PrintSettingText.Help( definition ) is not { } help )
            return field;
        var explained = WrappedText( help );
        explained.Classes.Add( StudioClasses.Muted );
        field.Children.Add( explained );
        return field;
    }

    private Control EditorFor( PrintSettingDefinition definition, PrintSettingValue value )
    {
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
                    HorizontalAlignment = HorizontalAlignment.Stretch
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
                return ChoiceBox( definition, ChoicesOf( definition, value ), value );
            case PrintSettingKind.Device:
                var input = definition.Key == DeviceProfileCatalog.InputSettingKey;
                var devices = input ? DeviceProfileCatalog.Inputs : DeviceProfileCatalog.Outputs;
                return ChoiceBox( definition, devices.Select( device => new ViewChoice<string>( device.Id, PrintSettingText.Device( device, input ) ) ), value );
            case PrintSettingKind.Paper:
                var paper = new PaperPicker( value.Text,
                    UnitOf( Profile ),
                    _paperFavorites,
                    stated =>
                    {
                        State( definition, stated );
                        UsePaper( stated.Text );
                    } );
                _paperPickers[ definition.Key ] = paper;
                return paper.Root;
            case PrintSettingKind.Margins:
                var margins = new MarginPicker( value.Text, UnitOf( Profile ), () => Page, stated => State( definition, stated ) );
                _marginPickers[ definition.Key ] = margins;
                return margins.Root;
            case PrintSettingKind.File:
                var file = new PrintFileField( definition, value.Text, _pickImage, stated => State( definition, stated ), Profile.EffectiveEmbeddedCover );
                Describe( file.Path, PrintSettingText.LabelWithUnit( definition ), PrintSettingText.Help( definition ) );
                _fileFields[ definition.Key ] = file;
                return file.Root;
            case PrintSettingKind.Text:
            case PrintSettingKind.LongText:
            default:
                break;
        }

        // Every other kind is edited as the text the profile writes.
        var text = new TextBox
        {
            Text = value.Text,
            AcceptsReturn = definition.Kind == PrintSettingKind.LongText,
            TextWrapping = definition.Kind == PrintSettingKind.LongText ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MaxLength = PrintSettingDefinition.MaximumTextLength
        };
        if ( definition.Kind == PrintSettingKind.LongText )
        {
            text.Classes.Add( StudioClasses.PrintSettingLong );
        }

        text.TextChanged += ( _, _ ) => State( definition, PrintSettingValue.Of( text.Text ?? "" ) );
        return text;
    }

    /// <summary>
    /// The choices a choice field offers: its listed choices and, for an open choice of font families (#592), every family the
    /// print finds installed, then the stated value where nothing lists it, so the field always shows what the profile states.
    /// </summary>
    private IEnumerable<ViewChoice<string>> ChoicesOf( PrintSettingDefinition definition, PrintSettingValue value )
    {
        var listed = definition.Choices.Select( choice => new ViewChoice<string>( choice, PrintSettingText.Choice( definition, choice ) ) );
        if ( !definition.OpenChoices )
            return listed;
        var installed = PrintFontStyle.NamesFamily( definition ) ? _fonts.Value.Families : [];
        return listed
            .Concat( installed.Select( family => new ViewChoice<string>( family, family ) ) )
            .Append( new( value.Text, value.Text ) )
            .DistinctBy( choice => choice.Value, StringComparer.Ordinal );
    }

    private ComboBox ChoiceBox( PrintSettingDefinition definition, IEnumerable<ViewChoice<string>> options, PrintSettingValue value )
    {
        var choices = options.ToArray();
        var choice = new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.FirstOrDefault( option => option.Value == value.Text ),
            HorizontalAlignment = HorizontalAlignment.Stretch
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

    /// <summary>
    /// Says where the row's value comes from, resolved with the book's CSS, and gives the same words to assistive
    /// technology as the editor's status, followed by what the print makes of the value (#587) and what it takes no part of
    /// in it. The reset is offered while the profile states the setting or holds a refused value for it.
    /// </summary>
    private void ShowState( Row row )
    {
        var status = StatusOf( row.Definition.Key );
        row.State.Classes.Set( StudioClasses.FileError, false );
        row.State.Text = row.Definition.Key == PrintFrontMatter.CoverFileKey && Profile.EffectiveEmbeddedCover is { } embedded
            ? ControlsText.Format( PrintSetupText.PrintCoverEmbedded, embedded.Name )
            : PrintSettingText.Status( status );
        string[] computed = [ .. PrintSettingText.Computed( status ) ];
        row.Computed.Text = string.Join( Environment.NewLine, computed );
        row.Computed.IsVisible = computed.Length > 0;
        row.Problems.Text = string.Join( Environment.NewLine, status.Problems );
        row.Problems.IsVisible = !status.Problems.IsEmpty;
        AutomationProperties.SetItemStatus( row.Editor, computed.Concat( status.Problems ).Aggregate( row.State.Text, ( text, part ) => ControlsText.Format( ControlsText.TwoPartDetail, text, part ) ) );
        row.Reset.IsEnabled = PrintProfiles.Holds( Profile, row.Definition.Key );
    }
}
