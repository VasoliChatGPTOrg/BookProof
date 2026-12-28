using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #442 (five new Print ribbons; native V17 visual groups, fixed compact icon grids, no hidden permanent UI;
    // test width 480-1440 DIP and tooltips): placed by c9c6ed9a, now drawn from the Core layout of each PrintSettingGroup.
    // Every command keeps its stable ID and is placed, nothing runs past the ribbon at any width, and a command that needs
    // the missing print engine, preview or rule editor is disabled and says why instead of opening a notice or pretending.
    [ AvaloniaFact( DisplayName = "The Print workspace shows the five print ribbons from the setting groups with every print command placed, fitted from 480 to 1440 DIP, and the engine's commands say why they wait" ) ]
    public void PrintRibbons()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        // #700 and #442 (5d4d26fc): the desktop resolves the shared captions even before activating the Print layout.
        Assert.True( FullStudioModules.Modules.OfType<PrintSetupModule>().Count() == 1 && UiText.Lookup( "PrintTabPageLayout" ) == PrintSetupText.PrintTabPageLayout,
            "The desktop cannot resolve the print setup catalog" );
        Assert.False( Shown().Intersect( PrintRibbonTabs ).Any(), "The Edit workspace shows a print ribbon" );

        Execute( studio, "workspace-print" );
        studio.UpdateLayout();
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Print && Shown().SequenceEqual( [ StudioRibbonTab.Home, .. PrintRibbonTabs, StudioRibbonTab.View ] )
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.PageLayout ),
            "Print does not open on Page Layout with its five ribbons and View: " + string.Join( ", ", Shown() ) );
        Assert.True( studio.Ribbon.Items.OfType<TabItem>().Where( tab => PrintRibbonTabs.Contains( ( StudioRibbonTab ) tab.Tag! ) ).Select( tab => tab.Header )
                .SequenceEqual( Enum.GetValues<PrintSettingGroup>().Select( PrintSettingText.Group ) ),
            "The print ribbons are not named after their setting groups" );

        // Every catalog command is placed, every placed print control is in the catalog, and nothing is cut off at any width.
        var catalog = PrintRibbonCommands.Create();
        var placed = new HashSet<string>( StringComparer.Ordinal );
        var faults = new List<string>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            placed.UnionWith( RibbonGroupFaultsAt( studio, width, PrintRibbonTabs.Contains, control => control.Tag is string id && id.StartsWith( "print-", StringComparison.Ordinal ), true, faults )
                .Select( control => ( string ) control.Tag! ) );
        }

        Assert.True( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Assert.True( placed.SetEquals( catalog.Select( command => command.Id ) ),
            "Placed and catalogued print commands differ: " + string.Join( ", ", catalog.Select( command => command.Id ).Except( placed ).Concat( placed.Except( catalog.Select( command => command.Id ) ) ) ) );
        Assert.True( catalog.Select( command => command.Title ).Distinct().Count() == catalog.Length && catalog.Select( command => command.Id ).SequenceEqual( PrintModel.PrintRibbons.Commands.Select( command => command.Id ) ),
            "Two print commands share a title, or the interface catalog differs from the print model commands" );

        // Issue #442 (disabled commands state their missing prerequisite; no fake effects), changing this check of 5d4d26fc: it followed the
        // commands that waited for a part of the application. The rule editors (#454, #455, #456), the preview (#446), the PDF, its preflight and
        // its report (#418, #461), the comparison (#591) and the changes of the preparation (#427) left that list as they were built, and
        // with a printer (#418) so did Print, the last one. Every print command is available over an open revision, except the two that wait
        // for a state of the project, which their own checks cover, and Print is found by its title.
        ResizeStudio( studio, 1440 );
        var document = catalog.Single( entry => entry.Id == "print-document" );
        Assert.True( studio.CommandUnavailable( document.Id ) is null && studio.Commands[ document.Id ].All( control => control.IsEnabled )
            && studio.SearchCommandsFor( document.Title ).Any( match => match.Id == document.Id && match.Category == UiText.PrintCategory && match.DisabledReason is null ),
            "Print is not available, or is not found by its title" );

        Assert.True( studio.State.PrintProfile is null && !studio.OwnedWindows.Any() && Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ),
            "Showing the print ribbons changed the profile, the book or a draft" );

        // Leaving Print takes its ribbons out of the header again.
        Execute( studio, "workspace-edit" );
        Assert.True( !Shown().Intersect( PrintRibbonTabs ).Any() && Shown().Contains( StudioRibbonTab.Home ), "The print ribbons stayed in the Edit workspace" );
        studio.CloseTestSession();
        return;
        StudioRibbonTab[] Shown() => ShownRibbonTabs( studio );
    }

    // Issue #442 (direct access to common settings, advanced settings via inspector; consistent units/current values):
    // the settings V17 edits in the ribbon are compact fields bound to the same registry key as the inspector's field, so a
    // field edit is a step of the inspector's profile history that undo and redo return, an inspector edit shows in the
    // field, successive values of one field form one step, and only the project's profile changes, never the book or a draft.
    [ AvaloniaFact( DisplayName = "Each print ribbon's fields and commands edit the inspector's profile in one undoable step each, show the resolved value with its unit and leave the book unchanged" ) ]
    public void PrintRibbonFields()
    {
        var ( studio, booksPreserved, _, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        var panel = studio.PrintSettings;
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print" );

        // The fields show the resolved value of their setting, say where it comes from and carry the setting's unit.
        var gutter = Field<NumericUpDown>( "print-gutter" );
        var gutterSetting = PrintSettingRegistry.Find( "gutter" )!;
        Assert.True( gutter.Value == gutterSetting.Default.Number && gutter.Minimum == gutterSetting.Minimum && gutter.Maximum == gutterSetting.Maximum
            && AutomationProperties.GetItemStatus( gutter ) == PrintSettingText.Status( panel.StatusOf( "gutter" ) )
            && ( ( StackPanel ) gutter.Parent! ).Children.OfType<TextBlock>().Any( unit => unit.Text == gutterSetting.Unit )
            && Equals( ToolTip.GetTip( gutter ), UiText.Format( ControlsText.TwoPartDetail, PrintSettingText.LabelWithUnit( gutterSetting ), PrintSettingText.Status( panel.StatusOf( "gutter" ) ) ) ),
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
            Assert.True( textEnd <= glyphStart + 0.5, id + " puts its longest choice under the drop-down button: it ends at " + textEnd + ", the button starts at " + glyphStart );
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
            Assert.True( Stored( key ) == value && panel.Profile == PrintProfiles.Set( before, key, value ) && PrintProfiles.Value( panel.Profile, key ) == value
                && AutomationProperties.GetName( panel.Undo ) == UndoName( key ) && Untouched(),
                id + " did not state " + value + " in the project's profile as one inspector step" );
            Assert.True( panel.UndoChange() && panel.Profile == before && PrintFieldShows( studio, id, panel.StatusOf( key ).Effective.Value ) && panel.Undo.IsEnabled == steps,
                "Undo did not return the profile before " + id + " in one step" );
            Assert.True( panel.RedoChange() && Stored( key ) == value && PrintFieldShows( studio, id, value ), "Redo did not repeat " + id );
        }

        // An edit in the inspector shows in the ribbon field of the same setting.
        ( ( NumericUpDown ) panel.Editor( "gutter" )! ).Value = 12m;
        Assert.True( gutter.Value == 12m && Stored( "gutter" ).Number == 12m, "The ribbon's gutter field does not follow the inspector" );

        // The toggle, choice and profile commands of the ribbons change the profile through the same history.
        foreach ( var ( id, key ) in new[]
        {
            ( "print-hyphenation", "hyphenation" ), ( "print-align-center", "align" ), ( "print-crop-marks", "cropMarks" ), ( "print-heuristics-enable", "heuristics" ), ( "print-metadata-page", "metaPage" )
        } )
        {
            var before = panel.Profile;
            Execute( studio, id );
            Assert.True( panel.Profile != before && studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked == true ) && AutomationProperties.GetName( panel.Undo ) == UndoName( key ),
                id + " did not change the profile as one step" );
            Assert.True( panel.UndoChange() && panel.Profile == before && studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked != true ), "Undo did not take back " + id );
        }

        // The size steps start from the size the field shows, which may come from the book's CSS.
        var sized = panel.Profile;
        var size = Field<NumericUpDown>( "print-font-size" ).Value;
        Execute( studio, "print-font-grow" );
        Assert.True( Field<NumericUpDown>( "print-font-size" ).Value == size + .5m && Stored( "size" ).Number == size + .5m && panel.UndoChange() && panel.Profile == sized
            && Field<NumericUpDown>( "print-font-size" ).Value == size,
            "The font size step did not show in the size field or was not undone" );

        // A field's command run from elsewhere reveals the same setting in the inspector without stating anything.
        var revealed = panel.Profile;
        Execute( studio, "print-copies" );
        Assert.True( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.Editor( "copies" ) is NumericUpDown && panel.Profile == revealed, "The copies command did not reveal its setting" );
        ClosePrintSession( studio, Untouched, "A print ribbon" );
        return;

        bool Untouched() => PrintSessionUntouched( studio, draft, booksPreserved );

        PrintSettingValue Stored( string key ) => PrintProfiles.Value( PrintProfileFile.Parse( studio.State.PrintProfile! ), key );

        T Field<T>( string id ) where T : Control => studio.Commands[ id ].OfType<T>().Single();

        string UndoName( string key ) => UiText.Format( PrintSetupText.PrintSettingsUndoNamed, UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( PrintSettingRegistry.Find( key )! ) ) );
    }

    /// <summary>Gives a print ribbon field a value as a person would: a typed number or a chosen entry.</summary>
    private static void SetPrintField( StudioWindow studio, string id, PrintSettingValue value )
    {
        foreach ( var editor in studio.Commands[ id ] )
        {
            switch ( editor )
            {
                case NumericUpDown number:
                    number.Value = value.Number;
                    break;
                case ComboBox choice:
                    choice.SelectedItem = choice.Items.OfType<ViewChoice<string>>().Single( option => option.Value == value.Text );
                    break;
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
