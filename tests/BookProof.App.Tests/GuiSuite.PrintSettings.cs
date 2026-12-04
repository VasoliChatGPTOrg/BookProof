using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void PrintSettingsInspector() => Test( "The print settings inspector lists every setting by category, searches, filters and resets them, mirrors the ribbon commands and keeps the profile with the project only",
        () =>
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        var panel = studio.PrintSettings;
        var tabs = Find<TabControl>( studio, "StudioInspectorTabs" );
        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();
        PrintSettingValue Value( string key ) => PrintProfiles.Value( PrintProfileFile.Parse( studio.State.PrintProfile! ), key );
        bool Checked( string id ) => studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked == true );
        void OpenRibbon( StudioRibbonTab opened ) => studio.Ribbon.SelectedItem = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, opened ) );
        TabItem PrintTab() => tabs.Items.OfType<TabItem>().Single( tab => tab.Tag is InspectorTab.Print );

        // The Print tab is offered by the Print workspace only, so the other workspaces keep their three inspector tabs.
        Check( !PrintTab().IsVisible, "The Print inspector tab is offered outside the Print workspace" );
        Execute( studio, "workspace-print" );
        Check( PrintTab().IsVisible, "The Print workspace does not offer its inspector tab" );

        // Every category lists exactly its registry settings; nothing is stated yet and the project carries no profile.
        Check( studio.State.PrintProfile is null && panel.Profile.Values.Count == 0,
            "A new project already states print settings: " + studio.State.PrintProfile + " / " + string.Join( ", ", panel.Profile.Values.Keys ) );
        foreach ( var category in Enum.GetValues<PrintSettingCategory>() )
        {
            panel.Reveal( category );
            Check( panel.ShownCategory == category && panel.ShownKeys.SequenceEqual( PrintSettingRegistry.In( category ).Select( definition => definition.Key ) ), category + " does not list its settings" );
        }

        // The inspector follows the print ribbon that is opened, keeps a category of that ribbon chosen by hand, and stays put while pinned.
        OpenRibbon( StudioRibbonTab.Typesetting );
        Check( panel.ShownCategory == PrintSettingCategory.Fonts, "The inspector did not follow the Typography ribbon: " + panel.ShownCategory );
        panel.Reveal( PrintSettingCategory.Css );
        OpenRibbon( StudioRibbonTab.View );
        OpenRibbon( StudioRibbonTab.Typesetting );
        Check( panel.ShownCategory == PrintSettingCategory.Css, "A category of the open ribbon was replaced: " + panel.ShownCategory );
        Find<ToggleButton>( studio, "StudioPrintSettingsKeepCategory" ).IsChecked = true;
        OpenRibbon( StudioRibbonTab.PrintOutput );
        Check( panel.ShownCategory == PrintSettingCategory.Css, "A kept category followed the ribbon" );
        Find<ToggleButton>( studio, "StudioPrintSettingsKeepCategory" ).IsChecked = false;
        OpenRibbon( StudioRibbonTab.PageLayout );
        Check( panel.ShownCategory == PrintSettingCategory.PageSetup, "The inspector did not return to Page setup: " + panel.ShownCategory );

        // A ribbon command reveals its setting in the inspector and moves the focus there without stating anything.
        Execute( studio, "print-gutter" );
        Dispatcher.UIThread.RunJobs();
        Check( Equals( ( tabs.SelectedItem as TabItem )?.Tag, InspectorTab.Print ) && panel.ShownCategory == PrintSettingCategory.PageSetup && panel.Editor( "gutter" ) is NumericUpDown
            && studio.State.PrintProfile is null && studio.GlobalStatus.Text == UiText.Format( UiText.PrintSettingRevealed, PrintSettingText.Label( PrintSettingRegistry.Find( "gutter" )! ) ),
            "The gutter command did not reveal its setting: " + studio.GlobalStatus.Text );

        // A typed value is stored with the project, shown as changed and resettable; the books and the draft stay as they were.
        ( ( NumericUpDown ) panel.Editor( "gutter" )! ).Value = 7.5m;
        Check( Value( "gutter" ).Number == 7.5m && panel.StateOf( "gutter" ) == UiText.Format( UiText.PrintSettingStateChanged, PrintSettingText.Value( PrintSettingRegistry.Find( "gutter" )!, PrintSettingRegistry.Find( "gutter" )!.Default ) )
            && panel.ResetOf( "gutter" )!.IsEnabled && Find<Button>( studio, "StudioPrintSettingsResetCategory" ).IsEnabled && Untouched(),
            "The typed gutter was not stored as a changed setting: " + panel.StateOf( "gutter" ) );

        // Toggle and choice commands state their setting, show it as checked and say that it is stored rather than applied.
        Execute( studio, "print-hyphenation" );
        Check( Value( "hyphenation" ).Flag && Checked( "print-hyphenation" )
            && studio.GlobalStatus.Text == UiText.Format( UiText.PrintSettingStored, PrintSettingText.Label( PrintSettingRegistry.Find( "hyphenation" )! ), UiText.PrintSettingOn ),
            "The hyphenation command did not store its toggle: " + studio.GlobalStatus.Text );
        Execute( studio, "print-align-center" );
        Check( Value( "align" ).Text == "center" && Checked( "print-align-center" ) && !Checked( "print-align-justify" ), "The alignment command did not state its choice" );
        Execute( studio, "print-font-grow", "print-font-grow", "print-font-shrink" );
        Check( Value( "size" ).Number == PrintSettingRegistry.Find( "size" )!.Default.Number + .5m, "The font size commands did not step the base size" );

        // The search looks across categories; the modified filter keeps only what differs from the defaults.
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = PrintSettingText.Label( PrintSettingRegistry.Find( "gutter" )! );
        Dispatcher.UIThread.RunJobs();
        Check( panel.ShownKeys.Contains( "gutter" ) && panel.ShownKeys.Count < PrintSettingRegistry.In( PrintSettingCategory.PageSetup ).Count() && !Find<ComboBox>( studio, "StudioPrintSettingsCategory" ).IsEnabled,
            "The search did not narrow the list" );
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = "";
        Dispatcher.UIThread.RunJobs();
        Find<ToggleButton>( studio, "StudioPrintSettingsModifiedOnly" ).IsChecked = true;
        Check( panel.ShownKeys.Order().SequenceEqual( new[] { "align", "gutter", "hyphenation", "size" } ), "The modified filter lists " + string.Join( ", ", panel.ShownKeys ) );
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = "no setting is called this";
        Dispatcher.UIThread.RunJobs();
        Check( panel.ShownKeys.Count == 0, "A search without a match still lists settings" );

        // Resetting one field and then its category returns them to inheriting; other categories keep their values.
        panel.Reveal( PrintSettingCategory.PageSetup );
        panel.ResetOf( "gutter" )!.RaiseEvent( new( Button.ClickEvent ) );
        Check( !PrintProfiles.States( panel.Profile, "gutter" ) && !panel.ResetOf( "gutter" )!.IsEnabled && Value( "align" ).Text == "center", "The field reset did not return the gutter to its default" );
        panel.Reveal( PrintSettingCategory.Paragraphs );
        Find<Button>( studio, "StudioPrintSettingsResetCategory" ).RaiseEvent( new( Button.ClickEvent ) );
        Check( !PrintProfiles.States( panel.Profile, "align" ) && !PrintProfiles.States( panel.Profile, "hyphenation" ) && PrintProfiles.States( panel.Profile, "size" )
            && !Checked( "print-hyphenation" ) && !Checked( "print-align-center" ),
            "The category reset did not clear its settings only" );

        // The project's state carries the profile as a profile file, and a restored workspace shows the same values again.
        var restored = PrintProfileFile.Restore( WorkspaceState.Restore( studio.State, null, null, false ).PrintProfile );
        Check( restored == panel.Profile, "The profile does not come back with the project's workspace state" );

        // Export writes that profile as a portable file; keeping it stores a preset; a new profile starts from the defaults.
        var file = Path.Combine( TempDirectory, "novel.bpprint" );
        var suggested = ExportTo( studio, "print-profile-export", file );
        Check( suggested == FilePatterns.PrintProfileFileName( panel.Profile.Name ) + "|" + FilePatterns.PrintProfilePattern && PrintProfileFile.Parse( File.ReadAllText( file ) ) == panel.Profile
            && studio.GlobalStatus.Text == UiText.Format( UiText.PrintProfileExported, panel.Profile.Name, "novel.bpprint" ),
            "The profile was not exported as it is: " + studio.GlobalStatus.Text );
        Execute( studio, "print-profile-save", "print-profile-save" );
        Check( File.Exists( store ) && studio.KeptPrintProfiles() is [ var kept ] && kept == panel.Profile, "Keeping the profile twice did not store it once" );
        var before = panel.Profile;
        Execute( studio, "print-profile-duplicate" );
        Check( panel.Profile.Id != before.Id && panel.Profile == before with
        {
            Id = panel.Profile.Id,
            Name = UiText.PrintProfileNewName
        }, "The duplicate does not carry the same values under a new name" );
        Execute( studio, "print-profile-new" );
        Check( panel.Profile.Values.Count == 0 && panel.Profile.Name == UiText.Format( UiText.NumberedName, UiText.PrintProfileNewName, 2 ) && Value( "size" ) == PrintSettingRegistry.Find( "size" )!.Default,
            "A new profile did not start from the defaults: " + panel.Profile.Name );

        // The profile command offers the kept preset and a file import. A preset or an imported file replaces the project's
        // profile whole, with settings this application does not know; a file that is no profile changes nothing.
        var choices = studio.PrintProfileChoices();
        Check( choices.Select( choice => choice.Label ).SequenceEqual( [ before.Name, UiText.PrintProfileImport ] ),
            "The profile command offers " + string.Join( ", ", choices.Select( choice => choice.Label ) ) );
        choices[ 0 ].Run();
        Check( panel.Profile == before && PrintProfileFile.Parse( studio.State.PrintProfile! ) == before && studio.GlobalStatus.Text == UiText.Format( UiText.PrintProfileApplied, before.Name ),
            "The kept preset did not become the project's profile" );
        var newer = PrintProfileFile.Serialize( PrintProfiles.Set( PrintProfiles.Create( "poetry", "Poetry" ), "gutter", PrintSettingValue.Of( 9m ) ) ).Replace( "\"settings\": {", "\"settings\": {\"laterSetting\": \"kept\",", StringComparison.Ordinal );
        File.WriteAllText( file, newer );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult<string?>( patterns.Contains( FilePatterns.PrintProfilePattern ) ? file : null );
        Pump( studio.ImportPrintProfileAsync() );
        Check( panel.Profile is { Id: "poetry", Name: "Poetry" } && Value( "gutter" ).Number == 9m && studio.State.PrintProfile!.Contains( "laterSetting", StringComparison.Ordinal )
            && studio.GlobalStatus.Text == UiText.Format( UiText.PrintProfileImported, "Poetry", "novel.bpprint" ),
            "The profile file was not imported whole: " + studio.GlobalStatus.Text );
        File.WriteAllText( file, "{ \"format\": \"something-else\" }" );
        Pump( studio.ImportPrintProfileAsync() );
        Check( panel.Profile.Id == "poetry" && studio.GlobalStatus.Text!.StartsWith( UiText.Format( UiText.PrintProfileNotImported, "novel.bpprint", "" ), StringComparison.Ordinal ),
            "A file that is no profile was not refused: " + studio.GlobalStatus.Text );

        Execute( studio, "workspace-edit" );
        Check( !PrintTab().IsVisible && !PrintTab().IsSelected, "Leaving the Print workspace kept its inspector tab" );

        Check( Untouched() && studio.Session.Buffers.Count( buffer => buffer.Modified ) == 1, "A print setting changed a book or a draft" );
        studio.CloseTestSession();
    } );

    private void PaperAndDevicePickers() => Test( "The paper pickers search the catalog, list favorites first and take custom sizes in the profile unit, and the device pickers offer each device in its role",
        () =>
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( Shell.Panels.PaperFavorites.SettingsFileName );
        var panel = studio.PrintSettings;
        PrintSettingValue Value( string key ) => PrintProfiles.Value( panel.Profile, key );
        Execute( studio, "workspace-print" );
        panel.Reveal( PrintSettingCategory.PageSetup );
        var paper = panel.PaperPickerOf( "paper" )!;

        // The trim picker lists the whole catalog with the inherited A5 chosen, and states nothing until a format is picked.
        Check( paper.Listed.Count == PaperCatalog.All.Length && ( paper.Formats.SelectedItem as ViewChoice<string> )?.Value == "A5"
            && paper.CustomWidth.Value == 148 && paper.CustomHeight.Value == 210 && !PrintProfiles.States( panel.Profile, "paper" ),
            "The paper picker does not start from the inherited A5: " + string.Join( ", ", paper.Listed.Take( 3 ) ) );
        Check( panel.StateOf( "paper" ) == UiText.Format( UiText.PrintSettingStateInherited, "A5" ), "The inherited paper is not named: " + panel.StateOf( "paper" ) );

        // A search by typed dimensions narrows the list and keeps the chosen format; picking a found one states it.
        paper.Search.Text = "8,5 x 11";
        Dispatcher.UIThread.RunJobs();
        Check( paper.Listed.SequenceEqual( [ "A5", "Letter" ] ) && !PrintProfiles.States( panel.Profile, "paper" ), "The search did not find Letter by its inches: " + string.Join( ", ", paper.Listed ) );
        paper.Formats.SelectedItem = paper.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "Letter" );
        Check( Value( "paper" ).Text == "Letter" && paper.CustomWidth.Value == 215.9m, "Picking Letter did not state it: " + Value( "paper" ) );

        // A favorite is saved for every picker and listed first; a historical format says so.
        paper.Search.Text = "";
        Dispatcher.UIThread.RunJobs();
        paper.Favorite.IsChecked = true;
        Check( File.Exists( store ) && paper.Listed[ 0 ] == "Letter" && studio.PrintSettings.PaperPickerOf( "paper" ) == paper
            && ( ( ViewChoice<string> ) paper.Formats.Items[ 0 ]! ).Caption.StartsWith( UiText.Format( UiText.PaperListedFavorite, "" ), StringComparison.Ordinal ),
            "The favorite was not saved and listed first" );
        panel.Reveal( PrintSettingCategory.SheetAndBinding );
        var sheet = panel.PaperPickerOf( "sheetPaper" )!;
        Check( sheet.Listed[ 0 ] == "Letter" && sheet.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "C5" ).Caption
                == UiText.Format( UiText.PaperListedHistorical, "C5", UiText.Format( UiText.PaperSize, 162m, 229m, "mm" ), "ISO 269" ),
            "The sheet picker does not share the favorites or label a historical format" );
        sheet.Formats.SelectedItem = sheet.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "Letter" );
        sheet.Favorite.IsChecked = false;
        Check( sheet.Listed.SequenceEqual( PaperCatalog.All.Select( format => format.Id ) ) && Value( "sheetPaper" ).Text == "Letter", "Removing the favorite did not return the catalog order" );

        // Custom dimensions are typed in the profile unit and stored in micrometers; a size the catalog has gives that format.
        panel.Reveal( PrintSettingCategory.PageSetup );
        ( ( ComboBox ) panel.Editor( "unit" )! ).SelectedItem = ( ( ComboBox ) panel.Editor( "unit" )! ).Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "in" );
        panel.Show( panel.Profile );
        paper = panel.PaperPickerOf( "paper" )!;
        Check( paper.CustomWidth.Value == 8.5m && paper.CustomHeight.Value == 11m, "The custom fields do not show Letter in inches" );
        paper.CustomWidth.Value = 6.5m;
        paper.CustomHeight.Value = 9.5m;
        Check( Value( "paper" ).Text == "Letter", "Typing a dimension stated the paper before it was applied" );
        paper.ApplyCustom.RaiseEvent( new( Button.ClickEvent ) );
        Check( Value( "paper" ).Text == "custom:165100x241300" && PaperCatalog.Resolve( Value( "paper" ).Text ) is { IsCustom: true }
            && ( paper.Formats.SelectedItem as ViewChoice<string> )?.Caption == UiText.Format( UiText.PaperCustomName, UiText.Format( UiText.PaperSize, 6.5m, 9.5m, "in" ) ) && !paper.Favorite.IsEnabled,
            "The custom size was not stored in micrometers: " + Value( "paper" ) );
        paper.CustomWidth.Value = 8.27m;
        paper.CustomHeight.Value = 11.69m;
        paper.ApplyCustom.RaiseEvent( new( Button.ClickEvent ) );
        Check( Value( "paper" ).Text.StartsWith( "custom:", StringComparison.Ordinal ), "A rounded inch size was taken for A4" );

        // The device pickers list input devices for the input profile and output devices for the output profile.
        var input = ( ComboBox ) panel.Editor( "inputProfile" )!;
        var output = ( ComboBox ) panel.Editor( "outputProfile" )!;
        string[] Offered( ComboBox picker ) => [ .. picker.Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];
        Check( Offered( input ).SequenceEqual( DeviceProfileCatalog.Inputs.Select( device => device.Id ) ) && Offered( output ).SequenceEqual( DeviceProfileCatalog.Outputs.Select( device => device.Id ) )
            && ( input.SelectedItem as ViewChoice<string> )?.Value == "default",
            "The device pickers do not offer the devices of their role" );
        output.SelectedItem = output.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "kindle_pw" );
        Check( Value( "outputProfile" ).Text == "kindle_pw" && Value( "paper" ).Text.StartsWith( "custom:", StringComparison.Ordinal ) && PrintPageSizes.Trim( panel.Profile ).Origin == PrintSettingOrigin.Profile,
            "Choosing an output device changed the trim without a device-sized document" );

        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved(), "A paper or device choice changed a book or a draft" );
        studio.CloseTestSession();
    } );
}
