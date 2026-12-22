using System.Text;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #443/#444 (settings inspector bound to the project print profile), from 42160947; #442 gives its closing check one
    // owner with the print ribbon field test, which ends the same way. #444 (findings in the inspector) gives its profile
    // import the helper the findings test shares; its checks are unchanged.
    [ AvaloniaFact( DisplayName = "The print settings inspector lists every setting by category, searches, filters and resets them, mirrors the ribbon commands and keeps the profile with the project only" ) ]
    public void PrintSettingsInspector()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        var panel = studio.PrintSettings;
        var tabs = Find<TabControl>( studio, "StudioInspectorTabs" );

        // The Print tab is offered by the Print workspace only, so the other workspaces keep their three inspector tabs.
        Assert.False( PrintTab().IsVisible, "The Print inspector tab is offered outside the Print workspace" );
        Execute( studio, "workspace-print" );
        Assert.True( PrintTab().IsVisible, "The Print workspace does not offer its inspector tab" );

        // Every category lists exactly its registry settings; nothing is stated yet and the project carries no profile.
        Assert.True( studio.State.PrintProfile is null && panel.Profile.Values.Count == 0,
            "A new project already states print settings: " + studio.State.PrintProfile + " / " + string.Join( ", ", panel.Profile.Values.Keys ) );
        foreach ( var category in Enum.GetValues<PrintSettingCategory>() )
        {
            panel.Reveal( category );
            Assert.True( panel.ShownCategory == category && panel.ShownKeys.SequenceEqual( PrintSettingRegistry.In( category ).Select( definition => definition.Key ) ), category + " does not list its settings" );
        }

        // The inspector follows the print ribbon that is opened, keeps a category of that ribbon chosen by hand, and stays put while pinned.
        OpenRibbon( StudioRibbonTab.Typesetting );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Fonts, "The inspector did not follow the Typography ribbon: " + panel.ShownCategory );
        panel.Reveal( PrintSettingCategory.Css );
        OpenRibbon( StudioRibbonTab.View );
        OpenRibbon( StudioRibbonTab.Typesetting );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Css, "A category of the open ribbon was replaced: " + panel.ShownCategory );
        Find<ToggleButton>( studio, "StudioPrintSettingsKeepCategory" ).IsChecked = true;
        OpenRibbon( StudioRibbonTab.PrintOutput );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Css, "A kept category followed the ribbon" );
        Find<ToggleButton>( studio, "StudioPrintSettingsKeepCategory" ).IsChecked = false;
        OpenRibbon( StudioRibbonTab.PageLayout );
        Assert.True( panel.ShownCategory == PrintSettingCategory.PageSetup, "The inspector did not return to Page setup: " + panel.ShownCategory );

        // A ribbon command reveals its setting in the inspector and moves the focus there without stating anything.
        Execute( studio, "print-gutter" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Equals( ( tabs.SelectedItem as TabItem )?.Tag, InspectorTab.Print ) && panel.ShownCategory == PrintSettingCategory.PageSetup && panel.Editor( "gutter" ) is NumericUpDown
            && studio.State.PrintProfile is null && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintSettingRevealed, PrintSettingText.Label( PrintSettingRegistry.Find( "gutter" )! ) ),
            "The gutter command did not reveal its setting: " + studio.GlobalStatus.Text );

        // A typed value is stored with the project, shown as changed and resettable; the books and the draft stay as they were.
        ( ( NumericUpDown ) panel.Editor( "gutter" )! ).Value = 7.5m;
        Assert.True( Value( "gutter" ).Number == 7.5m && panel.StateOf( "gutter" ) == UiText.Format( PrintSetupText.PrintSettingStateChanged, PrintSettingText.Value( PrintSettingRegistry.Find( "gutter" )!, PrintSettingRegistry.Find( "gutter" )!.Default ) )
            && panel.ResetOf( "gutter" )!.IsEnabled && Find<Button>( studio, "StudioPrintSettingsResetCategory" ).IsEnabled && Untouched(),
            "The typed gutter was not stored as a changed setting: " + panel.StateOf( "gutter" ) );

        // Toggle and choice commands state their setting, show it as checked and say that it is stored rather than applied.
        Execute( studio, "print-hyphenation" );
        Assert.True( Value( "hyphenation" ).Flag && Checked( "print-hyphenation" )
            && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintSettingStored, PrintSettingText.Label( PrintSettingRegistry.Find( "hyphenation" )! ), PrintSetupText.PrintSettingOn ),
            "The hyphenation command did not store its toggle: " + studio.GlobalStatus.Text );
        Execute( studio, "print-align-center" );
        Assert.True( Value( "align" ).Text == "center" && Checked( "print-align-center" ) && !Checked( "print-align-justify" ), "The alignment command did not state its choice" );
        Execute( studio, "print-font-grow", "print-font-grow", "print-font-shrink" );
        Assert.True( Value( "size" ).Number == PrintSettingRegistry.Find( "size" )!.Default.Number + .5m, "The font size commands did not step the base size" );

        // The search looks across categories; the modified filter keeps only what differs from the defaults.
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = PrintSettingText.Label( PrintSettingRegistry.Find( "gutter" )! );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ShownKeys.Contains( "gutter" ) && panel.ShownKeys.Count < PrintSettingRegistry.In( PrintSettingCategory.PageSetup ).Count() && !Find<ComboBox>( studio, "StudioPrintSettingsCategory" ).IsEnabled,
            "The search did not narrow the list" );
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = "";
        Dispatcher.UIThread.RunJobs();
        Find<ToggleButton>( studio, "StudioPrintSettingsModifiedOnly" ).IsChecked = true;
        Assert.True( panel.ShownKeys.Order().SequenceEqual( new[] { "align", "gutter", "hyphenation", "size" } ), "The modified filter lists " + string.Join( ", ", panel.ShownKeys ) );
        Find<TextBox>( studio, "StudioPrintSettingsSearch" ).Text = "no setting is called this";
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ShownKeys.Count == 0, "A search without a match still lists settings" );

        // Resetting one field and then its category returns them to inheriting; other categories keep their values.
        panel.Reveal( PrintSettingCategory.PageSetup );
        panel.ResetOf( "gutter" )!.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( !PrintProfiles.States( panel.Profile, "gutter" ) && !panel.ResetOf( "gutter" )!.IsEnabled && Value( "align" ).Text == "center", "The field reset did not return the gutter to its default" );
        panel.Reveal( PrintSettingCategory.Paragraphs );
        Find<Button>( studio, "StudioPrintSettingsResetCategory" ).RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( !PrintProfiles.States( panel.Profile, "align" ) && !PrintProfiles.States( panel.Profile, "hyphenation" ) && PrintProfiles.States( panel.Profile, "size" )
            && !Checked( "print-hyphenation" ) && !Checked( "print-align-center" ),
            "The category reset did not clear its settings only" );

        // The project's state carries the profile as a profile file, and a restored workspace shows the same values again.
        var restored = PrintProfileFile.Restore( WorkspaceState.Restore( studio.State, null, null, false ).PrintProfile );
        Assert.True( restored == panel.Profile, "The profile does not come back with the project's workspace state" );

        // Export writes that profile as a portable file; keeping it stores a preset; a new profile starts from the defaults.
        var file = Path.Combine( TempDirectory, "novel.bpprint" );
        var suggested = ExportTo( studio, "print-profile-export", file );
        Assert.True( suggested == FilePatterns.PrintProfileFileName( panel.Profile.Name ) + "|" + FilePatterns.PrintProfilePattern && PrintProfileFile.Parse( File.ReadAllText( file ) ) == panel.Profile
            && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintProfileExported, panel.Profile.Name, "novel.bpprint" ),
            "The profile was not exported as it is: " + studio.GlobalStatus.Text );
        Execute( studio, "print-profile-save", "print-profile-save" );
        Assert.True( File.Exists( store ) && studio.KeptPrintProfiles() is [ var kept ] && kept == panel.Profile, "Keeping the profile twice did not store it once" );
        var before = panel.Profile;
        Execute( studio, "print-profile-duplicate" );
        Assert.True( panel.Profile.Id != before.Id && panel.Profile == before with
        {
            Id = panel.Profile.Id,
            Name = PrintSetupText.PrintProfileNewName
        }, "The duplicate does not carry the same values under a new name" );
        Execute( studio, "print-profile-new" );
        Assert.True( panel.Profile.Values.Count == 0 && panel.Profile.Name == UiText.Format( ControlsText.NumberedName, PrintSetupText.PrintProfileNewName, 2 ) && Value( "size" ) == PrintSettingRegistry.Find( "size" )!.Default,
            "A new profile did not start from the defaults: " + panel.Profile.Name );

        // The profile command offers the kept preset, a file import and, since #701, the metadata of an OPF file. A preset or an
        // imported file replaces the project's profile whole, with settings this application does not know; a file that is no
        // profile changes nothing.
        var choices = studio.PrintProfileChoices();
        Assert.True( choices.Select( choice => choice.Label ).SequenceEqual( [ before.Name, PrintSetupText.PrintProfileImport, PrintSetupText.PrintProfileImportMetadata, PrintSetupText.PrintProfileEmbedCover ] ),
            "The profile command offers " + string.Join( ", ", choices.Select( choice => choice.Label ) ) );
        choices[ 0 ].Run();
        Assert.True( panel.Profile == before && PrintProfileFile.Parse( studio.State.PrintProfile! ) == before && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintProfileApplied, before.Name ),
            "The kept preset did not become the project's profile" );
        var newer = PrintProfileFile.Serialize( PrintProfiles.Set( PrintProfiles.Create( "poetry", "Poetry" ), "gutter", PrintSettingValue.Of( 9m ) ) ).Replace( "\"settings\": {", "\"settings\": {\"laterSetting\": \"kept\",", StringComparison.Ordinal );
        ImportPrintProfileFile( studio, Path.GetFileName( file ), newer );
        Assert.True( panel.Profile is { Id: "poetry", Name: "Poetry" } && Value( "gutter" ).Number == 9m && studio.State.PrintProfile!.Contains( "laterSetting", StringComparison.Ordinal )
            && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintProfileImported, "Poetry", "novel.bpprint" ),
            "The profile file was not imported whole: " + studio.GlobalStatus.Text );
        File.WriteAllText( file, "{ \"format\": \"something-else\" }" );
        Pump( studio.ImportPrintProfileAsync() );
        Assert.True( panel.Profile.Id == "poetry" && studio.GlobalStatus.Text!.StartsWith( UiText.Format( PrintSetupText.PrintProfileNotImported, "novel.bpprint", "" ), StringComparison.Ordinal ),
            "A file that is no profile was not refused: " + studio.GlobalStatus.Text );

        // Issue #444: the old import cannot replace a profile edited while its file read was pending.
        var read = new TaskCompletionSource<ImmutableArray<byte>>( TaskCreationOptions.RunContinuationsAsynchronously );
        studio.Files.ReadResource = ( _, _ ) => read.Task;
        var importing = studio.ImportPrintProfileAsync();
        Assert.False( importing.IsCompleted, "The import did not wait for the selected profile file" );
        var editedProfile = PrintProfiles.Set( panel.Profile, "gutter", PrintSettingValue.Of( 6m ) );
        studio.ChangePrintProfile( editedProfile, UiText.Format( PrintSetupText.PrintSettingsUseProfile, editedProfile.Name ) );
        read.SetResult( [ .. Encoding.UTF8.GetBytes( newer ) ] );
        Pump( importing );
        studio.Files.ReadResource = null;
        Assert.True( panel.Profile == editedProfile && PrintProfileFile.Restore( studio.State.PrintProfile ) == editedProfile &&
               studio.GlobalStatus.Text == PrintSetupText.PrintOutputSourceChanged, "A delayed import replaced a newer edit or hid why it was refused" );

        Execute( studio, "workspace-edit" );
        Assert.True( !PrintTab().IsVisible && !PrintTab().IsSelected, "Leaving the Print workspace kept its inspector tab" );

        ClosePrintSession( studio, Untouched, "A print setting" );
        return;

        bool Untouched() => PrintSessionUntouched( studio, draft, booksPreserved );

        PrintSettingValue Value( string key ) => PrintProfiles.Value( PrintProfileFile.Parse( studio.State.PrintProfile! ), key );

        bool Checked( string id ) => studio.Commands[ id ].OfType<ToggleButton>().All( button => button.IsChecked == true );

        void OpenRibbon( StudioRibbonTab opened ) => studio.Ribbon.SelectedItem = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, opened ) );

        TabItem PrintTab() => tabs.Items.OfType<TabItem>().Single( tab => tab.Tag is InspectorTab.Print );
    }

    /// <summary>Ends a print test that changed only the project's print profile: the books and the one pending draft are as they were.</summary>
    private static void ClosePrintSession( StudioWindow studio, Func<bool> untouched, string what )
    {
        Assert.True( untouched() && studio.Session.Buffers.Count( buffer => buffer.Modified ) == 1, what + " changed a book or a draft" );
        studio.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "The paper pickers search the catalog, list favorites first and take custom sizes in the profile unit, and the device pickers offer each device in its role" ) ]
    public void PaperAndDevicePickers()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( PaperFavorites.SettingsFileName );
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print" );
        panel.Reveal( PrintSettingCategory.PageSetup );
        var paper = panel.PaperPickerOf( "paper" )!;

        // The trim picker lists the whole catalog with the inherited A5 chosen, and states nothing until a format is picked.
        Assert.True( paper.Listed.Count == PaperCatalog.All.Length && ( paper.Formats.SelectedItem as ViewChoice<string> )?.Value == "A5"
            && paper.CustomWidth.Value == 148 && paper.CustomHeight.Value == 210 && !PrintProfiles.States( panel.Profile, "paper" ),
            "The paper picker does not start from the inherited A5: " + string.Join( ", ", paper.Listed.Take( 3 ) ) );
        Assert.True( panel.StateOf( "paper" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, "A5" ), "The inherited paper is not named: " + panel.StateOf( "paper" ) );

        // A search by typed dimensions narrows the list and keeps the chosen format; picking a found one states it.
        paper.Search.Text = "8,5 x 11";
        Dispatcher.UIThread.RunJobs();
        Assert.True( paper.Listed.SequenceEqual( [ "A5", "Letter" ] ) && !PrintProfiles.States( panel.Profile, "paper" ), "The search did not find Letter by its inches: " + string.Join( ", ", paper.Listed ) );
        paper.Formats.SelectedItem = paper.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "Letter" );
        Assert.True( Value( "paper" ).Text == "Letter" && paper.CustomWidth.Value == 215.9m, "Picking Letter did not state it: " + Value( "paper" ) );

        // A favorite is saved for every picker and listed first; a historical format says so.
        paper.Search.Text = "";
        Dispatcher.UIThread.RunJobs();
        paper.Favorite.IsChecked = true;
        Assert.True( File.Exists( store ) && paper.Listed[ 0 ] == "Letter" && studio.PrintSettings.PaperPickerOf( "paper" ) == paper
            && ( ( ViewChoice<string> ) paper.Formats.Items[ 0 ]! ).Caption.StartsWith( UiText.Format( PrintSetupText.PaperListedFavorite, "" ), StringComparison.Ordinal ),
            "The favorite was not saved and listed first" );
        panel.Reveal( PrintSettingCategory.SheetAndBinding );
        var sheet = panel.PaperPickerOf( "sheetPaper" )!;
        Assert.True( sheet.Listed[ 0 ] == "Letter" && sheet.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "C5" ).Caption
                == UiText.Format( PrintSetupText.PaperListed, "C5", UiText.Format( PrintSetupText.PaperSize, 162m, 229m, "mm" ), UiText.Format( PrintSetupText.PaperStandardMarked, "ISO 269", PrintSetupText.PaperMarkHistorical ) ),
            "The sheet picker does not share the favorites or label a historical format" );
        sheet.Formats.SelectedItem = sheet.Formats.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "Letter" );
        sheet.Favorite.IsChecked = false;
        Assert.True( sheet.Listed.SequenceEqual( PaperCatalog.All.Select( format => format.Id ) ) && Value( "sheetPaper" ).Text == "Letter", "Removing the favorite did not return the catalog order" );

        // Custom dimensions are typed in the profile unit and stored in micrometers; a size the catalog has gives that format.
        panel.Reveal( PrintSettingCategory.PageSetup );
        ( ( ComboBox ) panel.Editor( "unit" )! ).SelectedItem = ( ( ComboBox ) panel.Editor( "unit" )! ).Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "in" );
        panel.Show( panel.Profile );
        paper = panel.PaperPickerOf( "paper" )!;
        Assert.True( paper.CustomWidth.Value == 8.5m && paper.CustomHeight.Value == 11m, "The custom fields do not show Letter in inches" );
        paper.CustomWidth.Value = 6.5m;
        paper.CustomHeight.Value = 9.5m;
        Assert.True( Value( "paper" ).Text == "Letter", "Typing a dimension stated the paper before it was applied" );
        paper.ApplyCustom.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( Value( "paper" ).Text == "custom:165100x241300" && PaperCatalog.Resolve( Value( "paper" ).Text ) is { IsCustom: true }
            && ( paper.Formats.SelectedItem as ViewChoice<string> )?.Caption == UiText.Format( PrintSetupText.PaperCustomName, UiText.Format( PrintSetupText.PaperSize, 6.5m, 9.5m, "in" ) ) && !paper.Favorite.IsEnabled,
            "The custom size was not stored in micrometers: " + Value( "paper" ) );
        paper.CustomWidth.Value = 8.27m;
        paper.CustomHeight.Value = 11.69m;
        paper.ApplyCustom.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( Value( "paper" ).Text.StartsWith( "custom:", StringComparison.Ordinal ), "A rounded inch size was taken for A4" );

        // The device pickers list input devices for the input profile and output devices for the output profile.
        var input = ( ComboBox ) panel.Editor( "inputProfile" )!;
        var output = ( ComboBox ) panel.Editor( "outputProfile" )!;
        Assert.True( Offered( input ).SequenceEqual( DeviceProfileCatalog.Inputs.Select( device => device.Id ) ) && Offered( output ).SequenceEqual( DeviceProfileCatalog.Outputs.Select( device => device.Id ) )
                                                                                                           && ( input.SelectedItem as ViewChoice<string> )?.Value == "default",
            "The device pickers do not offer the devices of their role" );
        output.SelectedItem = output.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "kindle_pw" );
        Assert.True( Value( "outputProfile" ).Text == "kindle_pw" && Value( "paper" ).Text.StartsWith( "custom:", StringComparison.Ordinal ) && PrintPageSizes.Trim( panel.Profile ).Origin == PrintSettingOrigin.Profile,
            "Choosing an output device changed the trim without a device-sized document" );

        Assert.True( PrintSessionUntouched( studio, draft, booksPreserved ), "A paper or device choice changed a book or a draft" );
        studio.CloseTestSession();
        return;
        PrintSettingValue Value( string key ) => PrintProfiles.Value( panel.Profile, key );
        string[] Offered( ComboBox picker ) => [ .. picker.Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];
    }

    /// <summary>The stylesheet the styled revision links: it states the trim for every page and the body's size and indent.</summary>
    private const string PrintBookCss = "@page { size: A4 } body { font-size: 12pt; text-indent: 16px }";

    /// <summary>
    /// Opens <see cref="PrintStyledBook"/> as the revision with a draft typed into its first chapter, and tells whether the books
    /// and that draft are still as they were opened. Issue #587 (computed preview of the book's style attributes) gave it the
    /// styled chapter's body as a parameter.
    /// </summary>
    private ( StudioWindow Studio, Func<bool> Untouched ) OpenPrintStyledBook( string stylesheet = PrintBookCss, string body = PrintStyledBody )
    {
        var ( studio, booksPreserved ) = OpenNavigationBooks( PrintStyledBook( stylesheet, body ) );
        var draft = DraftBefore( studio, "<p", " " );
        return ( studio, () => PrintSessionUntouched( studio, draft, booksPreserved ) );
    }

    // Shared by the print settings inspector, ribbon field, picker, styled-book and unstyled-session tests: one owner for
    // the condition that the Revision's book.xhtml draft and both books are as they were opened,
    // required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static bool PrintSessionUntouched( StudioWindow studio, string draft, Func<bool> booksPreserved ) =>
        studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();

    /// <summary>Checks that a print settings test left the books and the one typed draft alone, and closes the session.</summary>
    private static void CloseUntouchedPrintBook( StudioWindow studio, Func<bool> untouched, string message )
    {
        Assert.True( untouched() && studio.Session.Buffers.Count( buffer => buffer.Modified ) == 1, message );
        studio.CloseTestSession();
    }

    /// <summary>Imports a profile file with the given text through the profile command, as a person picking that file would.</summary>
    private void ImportPrintProfileFile( StudioWindow studio, string fileName, string text )
    {
        var file = Path.Combine( TempDirectory, fileName );
        File.WriteAllText( file, text );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( FilePatterns.PrintProfilePattern ) ? file : null );
        Pump( studio.ImportPrintProfileAsync() );
    }

    /// <summary>The body of the styled chapter unless a test gives another.</summary>
    private const string PrintStyledBody = "<p>Styled</p>";

    /// <summary>A navigation revision with a chapter that links a stylesheet, <see cref="PrintBookCss"/> unless another is given.</summary>
    private Book PrintStyledBook( string stylesheet = PrintBookCss, string body = PrintStyledBody )
    {
        var book = NavigationBook();
        AddManifestResource( book, "print-css", "print.css", "text/css", stylesheet );
        AddSpineDocument( book, "styled", "styled.xhtml",
            "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styled</title><link rel='stylesheet' href='print.css'/></head><body>" + body + "</body></html>" );
        return Completed( Book.LoadBytesAsync( book.Name, Completed( book.ExportBytesAsync() ) ) );
    }

    // Issue #443 (category/search/reset, units/default/inherited/modified/unsupported status, keyboard, no fake effect):
    // the inspector is grouped like the print ribbons, says for every field where its value comes from with the open
    // book's CSS, lists what a newer profile file keeps without effect, and returns every edit, field reset, group reset
    // and imported profile as one step from its buttons and keys, without touching the book or the draft. Issue #444
    // (findings in the inspector) renamed the list it reads to the profile's findings and gave its opening, import and
    // closing steps helpers shared with the findings test; its checks are unchanged. Issue #444
    // (author CSS widened to p) adds the line spacing the sample book's own p rule states to what the book's CSS names.
    [ AvaloniaFact( DisplayName = "The print settings inspector groups its categories, resolves each field with the book's CSS, lists the fields of a newer profile file and undoes each change as one step" ) ]
    public void PrintSettingStatusAndHistory()
    {
        var ( studio, untouched ) = OpenPrintStyledBook();
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print" );
        Execute( studio, "print-gutter" );
        Dispatcher.UIThread.RunJobs();

        // The book's CSS is named, and each field it states says so with its rule and shows that value.
        Assert.True( panel.BookStyle.Text == UiText.Format( PrintSetupText.PrintSettingsBookCssStates,
            string.Join( ", ", new[]
            {
                "paper", "orientation", "size", "leading", "indent"
            }.Select( key => PrintSettingText.Label( Definition( key ) ) ) ) ),
            "The inspector does not name what the book's CSS states: " + panel.BookStyle.Text );
        Assert.True( panel.StateOf( "paper" ) == UiText.Format( PrintSetupText.PrintSettingStateFromBookCss, "A4", PrintSetupText.PrintSettingSourcePageRule )
            && panel.PaperPickerOf( "paper" )!.Formats.SelectedItem is ViewChoice<string> { Value: "A4" } && panel.StateOf( "gutter" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, Shown( "gutter", Definition( "gutter" ).Default ) ),
            "The @page paper or the default gutter is not reported: " + panel.StateOf( "paper" ) );
        panel.Reveal( PrintSettingCategory.Fonts );
        var size = ( NumericUpDown ) panel.Editor( "size" )!;
        Assert.True( panel.StateOf( "size" ) == UiText.Format( PrintSetupText.PrintSettingStateFromBookCss, Shown( "size", PrintSettingValue.Of( 12m ) ), PrintSetupText.PrintSettingSourceStyleRule )
            && size.Value == 12m && AutomationProperties.GetItemStatus( size ) == panel.StateOf( "size" ) && !PrintProfiles.States( panel.Profile, "size" ),
            "The body's font size is not shown as coming from the book's CSS: " + panel.StateOf( "size" ) );

        // The categories are picked within their group, the group that the print ribbon of the same name works on.
        Assert.True( panel.Group.SelectedItem is ViewChoice<PrintSettingGroup> { Value: PrintSettingGroup.Typography } && AutomationProperties.GetName( panel.Group ) == PrintSetupText.PrintSettingsGroupLabel
            && panel.Category.Items.OfType<ViewChoice<PrintSettingCategory>>().Select( choice => choice.Value ).SequenceEqual( PrintSettingGroups.Categories( PrintSettingGroup.Typography ) ),
            "The category picker does not list the categories of the shown group" );
        panel.Group.SelectedItem = panel.Group.Items.OfType<ViewChoice<PrintSettingGroup>>().Single( choice => choice.Value == PrintSettingGroup.Output );
        Assert.True( panel.ShownCategory == PrintSettingCategory.SheetAndBinding && panel.ShownKeys.SequenceEqual( PrintSettingRegistry.In( PrintSettingCategory.SheetAndBinding ).Select( definition => definition.Key ) ),
            "Choosing a group did not list its first category: " + panel.ShownCategory );

        // A value typed over the book's CSS replaces it, an explicit zero says so, and typing one number is one step.
        panel.Reveal( PrintSettingCategory.Fonts );
        size = ( NumericUpDown ) panel.Editor( "size" )!;
        size.Value = 10m;
        size.Value = 9.5m;
        Assert.True( PrintProfiles.Value( panel.Profile, "size" ).Number == 9.5m && panel.StateOf( "size" ) == UiText.Format( PrintSetupText.PrintSettingStateOverridesBookCss, Shown( "size", PrintSettingValue.Of( 12m ) ) )
            && AutomationProperties.GetName( panel.Undo ) == UiText.Format( PrintSetupText.PrintSettingsUndoNamed, ChangeOf( "size" ) ) && !panel.Redo.IsEnabled,
            "A size typed over the book's CSS is not reported as replacing it: " + panel.StateOf( "size" ) );
        panel.Reveal( PrintSettingCategory.Paragraphs );
        Assert.True( ( ( NumericUpDown ) panel.Editor( "indent" )! ).Value == 16m, "The indent does not show the book's 16px" );
        ( ( NumericUpDown ) panel.Editor( "indent" )! ).Value = 0m;
        Assert.True( PrintProfiles.Value( panel.Profile, "indent" ).Number == 0m
            && panel.StateOf( "indent" ) == UiText.Format( PrintSetupText.PrintSettingStateExplicitEmpty, UiText.Format( PrintSetupText.PrintSettingInheritedBookCss, Shown( "indent", PrintSettingValue.Of( 16m ) ) ) ),
            "An explicit zero indent is not reported as replacing the book's: " + panel.StateOf( "indent" ) );
        Assert.True( PrintProfileFile.Parse( studio.State.PrintProfile! ) == panel.Profile, "The edited profile was not kept with the project" );

        // The group reset is one step: undo returns both values, redo takes them away again.
        var edited = panel.Profile;
        panel.Reveal( PrintSettingCategory.Fonts );
        var typography = UiText.Format( PrintSetupText.PrintSettingsResetField, PrintSettingText.Group( PrintSettingGroup.Typography ) );
        Assert.True( panel.ResetGroup.IsEnabled && AutomationProperties.GetName( panel.ResetGroup ) == typography, "The group reset is not offered under its group's name" );
        Click( panel.ResetGroup );
        Assert.True( !PrintProfiles.States( panel.Profile, "size" ) && !PrintProfiles.States( panel.Profile, "indent" ) && !panel.ResetGroup.IsEnabled
            && AutomationProperties.GetName( panel.Undo ) == UiText.Format( PrintSetupText.PrintSettingsUndoNamed, typography ) && PrintProfileFile.Parse( studio.State.PrintProfile! ) == panel.Profile,
            "The group reset did not clear its settings as one step" );
        Click( panel.Undo );
        Assert.True( panel.Profile == edited && PrintProfileFile.Parse( studio.State.PrintProfile! ) == edited && panel.Redo.IsEnabled
            && AutomationProperties.GetName( panel.Redo ) == UiText.Format( PrintSetupText.PrintSettingsRedoNamed, typography ),
            "Undo did not return the profile before the group reset" );
        Click( panel.Redo );
        Assert.True( !PrintProfiles.States( panel.Profile, "size" ) && !PrintProfiles.States( panel.Profile, "indent" ), "Redo did not repeat the group reset" );
        Assert.True( panel.UndoChange() && panel.Profile == edited, "Undo did not return the profile again" );

        // The undo and redo keys step through the profile from a field of the inspector and leave the book's draft alone.
        panel.Reveal( PrintSettingCategory.Paragraphs );
        var hyphenation = panel.Editor( "hyphenation" )!;
        hyphenation.Focus();
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, null );
        Assert.True( !PrintProfiles.States( panel.Profile, "indent" ) && PrintProfiles.States( panel.Profile, "size" ) && Untouched(), "The undo key did not undo the indent alone" );
        panel.Editor( "hyphenation" )!.Focus();
        KeyStroke( studio, Key.Y, CommandKey, PhysicalKey.Y, null );
        Assert.True( panel.Profile == edited && Untouched(), "The redo key did not redo the indent" );

        // Enter moves from a search to the first found field and Escape clears the search; a search names the rule category too.
        panel.Search.Text = PrintSettingText.Label( Definition( "gutter" ) );
        Dispatcher.UIThread.RunJobs();
        panel.Search.Focus();
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Assert.True( panel.ShownKeys.FirstOrDefault() is { } found && panel.Editor( found )!.IsKeyboardFocusWithin, "Enter did not move to the first found field" );
        panel.Search.Focus();
        KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Assert.True( panel.Search.Text == "" && panel.ShownCategory == PrintSettingCategory.Paragraphs, "Escape did not clear the search" );
        panel.Search.Text = PrintSettingText.Group( PrintSettingGroup.Preparation );
        Dispatcher.UIThread.RunJobs();
        var listed = Find<StackPanel>( studio, "StudioPrintSettingsFields" ).Children.OfType<TextBlock>().Select( text => text.Text ).ToArray();
        Assert.True( panel.ShownKeys.SequenceEqual( PrintSettingRegistry.In( PrintSettingGroup.Preparation ).Select( definition => definition.Key ) )
            && listed.Contains( PrintSettingText.Group( PrintSettingGroup.Preparation ) ) && listed.Contains( UiText.Format( PrintSetupText.PrintSettingsRulesSummary, 0 ) ),
            "A search for the Preparation group did not list its settings and its transform rules under the group" );
        panel.Search.Text = "";
        Dispatcher.UIThread.RunJobs();

        // A newer profile file lists every field it keeps without effect; taking it in is one step that undo returns.
        var poetry = PrintProfiles.WithRules( PrintProfiles.Set( PrintProfiles.Create( "poetry", "Poetry" ), "gutter", PrintSettingValue.Of( 9m ) ),
            [ new PrintTransformRule( PrintRuleKind.Text, true, "--", "—" ) ] );
        Assert.True( panel.FindingsShown.Count == 0 && !Find<StackPanel>( studio, "StudioPrintSettingsFindings" ).IsVisible, "A profile without unknown fields lists findings" );
        ImportPrintProfileFile( studio,
            "newer.bpprint",
            PrintProfileFile.Serialize( poetry )
            .Replace( "\"settings\": {", "\"settings\": {\"laterSetting\": \"kept\",", StringComparison.Ordinal )
            .Replace( "\"kind\": \"text\",", "\"kind\": \"text\", \"scope\": \"chapter\",", StringComparison.Ordinal )
            .Replace( "\"format\":", "\"assets\": [], \"format\":", StringComparison.Ordinal ) );
        Assert.True( panel.Profile.Id == "poetry" && panel.FindingsShown.SequenceEqual( [ "settings.laterSetting", "rules[0].scope", "assets" ] )
            && Find<StackPanel>( studio, "StudioPrintSettingsFindings" ).IsVisible
            && AutomationProperties.GetName( Find<StackPanel>( studio, "StudioPrintSettingsFindings" ) ) == UiText.Format( PrintSetupText.PrintSettingsFindingsHeading, 3 )
            && AutomationProperties.GetName( panel.Undo ) == UiText.Format( PrintSetupText.PrintSettingsUndoNamed, UiText.Format( PrintSetupText.PrintSettingsUseProfile, "Poetry" ) ),
            "The newer file's fields are not listed: " + string.Join( ", ", panel.FindingsShown ) + " / " + studio.GlobalStatus.Text );
        Click( panel.Undo );
        Assert.True( panel.Profile == edited && PrintProfileFile.Parse( studio.State.PrintProfile! ) == edited && panel.FindingsShown.Count == 0, "Undo did not return the profile before the import" );

        CloseUntouchedPrintBook( studio, untouched, "A print setting, a reset or an undo changed a book or a draft" );
        return;
        bool Untouched() => untouched();
        PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key )!;
        string Shown( string key, PrintSettingValue value ) => PrintSettingText.Value( Definition( key ), value );
        string ChangeOf( string key ) => UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( Definition( key ) ) );
        void Click( Button button ) => button.RaiseEvent( new( Button.ClickEvent ) );
    }

    // Issue #589 ("bounded fallback links (tocMaxLinks/tocThreshold)", "tocDuplicate policy"; native controls per
    // #399): the print applies the fallback-link and duplicate-label settings now, so the contents detection command of
    // the ribbon reveals their inspector fields with their inherited values and without the notice that the print does
    // not apply them, which #443 shows for settings that still wait for their issue. Only the project's profile changes.
    [ AvaloniaFact( DisplayName = "The print toc detection command reveals the contents fallback-link and duplicate-label settings as applied, without a not-applied notice" ) ]
    public void PrintContentsFallbackSettings()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-toc-detection" );
        foreach ( var key in new[] { "tocDuplicate", "tocMaxLinks", "tocThreshold" } )
        {
            var definition = PrintSettingRegistry.Find( key )!;
            Assert.True( definition.NotAppliedIssue is null && panel.Editor( key ) is { } editor && AutomationProperties.GetItemStatus( editor ) == panel.StateOf( key )
                   && panel.StateOf( key ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSettingText.Value( definition, definition.Default ) ),
                $"The contents setting {key} is not shown as applied: {panel.StateOf( key )}" );
        }

        ClosePrintSession( studio, untouched, "The contents fallback settings" );
    }

    // Issue #595 ("Implement printIndex"; settings in the print profile and the inspector; native controls per #399) with
    // #443's not-applied notice: the print applies the printed index now, so its inspector field shows the inherited value
    // without the notice, and the ribbon's print index toggle stores it in the project's profile as one undoable step whose
    // status and tooltip say nothing of a waiting issue. Only the project's profile changes, never the book. Issue #595 open
    // point "heading for an index without a section of its own" (owner decision 2026-12-09: the rule of footnoteTitle,
    // #594): the index heading is listed beside it as an applied text field with its label and help, typing a heading in
    // its text box stores it in the project's profile and undo takes it back.
    [ AvaloniaFact( DisplayName = "The print index command stores the printed index as an applied setting in one undoable step, without a not-applied notice" ) ]
    public void PrintIndexSetting()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-toc-detection" );
        var label = PrintSettingText.Label( PrintSettingRegistry.Find( "printIndex" )! );
        Assert.True( PrintSettingRegistry.Find( "printIndex" ) is { NotAppliedIssue: null } && panel.Editor( "printIndex" ) is CheckBox { IsChecked: false }
               && panel.StateOf( "printIndex" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintSettingOff ),
            "The printed index field is not shown as an applied setting: " + panel.StateOf( "printIndex" ) );

        Execute( studio, "print-index" );
        Dispatcher.UIThread.RunJobs();
        var title = PrintRibbonCommands.Create().Single( command => command.Id == "print-index" ).Title;
        Assert.True( studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintSettingStored, label, PrintSetupText.PrintSettingOn ) && panel.Profile.Values[ "printIndex" ].Flag
               && studio.Commands[ "print-index" ].OfType<ToggleButton>().All( button => button.IsChecked == true )
               && Equals( ToolTip.GetTip( studio.Commands[ "print-index" ][ 0 ] ), UiText.Format( ControlsText.TwoPartDetail, title, ControlsText.CommandStateOn ) ),
            "The print index command did not store an applied setting: " + studio.GlobalStatus.Text );
        Assert.True( panel.UndoChange() && panel.Profile.Values.IsEmpty && studio.Commands[ "print-index" ].OfType<ToggleButton>().All( button => button.IsChecked != true ),
            "Undo did not take back the printed index" );

        var heading = PrintSettingRegistry.Find( "indexTitle" )!;
        Assert.True( panel.ShownKeys.Contains( "indexTitle" ) && heading is { NotAppliedIssue: null, Printed: true } && PrintSettingText.Effect( heading ) is null
               && PrintSettingText.Label( heading ) == PrintSetupText.PrintSettingIndexTitle && PrintSettingText.Help( heading ) == PrintSetupText.PrintSettingIndexTitleHelp
               && panel.Editor( "indexTitle" ) is TextBox { Text: "Index" },
            "The index heading is not listed as an applied text field with its default, label and help" );
        ( ( TextBox ) panel.Editor( "indexTitle" )! ).Text = "Registar";
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.Profile.Values[ "indexTitle" ].Text == "Registar" && PrintProfileFile.Parse( studio.State.PrintProfile! ) == panel.Profile,
            "The index heading was not stored in the project's profile" );
        Assert.True( panel.UndoChange() && panel.Profile.Values.IsEmpty, "Undo did not take back the index heading" );
        ClosePrintSession( studio, untouched, "The printed index setting" );
    }

    // Issue #594 ("resolve at-source registry vs existing unstated bottom-of-page behavior by explicit spec decision";
    // "per-chapter numbering"; "collected-note headings"; GUI checks through real inspector events; native controls per
    // #399): the ribbon's print footnotes command reveals the footnote placement with the decided default, at the foot of
    // the page, and beside it the numbering and the notes heading, all applied without a not-applied notice. Choosing a
    // numbering and typing a heading in their inspector controls store them in the project's profile, and undo takes them
    // back one step at a time. Only the project's profile changes, never the book.
    [ AvaloniaFact( DisplayName = "The print footnotes command reveals the footnote placement at the foot of the page by default, and the numbering and notes heading are stored through the inspector and undone" ) ]
    public void PrintFootnoteSettings()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-footnotes" );
        Assert.True( panel.Editor( "footnotePlacement" ) is ComboBox { SelectedItem: ViewChoice<string> { Value: "bottom-of-page" }, IsKeyboardFocusWithin: true }
               && panel.StateOf( "footnotePlacement" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintChoiceBottomOfPage ),
            "The footnote placement is not revealed with the default at the foot of the page: " + panel.StateOf( "footnotePlacement" ) );
        foreach ( var key in PrintNoteSettings.SettingKeys )
        {
            Assert.True( panel.ShownKeys.Contains( key ) && PrintSettingRegistry.Find( key ) is { NotAppliedIssue: null, Printed: true } && PrintSettingText.Effect( PrintSettingRegistry.Find( key )! ) is null,
                $"The footnote setting {key} is not listed as an applied setting" );
        }

        var numbering = ( ComboBox ) panel.Editor( "footnoteNumbering" )!;
        Assert.True( numbering.Items.OfType<ViewChoice<string>>().Select( choice => choice.Caption ).SequenceEqual( [ PrintSetupText.PrintChoiceSource, PrintSetupText.PrintChoicePerChapter, PrintSetupText.PrintChoiceContinuous ] ),
            "The numbering does not offer the book's labels, per chapter and continuous" );
        numbering.SelectedItem = numbering.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "per-chapter" );
        Dispatcher.UIThread.RunJobs();
        ( ( TextBox ) panel.Editor( "footnoteTitle" )! ).Text = "Napomene";
        Dispatcher.UIThread.RunJobs();
        Assert.True( PrintNoteSettings.Read( panel.Profile ) == new PrintNoteSettings( PrintNotePlacement.BottomOfPage, PrintNoteNumbering.PerChapter, "Napomene" )
               && PrintProfileFile.Parse( studio.State.PrintProfile! ) == panel.Profile,
            "The numbering and the notes heading were not stored in the project's profile" );
        Assert.True( panel.UndoChange() && PrintNoteSettings.Read( panel.Profile ) is { Numbering: PrintNoteNumbering.PerChapter, Title: "Notes" }
               && panel.UndoChange() && panel.Profile.Values.IsEmpty,
            "Undo did not take back the heading and then the numbering" );
        ClosePrintSession( studio, untouched, "The footnote settings" );
    }

    // Issue #443 (engine-not-applied status; no fake effect; field/command consistency) and #442 (tooltips; no fake
    // effects): a setting the print does not apply yet says so with the issue that builds it in its inspector field, in the
    // tooltip of the ribbon command that states or reveals it and in the status after the command stores it, and the
    // inspector names the stated ones; a setting the print applies says none of this. Only the project's profile changes.
    [ AvaloniaFact( DisplayName = "The print settings inspector and ribbons say which settings the print does not apply yet with their issue, in the field, the tooltip and the status" ) ]
    public void PrintSettingEffects()
    {
        var ( studio, untouched ) = OpenUnstyledPrintSession();
        var panel = studio.PrintSettings;
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print" );

        // The fields: unwrapping waits for the heuristic processing toggle, and the reading start waits for #453. Issue #690 (output-copy
        // pipeline), changing this check of 7a2514ab: PrintPreparation applies the heuristics to the print, so heuristic processing
        // lost its "waits for #452" notice and fake margins (#453) now carry the not-applied coverage. A revealing
        // command opens the inspector and the category is then shown directly: since #452 (f60d0313) the print-heuristics
        // command opens the OCR heuristics review dialog instead of revealing its category, which
        // GuiSuite.OcrHeuristicReview.cs covers.
        Execute( studio, "print-input-encoding" );
        panel.Reveal( PrintSettingCategory.Heuristics );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.StateOf( "heuristics" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintSettingOff )
            && panel.StateOf( "unwrap" ) == Joined( UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintSettingOn ), UiText.Format( PrintSetupText.PrintSettingStateWaitsFor, Label( "heuristics" ) ) )
            && AutomationProperties.GetItemStatus( panel.Editor( "heuristics" )! ) == panel.StateOf( "heuristics" ),
            "The heuristic fields do not say how the print applies them: " + panel.StateOf( "unwrap" ) );
        // Issue #690 (#453 structure items), changing this check: PrintOutputFakeMargins applies fakeMargins to the print copy,
        // so the structure field that still waited for #453 was the reading start, startXpath. Issue #690 then applied startXpath
        // as well (the PDF opens at the element it selects), so the field now states only its inherited value, without a notice.
        panel.Reveal( PrintSettingCategory.StructureDetection );
        Dispatcher.UIThread.RunJobs();
        var start = PrintSettingRegistry.Find( "startXpath" )!;
        Assert.True( panel.StateOf( start.Key ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSettingText.Value( start, start.Default ) )
            && AutomationProperties.GetItemStatus( panel.Editor( start.Key )! ) == panel.StateOf( start.Key )
            && panel.StateOf( "fakeMargins" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintSettingOff ),
            "A structure field does not say whether the print applies it: " + panel.StateOf( "startXpath" ) );

        // Issue #443 (cosmetic): the inspector's filter and pin toggles are as wide as its Undo and Redo commands.
        studio.UpdateLayout();
        Assert.True( new Control[] { panel.ModifiedOnly, panel.KeepCategory, panel.Redo }.All( control => control.Bounds.Width == panel.Undo.Bounds.Width ) && panel.Undo.Bounds.Width > 0,
            "The inspector's toolbar commands differ in width: " + panel.ModifiedOnly.Bounds.Width + " / " + panel.Undo.Bounds.Width );

        // The unit changes only the interface, and the gutter and the page offsets reach the print. Issue #416 (V17 oddEven), changing
        // this check of 7a2514ab: PrintMargins now applies the odd/even shift, so its "waits for #416" notice is gone like the gutter's.
        panel.Reveal( PrintSettingCategory.PageSetup );
        Assert.True( panel.StateOf( "unit" ) == Joined( UiText.Format( PrintSetupText.PrintSettingStateInherited, "mm" ), PrintSetupText.PrintSettingStateInterfaceOnly )
            && new[] { "gutter", "oddEven" }.All( key => panel.StateOf( key ) == UiText.Format( PrintSetupText.PrintSettingStateInherited,
                PrintSettingText.Value( PrintSettingRegistry.Find( key )!, PrintSettingRegistry.Find( key )!.Default ) ) ),
            "The unit, the gutter or the page offsets do not say how the print uses them: " + panel.StateOf( "unit" ) );

        // The ribbon: a toggle the print does not apply says so beside its state, a field in its status tooltip and a
        // revealing command beside its name; an applied toggle keeps its plain tooltip. Issue #690 (#453 structure items), changing
        // this check: PrintOutputStructure applies the break XPath to the print copy, so the page-break rules command lost its
        // "not applied (#453)" notice, and PrintOutputFakeMargins did the same for fake margins; the PDF link marks (#596) now carry
        // the not-applied toggle coverage. Issue #596 (debugLinks), changing this check again: the print outlines the links now, so
        // no print toggle waits for an issue; the copies field (#418) carries the not-applied coverage of the ribbon and the inspector.
        Assert.True( Equals( Tip( "print-mark-links" ), Joined( Title( "print-mark-links" ), ControlsText.CommandStateOff ) )
            && Equals( Tip( "print-fake-margins" ), Joined( Title( "print-fake-margins" ), ControlsText.CommandStateOff ) )
            && Equals( Tip( "print-heuristics-enable" ), Joined( Title( "print-heuristics-enable" ), ControlsText.CommandStateOff ) )
            && Equals( Tip( "print-page-break-rules" ), Title( "print-page-break-rules" ) )
            && ( ToolTip.GetTip( studio.Commands[ "print-copies" ].OfType<NumericUpDown>().Single() ) as string )!.EndsWith( NotApplied( 418 ), StringComparison.Ordinal )
            && Equals( Tip( "print-hyphenation" ), Joined( Title( "print-hyphenation" ), ControlsText.CommandStateOff ) ),
            "A print command does not say whether the print applies its setting: " + Tip( "print-mark-links" ) );

        // A stated setting the print does not apply is named by the inspector, with the issue a command storing it would give;
        // running the toggles stores them and the status says that the print uses them.
        var copies = PrintSettingRegistry.Find( "copies" )!;
        panel.Reveal( PrintSettingCategory.SheetAndBinding );
        Dispatcher.UIThread.RunJobs();
        ( ( NumericUpDown ) panel.Editor( copies.Key )! ).Value = 2m;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.Status.Text == UiText.Format( PrintSetupText.PrintSettingsStored, panel.Profile.Name ) + " " + UiText.Format( PrintSetupText.PrintSettingsStatesNotApplied, 1, Label( copies.Key ) )
            && PrintSettingText.Stored( copies, PrintSettingValue.Of( 2m ) ) == UiText.Format( PrintSetupText.PrintSettingStoredNotApplied, Label( copies.Key ), PrintSettingText.Value( copies, PrintSettingValue.Of( 2m ) ), 418 ),
            "Stating copies did not say that the print does not apply them yet: " + panel.Status.Text );
        foreach ( var ( command, key ) in new[]
        {
            ( "print-mark-links", "debugLinks" ), ( "print-heuristics-enable", "heuristics" ), ( "print-hyphenation", "hyphenation" )
        } )
        {
            Execute( studio, command );
            Assert.True( studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintSettingStored, Label( key ), PrintSetupText.PrintSettingOn )
                && Equals( Tip( command ), Joined( Title( command ), ControlsText.CommandStateOn ) )
                && panel.Status.Text!.EndsWith( UiText.Format( PrintSetupText.PrintSettingsStatesNotApplied, 1, Label( copies.Key ) ), StringComparison.Ordinal ),
                $"Storing {key} did not say that the print uses it: " + studio.GlobalStatus.Text );
        }

        Assert.True( panel.UndoChange() && panel.UndoChange() && panel.UndoChange() && panel.UndoChange() && panel.Profile.Values.IsEmpty && panel.Status.Text == UiText.Format( PrintSetupText.PrintSettingsStored, panel.Profile.Name ),
            "Undo did not return the profile before the copies and the three toggles" );
        ClosePrintSession( studio, untouched, "A print setting's effect notice" );
        return;
        string Label( string key ) => PrintSettingText.Label( PrintSettingRegistry.Find( key )! );
        string Title( string id ) => PrintRibbonCommands.Create().Single( command => command.Id == id ).Title;
        string NotApplied( int issue ) => UiText.Format( PrintSetupText.PrintSettingStateNotApplied, issue );
        string Joined( params string[] parts ) => parts.Aggregate( ( text, part ) => UiText.Format( ControlsText.TwoPartDetail, text, part ) );
        object? Tip( string id ) => ToolTip.GetTip( studio.Commands[ id ][ 0 ] );
    }

    // Issue #443 (contextual dependencies; focus) and #448 (mutually exclusive no-space and blank-line modes): switching on
    // one spacing mode in the inspector switches the other off in the same undo step and shows it at once, with the focus
    // kept on the field; a field whose value another field decides, such as the paper of a device-sized document, shows its
    // new value without listing the category again; and a profile file stating both modes reports the conflict at both.
    [ AvaloniaFact( DisplayName = "The print settings inspector switches off the excluded spacing mode in one undo step, shows dependent values at once and reports a stated conflict" ) ]
    public void PrintSettingDependencies()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-paragraph-settings" );

        Toggle( "noParaSpace" ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var spaced = panel.Profile;
        Assert.True( PrintProfiles.Value( spaced, "noParaSpace" ).Flag && panel.StateOf( "blankLineSize" )!.Contains( UiText.Format( PrintSetupText.PrintSettingStateWaitsFor, PrintSettingText.Label( Definition( "blankLine" ) ) ), StringComparison.Ordinal ),
            "No paragraph spacing was not stated, or the blank line size does not say it waits for the blank line" );
        Toggle( "blankLine" ).Focus();
        Toggle( "blankLine" ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True( PrintProfiles.Value( panel.Profile, "blankLine" ).Flag && !PrintProfiles.States( panel.Profile, "noParaSpace" ) && Toggle( "noParaSpace" ).IsChecked == false
            && Toggle( "blankLine" ).IsKeyboardFocusWithin && panel.StateOf( "noParaSpace" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSetupText.PrintSettingOff )
            && panel.StateOf( "blankLineSize" ) == UiText.Format( PrintSetupText.PrintSettingStateInherited, PrintSettingText.Value( Definition( "blankLineSize" ), Definition( "blankLineSize" ).Default ) )
            && PrintProfileFile.Parse( studio.State.PrintProfile! ) == panel.Profile
            && AutomationProperties.GetName( panel.Undo ) == UiText.Format( PrintSetupText.PrintSettingsUndoNamed, UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( Definition( "blankLine" ) ) ) ),
            "Switching on the blank line did not switch no paragraph spacing off at once, in one step, with the focus kept" );
        panel.Undo.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( panel.Profile == spaced && Toggle( "noParaSpace" ).IsChecked == true && Toggle( "blankLine" ).IsChecked == false, "One undo did not return both spacing modes" );

        // The paper of a document sized to the output device follows the device as soon as the toggle is switched on.
        panel.Reveal( PrintSettingCategory.PageSetup );
        var output = ( ComboBox ) panel.Editor( "outputProfile" )!;
        output.SelectedItem = output.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "kindle_pw" );
        Toggle( "profileSize" ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var device = PrintPageSizes.DevicePaper( "kindle_pw" )!;
        Assert.True( panel.PaperPickerOf( "paper" )!.CustomWidth.Value == PaperUnits.FromMicrometers( device.WidthMicrometers, PaperUnit.Millimeter )
            && panel.StatusOf( "paper" ).Kind == PrintSettingStatusKind.Device && panel.StateOf( "paper" ) == PrintSettingText.Status( panel.StatusOf( "paper" ) ),
            "The paper picker did not show the device's page when the document was sized to the device" );

        // A profile file stating both modes keeps them, and each field names the other and says the print applies neither.
        var both = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Create( "oba", "Oba" ), "noParaSpace", PrintSettingValue.Of( true ) ), "blankLine", PrintSettingValue.Of( true ) );
        ImportPrintProfileFile( studio, "both.bpprint", PrintProfileFile.Serialize( both ) );
        panel.Reveal( PrintSettingCategory.Paragraphs );
        Assert.True( panel.Profile == both
            && panel.StateOf( "noParaSpace" ) == Conflict( "noParaSpace", "blankLine" ) && panel.StateOf( "blankLine" ) == Conflict( "blankLine", "noParaSpace" ),
            "A profile stating both spacing modes does not report the conflict at both fields: " + panel.StateOf( "noParaSpace" ) );
        ClosePrintSession( studio, untouched, "A dependent print setting" );
        return;

        PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key )!;
        CheckBox Toggle( string key ) => ( CheckBox ) panel.Editor( key )!;

        string Conflict( string key, string other ) => UiText.Format( ControlsText.TwoPartDetail,
            UiText.Format( PrintSetupText.PrintSettingStateChanged, PrintSettingText.Value( Definition( key ), Definition( key ).Default ) ),
            UiText.Format( PrintSetupText.PrintSettingStateConflict, PrintSettingText.Label( Definition( other ) ) ) );
    }

    // Issue #443 (errors at the field; search, focus) and #450 (inspector diagnostics for print-only CSS and filter names):
    // what the print takes no part of in the print-only CSS or the further property names is listed under the field as it is
    // typed, read with the field's status by assistive technology, and goes once the value is corrected.
    [ AvaloniaFact( DisplayName = "The print settings inspector lists the print-only CSS and property name problems under their fields as they are typed and clears them once corrected" ) ]
    public void PrintSettingDiagnostics()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-css" );
        var css = ( TextBox ) panel.Editor( "extraCss" )!;
        Assert.True( panel.ShownCategory == PrintSettingCategory.Css && css.IsKeyboardFocusWithin && panel.ProblemsOf( "extraCss" ) is null, "Print CSS did not reveal its field without problems" );

        css.Text = "@import 'x.css';\nh1 { background: url(a.png) }";
        Dispatcher.UIThread.RunJobs();
        var refused = string.Join( Environment.NewLine, ErrorText.Format( PrintModelText.PrintOnlyCssImportRefused, 1 ), ErrorText.Format( PrintModelText.PrintOnlyCssResourceRefused, 2, "background" ) );
        Assert.True( panel.ProblemsOf( "extraCss" ) == refused
            && AutomationProperties.GetItemStatus( css ) == UiText.Format( ControlsText.TwoPartDetail,
                UiText.Format( ControlsText.TwoPartDetail, panel.StateOf( "extraCss" ), ErrorText.Format( PrintModelText.PrintOnlyCssImportRefused, 1 ) ),
                ErrorText.Format( PrintModelText.PrintOnlyCssResourceRefused, 2, "background" ) ),
            "The refused print-only CSS is not listed under its field: " + panel.ProblemsOf( "extraCss" ) );
        var other = ( TextBox ) panel.Editor( "otherCss" )!;
        other.Text = "margin-left, 1bad";
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ProblemsOf( "otherCss" ) == ErrorText.Format( PrintModelText.PrintStylePropertyNameNotValid, "1bad" ) && panel.ProblemsOf( "extraCss" ) == refused,
            "A property name that is no property is not listed under its field" );

        css.Text = "h1 { color: navy }";
        other.Text = "margin-left";
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ProblemsOf( "extraCss" ) is null && panel.ProblemsOf( "otherCss" ) is null && PrintProfiles.Value( panel.Profile, "extraCss" ).Text == "h1 { color: navy }",
            "Corrected values still list problems" );
        ClosePrintSession( studio, untouched, "A print CSS diagnostic" );
    }

    /// <summary>
    /// Opens the unstyled fixture book with no kept print profile, and says whether only the project's print profile
    /// changed since: the books and the revision's draft are as they were.
    /// </summary>
    private ( StudioWindow Studio, Func<bool> Untouched ) OpenUnstyledPrintSession()
    {
        var ( studio, booksPreserved, _, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        return ( studio, () => PrintSessionUntouched( studio, draft, booksPreserved ) );
    }

    // Shared by the print setting dependency, diagnostics, contents fallback (#589) and printed index (#595) tests: one owner for opening the unstyled print session,
    // taking its inspector, entering the Print workspace and running the command that reveals the tested fields,
    // required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private ( StudioWindow Studio, Func<bool> Untouched, PrintSettingsPanel Panel ) OpenUnstyledPrintInspector( string revealCommand )
    {
        var ( studio, untouched ) = OpenUnstyledPrintSession();
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print" );
        Execute( studio, revealCommand );
        Dispatcher.UIThread.RunJobs();
        return ( studio, untouched, panel );
    }
}
