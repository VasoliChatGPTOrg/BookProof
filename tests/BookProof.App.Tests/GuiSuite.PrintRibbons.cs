using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private static readonly StudioRibbonTab[] PrintRibbonTabs =
        [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput ];

    // Issue #442 (five new Print ribbons; native V17 visual groups, fixed compact icon grids, no hidden permanent UI;
    // test width 480-1440 DIP and tooltips): placed by c9c6ed9a, now drawn from the Core layout of each PrintSettingGroup.
    // Every command keeps its stable ID and is placed, nothing runs past the ribbon at any width, and a command that needs
    // the missing print engine, preview or rule editor is disabled and says why instead of opening a notice or pretending.
    private void PrintRibbons() => Test( "The Print workspace shows the five print ribbons from the setting groups with every print command placed, fitted from 480 to 1440 DIP, and the engine's commands say why they wait",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        Check( !Shown().Intersect( PrintRibbonTabs ).Any(), "The Edit workspace shows a print ribbon" );

        Execute( studio, "workspace-print" );
        studio.UpdateLayout();
        Check( studio.State.ActiveWorkspace == WorkspaceKind.Print && Shown().SequenceEqual( [ .. PrintRibbonTabs, StudioRibbonTab.View ] )
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.PageLayout ),
            "Print does not open on Page Layout with its five ribbons and View: " + string.Join( ", ", Shown() ) );
        Check( studio.Ribbon.Items.OfType<TabItem>().Where( tab => PrintRibbonTabs.Contains( ( StudioRibbonTab ) tab.Tag! ) ).Select( tab => tab.Header )
                .SequenceEqual( Enum.GetValues<PrintSettingGroup>().Select( PrintSettingText.Group ) ),
            "The print ribbons are not named after their setting groups" );

        // Every catalog command is placed, every placed print control is in the catalog, and nothing is cut off at any width.
        var catalog = PrintRibbonCommands.Create();
        var placed = new HashSet<string>( StringComparer.Ordinal );
        var faults = new List<string>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            foreach ( var ( tab, group ) in RibbonGroupsAt( studio, width ).Where( entry => PrintRibbonTabs.Contains( entry.Tab ) ) )
            {
                var where = $"{tab}/{AutomationProperties.GetName( group )} at {width}";
                var strip = ( RibbonStrip ) group.Parent!;
                if ( group.IsVisible && group.Bounds.Right > strip.Bounds.Width + 0.5 )
                {
                    faults.Add( where + " runs past the ribbon" );
                }

                var controls = group.GetLogicalDescendants().OfType<Control>().Where( control => control.Tag is string id && id.StartsWith( "print-", StringComparison.Ordinal ) ).ToArray();
                placed.UnionWith( controls.Select( control => ( string ) control.Tag! ) );
                faults.AddRange( controls.Where( control => string.IsNullOrWhiteSpace( AutomationProperties.GetName( control ) ) || ToolTip.GetTip( control ) is null )
                    .Select( control => where + ": " + control.Tag + " has no accessible name or tooltip" ) );
                faults.AddRange( SharedGlyphs( controls.OfType<Button>().Where( button => button.Classes.Contains( "studio-icon-command" ) ) ).Select( same => where + ": one glyph for " + same ) );
            }
        }

        Check( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Check( placed.SetEquals( catalog.Select( command => command.Id ) ),
            "Placed and catalogued print commands differ: " + string.Join( ", ", catalog.Select( command => command.Id ).Except( placed ).Concat( placed.Except( catalog.Select( command => command.Id ) ) ) ) );
        Check( catalog.Select( command => command.Title ).Distinct().Count() == catalog.Length && catalog.Select( command => command.Id ).SequenceEqual( Vipl.BookProof.Core.PrintRibbons.Commands.Select( command => command.Id ) ),
            "Two print commands share a title, or the interface catalog differs from the Core commands" );

        // A command whose feature does not exist yet is disabled, says what it waits for and which issue builds it, wherever it
        // is found, and running it changes nothing.
        ResizeStudio( studio, 1440 );
        var waiting = catalog.Where( command => command.Binding.Action == PrintRibbonAction.Unavailable ).ToArray();
        Check( waiting.Length > 0 && waiting.All( command => command.Waiting!.Contains( "#" + command.Issue, StringComparison.Ordinal ) && command.Waiting.Contains( command.Title, StringComparison.Ordinal ) )
            && catalog.Except( waiting ).All( command => command.Waiting is null ),
            "A waiting print command does not name what it waits for and its issue" );
        foreach ( var command in waiting )
        {
            Check( studio.CommandUnavailable( command.Id ) == command.Waiting
                && studio.Commands[ command.Id ].All( control => !control.IsEnabled && Equals( ToolTip.GetTip( control ), command.Waiting ) && ToolTip.GetShowOnDisabled( control ) ),
                command.Id + " is not disabled with its reason" );
        }

        // Issue #454 (Transform rules Text tab): Add rule opens the text rule editor now, so the CSS rules command stands for the
        // rule kinds that still wait; 5d4d26fc (#442) checked Add rule here.
        // Issue #455 (Transform rules CSS tab): the CSS rule editor exists too, so the HTML rules command (#456) now stands for
        // the rule kinds that still wait.
        // Issue #456 (Transform rules HTML tab): every rule kind has its editor now, so no rule command waits; Compare changes
        // (waits for the print engine, #454) takes the place of the Preparation-ribbon example of a waiting command.
        // Issue #446 (print preview controls): the preview exists, so Fit page changes its view and no longer waits; Before
        // and after (print-compare, which waits for the comparison of prints) takes its place as the Preview-group example.
        // Issues #418 and #461 (PDF export, preflight): Export PDF and Preflight work on the print now and no longer wait;
        // Print (print-document, which waits for a printer) takes their place as the Print Output example.
        // Issue #442 (disabled commands state their missing prerequisite; no fake effects): Before and after waits for the
        // comparison of prints (#591), and Compare changes and Inspect changes wait for an output-only preparation, which the
        // print does not apply yet (#454), so each of the four waiting commands says so in search and the status.
        foreach ( var id in new[]
        {
            "print-document", "print-compare", "print-compare-changes", "print-inspect-changes"
        } )
        {
            var command = catalog.Single( entry => entry.Id == id );
            Check( studio.SearchCommandsFor( command.Title ).Any( match => match.Id == id && match.Category == UiText.PrintCategory && match.DisabledReason == command.Waiting ), id + " is not found by its title with its reason" );
            Execute( studio, id );
            Check( studio.GlobalStatus.Text == command.Waiting && !studio.OwnedWindows.Any(), id + " did more than say why it waits: " + studio.GlobalStatus.Text );
        }

        Check( studio.State.PrintProfile is null && Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ),
            "A waiting print command changed the profile, the book or a draft" );

        // Leaving Print takes its ribbons out of the header again.
        Execute( studio, "workspace-edit" );
        Check( !Shown().Intersect( PrintRibbonTabs ).Any() && Shown().Contains( StudioRibbonTab.Home ), "The print ribbons stayed in the Edit workspace" );
        studio.CloseTestSession();
        return;
        StudioRibbonTab[] Shown() => [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() ];
    } );

    // Issue #442 (direct access to common settings, advanced settings via inspector; consistent units/current values):
    // the settings V17 edits in the ribbon are compact fields bound to the same registry key as the inspector's field, so a
    // field edit is a step of the inspector's profile history that undo and redo return, an inspector edit shows in the
    // field, successive values of one field form one step, and only the project's profile changes, never the book or a draft.
    private void PrintRibbonFields() => Test( "Each print ribbon's fields and commands edit the inspector's profile in one undoable step each, show the resolved value with its unit and leave the book unchanged",
        () =>
    {
        var ( studio, booksPreserved, _, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        var panel = studio.PrintSettings;
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print" );

        // The fields show the resolved value of their setting, say where it comes from and carry the setting's unit.
        var gutter = Field<NumericUpDown>( "print-gutter" );
        var gutterSetting = PrintSettingRegistry.Find( "gutter" )!;
        Check( gutter.Value == gutterSetting.Default.Number && gutter.Minimum == gutterSetting.Minimum && gutter.Maximum == gutterSetting.Maximum
            && AutomationProperties.GetItemStatus( gutter ) == PrintSettingText.Status( panel.StatusOf( "gutter" ) )
            && ( ( StackPanel ) gutter.Parent! ).Children.OfType<TextBlock>().Any( unit => unit.Text == gutterSetting.Unit )
            && Equals( ToolTip.GetTip( gutter ), UiText.Format( UiText.TwoPartDetail, PrintSettingText.LabelWithUnit( gutterSetting ), PrintSettingText.Status( panel.StatusOf( "gutter" ) ) ) ),
            "The gutter field does not show its resolved value, status and unit" );

        // A choice field is as wide as its longest translated choice, measured in the font of the text it shows, so that no
        // choice runs under the drop-down button and choosing another one does not move the ribbon.
        SelectRibbonPage( studio, StudioRibbonTab.BookMatter );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        foreach ( var id in new[] { "print-cover-mode", "print-toc-placement", "print-header", "print-footer" } )
        {
            var choice = Field<ComboBox>( id );
            var shown = choice.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Text == ( choice.SelectedItem as ViewChoice<string> )?.Caption );
            var glyph = choice.GetVisualDescendants().OfType<Control>().Single( part => part.Name == "DropDownGlyph" );

            var textEnd = shown.TranslatePoint( new Point( choice.Items.OfType<ViewChoice<string>>().Max( Measured ), 0 ), choice )!.Value.X;
            var glyphStart = glyph.TranslatePoint( new Point( 0, 0 ), choice )!.Value.X;
            Check( textEnd <= glyphStart + 0.5, id + " puts its longest choice under the drop-down button: it ends at " + textEnd + ", the button starts at " + glyphStart );
            continue;

            double Measured( ViewChoice<string> option )
            {
                var text = new TextBlock
                {
                    Text = option.Caption,
                    FontSize = shown.FontSize,
                    FontFamily = shown.FontFamily,
                    FontWeight = shown.FontWeight
                };
                text.Measure( Size.Infinity );
                return text.DesiredSize.Width;
            }
        }

        SelectRibbonPage( studio, StudioRibbonTab.PageLayout );

        // One field of each ribbon edits its setting; typing successive values is one step, and undo and redo walk it.
        ( string Id, string Key, PrintSettingValue Value )[] edits =
        [
            ( "print-gutter", "gutter", PrintSettingValue.Of( 7.5m ) ),
            ( "print-font-family", "font", PrintSettingValue.Of( "Verdana" ) ),
            ( "print-punctuation", "punctuation", PrintSettingValue.Of( "smart-punctuation" ) ),
            ( "print-cover-mode", "coverMode", PrintSettingValue.Of( "omit" ) ),
            ( "print-copies", "copies", PrintSettingValue.Of( 3m ) )
        ];
        foreach ( var ( id, key, value ) in edits )
        {
            var before = panel.Profile;
            var steps = panel.Undo.IsEnabled;
            SetPrintField( studio, id, value.Kind == PrintValueKind.Number ? PrintSettingValue.Of( value.Number - 1 ) : value );
            SetPrintField( studio, id, value );
            Check( Stored( key ) == value && panel.Profile == PrintProfiles.Set( before, key, value ) && PrintProfiles.Value( panel.Profile, key ) == value
                && AutomationProperties.GetName( panel.Undo ) == UndoName( key ) && Untouched(),
                id + " did not state " + value + " in the project's profile as one inspector step" );
            Check( panel.UndoChange() && panel.Profile == before && PrintFieldShows( studio, id, panel.StatusOf( key ).Effective.Value ) && panel.Undo.IsEnabled == steps,
                "Undo did not return the profile before " + id + " in one step" );
            Check( panel.RedoChange() && Stored( key ) == value && PrintFieldShows( studio, id, value ), "Redo did not repeat " + id );
        }

        // An edit in the inspector shows in the ribbon field of the same setting.
        ( ( NumericUpDown ) panel.Editor( "gutter" )! ).Value = 12m;
        Check( gutter.Value == 12m && Stored( "gutter" ).Number == 12m, "The ribbon's gutter field does not follow the inspector" );

        // The toggle, choice and profile commands of the ribbons change the profile through the same history.
        foreach ( var ( id, key ) in new[]
        {
            ( "print-hyphenation", "hyphenation" ), ( "print-align-center", "align" ), ( "print-crop-marks", "cropMarks" ), ( "print-heuristics-enable", "heuristics" ), ( "print-metadata-page", "metaPage" )
        } )
        {
            var before = panel.Profile;
            Execute( studio, id );
            Check( panel.Profile != before && studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked == true ) && AutomationProperties.GetName( panel.Undo ) == UndoName( key ),
                id + " did not change the profile as one step" );
            Check( panel.UndoChange() && panel.Profile == before && studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked != true ), "Undo did not take back " + id );
        }

        // The size steps start from the size the field shows, which may come from the book's CSS.
        var sized = panel.Profile;
        var size = Field<NumericUpDown>( "print-font-size" ).Value;
        Execute( studio, "print-font-grow" );
        Check( Field<NumericUpDown>( "print-font-size" ).Value == size + .5m && Stored( "size" ).Number == size + .5m && panel.UndoChange() && panel.Profile == sized
            && Field<NumericUpDown>( "print-font-size" ).Value == size,
            "The font size step did not show in the size field or was not undone" );

        // A field's command run from elsewhere reveals the same setting in the inspector without stating anything.
        var revealed = panel.Profile;
        Execute( studio, "print-copies" );
        Check( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.Editor( "copies" ) is NumericUpDown && panel.Profile == revealed, "The copies command did not reveal its setting" );
        ClosePrintSession( studio, Untouched, "A print ribbon" );
        return;

        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();

        PrintSettingValue Stored( string key ) => PrintProfiles.Value( PrintProfileFile.Parse( studio.State.PrintProfile! ), key );

        T Field<T>( string id ) where T : Control => studio.Commands[ id ].OfType<T>().Single();

        string UndoName( string key ) => UiText.Format( UiText.PrintSettingsUndoNamed, UiText.Format( UiText.PrintSettingsChangeField, PrintSettingText.Label( PrintSettingRegistry.Find( key )! ) ) );
    } );

    /// <summary>Gives a print ribbon field a value as a person would: a typed number or a chosen entry.</summary>
    private static void SetPrintField( StudioWindow studio, string id, PrintSettingValue value )
    {
        foreach ( var editor in studio.Commands[ id ] )
        {
            if ( editor is NumericUpDown number )
            {
                number.Value = value.Number;
            }
            else if ( editor is ComboBox choice )
            {
                choice.SelectedItem = choice.Items.OfType<ViewChoice<string>>().Single( option => option.Value == value.Text );
            }
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static bool PrintFieldShows( StudioWindow studio, string id, PrintSettingValue value ) => studio.Commands[ id ].All( editor => editor switch
    {
        NumericUpDown number => number.Value == value.Number,
        ComboBox choice => ( choice.SelectedItem as ViewChoice<string> )?.Value == value.Text,
        _ => true
    } );
}
