using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Controls;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>Issue #416 (margin presets, mirrored book margins, gutter and page setup): the presets and the editable edges in the inspector and behind the ribbon's Margins button.</summary>
public sealed class MarginPickerTests
{
    /// <summary>The settings inspector of a profile with these margins on this paper, measured in this unit.</summary>
    private static PrintSettingsPanel Inspector( string margins, string unit = "mm", string paper = "A5" )
    {
        RibbonMenu.LoadStyles();
        PrintSettingsPanel panel = new( new NameScope(), new Favorites() );
        var profile = PrintProfiles.Create( "novel", "Novel" );
        profile = PrintProfiles.Set( profile, "unit", PrintSettingValue.Of( unit ) );
        profile = PrintProfiles.Set( profile, "paper", PrintSettingValue.Of( paper ) );
        panel.Show( PrintProfiles.Set( profile, "margin", PrintSettingValue.Of( margins ) ) );
        return panel;
    }

    private static MarginPicker Picker( PrintSettingsPanel panel ) => panel.MarginPickerOf( "margin" )!;

    private static string Stated( PrintSettingsPanel panel ) => PrintProfiles.Value( panel.Profile, "margin" ).Text;

    // #416: "common named presets"; "exact values"; "custom units". Every preset has its own name in each interface language,
    // and its edges are the exact lengths in the profile's unit, named inside and outside where they mirror.
    [ Theory( DisplayName = "Every margin preset has a distinct name in each language and shows its exact edges in the chosen unit" ) ]
    [ InlineData( "en" ) ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void NamesPresets( string language )
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        var names = PrintMargins.All.Select( PrintSettingText.MarginName ).ToArray();
        Assert.Equal( PrintMargins.All.Length, names.Distinct( StringComparer.CurrentCulture ).Count() );
        Assert.DoesNotContain( PrintSetupText.PrintMarginCustom, names );
        if ( language != "en" )
            return;

        Assert.Equal( "Moderate · Top 1 · right 0.75 · bottom 1 · left 0.75 in", PrintSettingText.Margins( PrintMargins.Find( "moderate" )!, PaperUnit.Inch ) );
        Assert.Equal( "Mirrored book · Top 18 · outside 16 · bottom 22 · inside 23 mm", PrintSettingText.Margins( PrintMargins.Find( "mirrored-book" )!, PaperUnit.Millimeter ) );
        Assert.Equal( "15 mm · 15 mm on every side", PrintSettingText.Margins( PrintMargins.Find( "metric-15" )!, PaperUnit.Millimeter ) );
        Assert.Equal( "Custom · Top 1 · right 2 · bottom 3 · left 4 mm", PrintSettingText.Value( PrintSettingRegistry.Find( "margin" )!, PrintSettingValue.Of( "custom:1000,2000,3000,4000" ) ) );
    }

    // #416: "current selection"; "make user presets editable"; "avoid repeated rounding" (#415). Picking a preset states its
    // identifier. Editing one edge in inches states custom margins whose other edges keep their whole micrometers, although
    // 16, 22 and 23 mm have no exact value in inches; typing the edges of a preset states that preset again. Every edit of
    // the field extends one undo step, as in any other field.
    [ AvaloniaFact( DisplayName = "The margin picker states a picked preset, an edited edge as custom margins without rounding the others, and a preset again once the edges are its own, all in one undo step" ) ]
    public void StatesPresetsAndEdges()
    {
        var panel = Inspector( "mirrored-book", "in" );
        var initial = panel.Profile;
        Assert.Equal( PrintMargins.All.Select( preset => preset.Id ), Listed( panel ) );
        Assert.Equal( "mirrored-book", Selected( panel ) );
        Assert.False( panel.UndoChange() );

        const string custom = "custom:25400,16000,22000,23000,mirrored";
        Picker( panel ).Top.Value = 1;
        Assert.Equal( custom, Stated( panel ) );
        Assert.Equal( custom, Selected( panel ) );
        Assert.Equal( custom, Listed( panel )[ 0 ] );

        Pick( panel, "narrow" );
        Assert.Equal( "narrow", Stated( panel ) );
        Assert.Equal( 0.5m, Picker( panel ).Left.Value );
        Assert.DoesNotContain( custom, Listed( panel ) );

        ( Picker( panel ).Top.Value, Picker( panel ).Bottom.Value, Picker( panel ).Left.Value ) = ( 1, 1, 1 );
        Assert.Equal( "custom:25400,12700,25400,25400", Stated( panel ) );
        Picker( panel ).Right.Value = 1;
        Assert.Equal( "normal", Stated( panel ) );

        Assert.True( panel.UndoChange() );
        Assert.Equal( initial, panel.Profile );
        Assert.False( panel.UndoChange() );
    }

    // #416: "inside/outside"; "mirrored inner/outer". The side edges are named for what they are, and turning the mirror on
    // keeps all four lengths.
    [ AvaloniaFact( DisplayName = "The side edges are left and right, or inside and outside once the margins mirror on facing pages" ) ]
    public void NamesSidesByMirroring()
    {
        var panel = Inspector( "moderate" );
        Assert.Equal( ( "Left (mm)", "Right (mm)" ), Picker( panel ).SideNames );
        Picker( panel ).Mirrored.IsChecked = true;
        Assert.Equal( "custom:25400,19050,25400,19050,mirrored", Stated( panel ) );
        Assert.Equal( ( "Inside (mm)", "Outside (mm)" ), Picker( panel ).SideNames );
        Assert.Equal( "Inside (mm)", AutomationProperties.GetName( Picker( panel ).Left ) );
        Picker( panel ).Mirrored.IsChecked = false;
        Assert.Equal( "moderate", Stated( panel ) );
    }

    // #416: "no silent clamping". A text the profile holds that names no margins is listed as written and changes nothing by
    // being shown; the edges beside it are the ones the print falls back to.
    [ AvaloniaFact( DisplayName = "A margin text that names no margins stays listed as written beside the edges the print uses instead" ) ]
    public void KeepsUnknownText()
    {
        var panel = Inspector( "letterpress" );
        var picker = Picker( panel );
        Assert.Equal( "letterpress", Selected( panel ) );
        Assert.Equal( ( 18m, 16m, 22m, 23m ), ( picker.Top.Value, picker.Right.Value, picker.Bottom.Value, picker.Left.Value ) );
        Assert.Equal( "letterpress", Stated( panel ) );
        Assert.False( panel.UndoChange() );
    }

    // #416: "Include proportional/classical book design presets only with documented formula and clear names"; "exact
    // values"; "make user presets editable". The name of the ninths comes with the parts of the page they are, and the fields
    // show the lengths of those parts on the page as it is now. Another paper changes the lengths and not the setting; an
    // edited edge states the lengths, and the lengths of the ninths state the ninths again.
    [ AvaloniaFact( DisplayName = "Proportional margins show their lengths on the profile's page, follow another paper without being restated and become custom lengths once an edge is edited" ) ]
    public void FollowsPage()
    {
        var panel = Inspector( "classical-ninths" );
        Assert.Equal( "Classical ninths · Top 1/9 · outside 2/9 · bottom 2/9 · inside 1/9 of the page", PrintSettingText.Margins( PrintMargins.Find( "classical-ninths" )!, PaperUnit.Millimeter ) );
        Assert.Equal( ( 23.333m, 32.888m, 46.666m, 16.444m ), Edges() );
        Assert.True( Picker( panel ).Mirrored.IsChecked );

        var papers = panel.PaperPickerOf( "paper" )!.Formats;
        papers.SelectedItem = papers.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == "A4" );
        Assert.Equal( ( 33m, 46.666m, 66m, 23.333m ), Edges() );
        Assert.Equal( "classical-ninths", Stated( panel ) );

        Picker( panel ).Top.Value = 30;
        Assert.Equal( "custom:30000,46666,66000,23333,mirrored", Stated( panel ) );
        Picker( panel ).Top.Value = 33;
        Assert.Equal( "classical-ninths", Stated( panel ) );
        return;

        ( decimal? Top, decimal? Right, decimal? Bottom, decimal? Left ) Edges() => ( Picker( panel ).Top.Value, Picker( panel ).Right.Value, Picker( panel ).Bottom.Value, Picker( panel ).Left.Value );
    }

    // #416: "large/small formats"; "show meaningful warnings, no silent clamping". Two ninths of an A0 sheet are wider than
    // custom margins may be, so an edited edge could not be stated. The fields then show the lengths and take no edit, the
    // line below them says why, and the presets stay available; on a page where the edges can be stated they open again.
    [ AvaloniaFact( DisplayName = "Margins wider than custom ones may be are shown but not edited, with the reason below them, until another preset or page makes them editable" ) ]
    public void ExplainsEdgeLimit()
    {
        var panel = Inspector( "classical-ninths", paper: "A0" );
        Assert.Equal( 264.222m, Picker( panel ).Bottom.Value );
        Assert.Equal( "Custom margins are at most 200 mm wide. Choose another preset to edit its edges.", Picker( panel ).Limit );
        Assert.False( Picker( panel ).Top.IsEffectivelyEnabled || Picker( panel ).Mirrored.IsEffectivelyEnabled );
        Assert.False( panel.UndoChange() );

        Pick( panel, "wide" );
        Assert.Null( Picker( panel ).Limit );
        Assert.True( Picker( panel ).Top.IsEffectivelyEnabled && Picker( panel ).Mirrored.IsEffectivelyEnabled );
        Assert.Equal( "wide", Stated( panel ) );
    }

    // #416: "compact Margins dropdown with common named presets, visual diagrams, exact values, current selection and
    // More/Custom"; "Change updates preview"; "undo or revert profile". The ribbon button opens the presets for the profile as
    // it stands, one click is one undoable edit of the inspector's profile, and the last row is the host's own command
    // button, which reveals the edges.
    [ AvaloniaFact( DisplayName = "The ribbon's Margins button offers every preset with the current one marked, edits the profile in one undoable step and ends with the command for custom margins" ) ]
    public void RibbonOffersPresets()
    {
        PrintSettingsPanel panel = new( new NameScope(), new Favorites() );
        using RibbonMenu menu = new( panel, "print-margins" );
        Assert.Equal( menu.Ribbon.Commands[ "print-margins" ].Title, AutomationProperties.GetName( menu.Opener ) );
        Assert.Equal( ( "print-margins", PrintSetupText.PrintMarginCustomCommand ), Assert.Single( menu.Placed.Select( command => ( command.Id, command.Label ) ) ) );

        menu.Open();
        Assert.Equal( PrintMargins.All.Select( preset => preset.Id ), menu.Choices.Select( preset => preset.Tag ) );
        Assert.Equal( [ "mirrored-book" ], menu.Marked );
        CheckSketches( menu.Choices );

        var initial = panel.Profile;
        menu.Choose( "wide" );
        Assert.Equal( "wide", PrintProfiles.Value( panel.Profile, "margin" ).Text );
        Assert.True( panel.UndoChange() );
        Assert.Equal( initial, panel.Profile );
        Assert.False( panel.UndoChange() );
        Assert.True( panel.RedoChange() );
        menu.Open();
        Assert.Equal( [ "wide" ], menu.Marked );
    }

    /// <summary>
    /// #416: "visual diagrams"; "preview diagrams". A sketch is the A5 page of the profile in proportion with the text area
    /// the margins leave. Mirrored margins are drawn on two facing pages with the inside edges at the fold.
    /// </summary>
    private static void CheckSketches( Button[] presets )
    {
        var ( page, text ) = Assert.Single( Pages( "moderate" ) );
        Assert.Equal( 148.0 / 210, page.Width / page.Height, 0.001 );
        Assert.Equal( ( 148 - 2 * 19.05 ) / 148, text.Width / page.Width, 0.001 );
        Assert.Equal( 25.4 / 210, ( text.Top - page.Top ) / page.Height, 0.001 );

        var facing = Pages( "mirrored-book" );
        Assert.Equal( 2, facing.Length );
        var ( ( evenPage, evenText ), ( oddPage, oddText ) ) = ( facing[ 0 ], facing[ 1 ] );
        Assert.Equal( evenPage.Right, oddPage.Left, 0.001 );
        Assert.Equal( 23.0 / 148, ( evenPage.Right - evenText.Right ) / evenPage.Width, 0.001 );
        Assert.Equal( 23.0 / 148, ( oddText.Left - oddPage.Left ) / oddPage.Width, 0.001 );
        Assert.Equal( 16.0 / 148, ( oddPage.Right - oddText.Right ) / oddPage.Width, 0.001 );
        var ( ninthsPage, ninthsText ) = Pages( "classical-ninths" )[ 1 ];
        Assert.Equal( 1.0 / 9, ( ninthsText.Left - ninthsPage.Left ) / ninthsPage.Width, 0.001 );
        Assert.Equal( 2.0 / 9, ( ninthsPage.Bottom - ninthsText.Bottom ) / ninthsPage.Height, 0.001 );
        return;

        ImmutableArray<( Rect Page, Rect Text )> Pages( string value ) =>
            presets.Single( preset => Equals( preset.Tag, value ) ).GetLogicalDescendants().OfType<MarginSketch>().Single().Pages();
    }

    // #416: "visual diagrams"; #427 (acceptance audit): the sketches show the margins on the page that is printed. A book
    // whose @page rule states the paper prints on it while the profile states none (#444), and the menu sketched the
    // profile's default paper instead, unlike the inspector's own list.
    [ AvaloniaFact( DisplayName = "The ribbon's Margins menu sketches the presets on the paper the book's own page rule states" ) ]
    public void RibbonSketchesPaperOfBook()
    {
        PrintSettingsPanel panel = new( new NameScope(), new Favorites() );
        using RibbonMenu menu = new( panel, "print-margins" );
        panel.ShowBookStyle( PrintAuthorStyle.Read( [ "@page { size: A4 landscape }" ], cancellationToken: TestContext.Current.CancellationToken ), true );
        menu.Open();
        Assert.Equal( 297.0 / 210, Proportion(), 0.001 );

        panel.ShowBookStyle( PrintAuthorStyle.None, true );
        menu.Open();
        Assert.Equal( 148.0 / 210, Proportion(), 0.001 );
        return;

        double Proportion()
        {
            var page = menu.Choices.Single( preset => preset.Tag is "moderate" ).GetLogicalDescendants().OfType<MarginSketch>().Single().Pages().Single().Page;
            return page.Width / page.Height;
        }
    }

    // #416: "Test page parity"; "printer capability warning". A shift can push only the even pages into the printer's edge,
    // which the preflight of the pages now finds. The same margins on sheets are inside the printable area, so the preflight
    // of the sheets does not repeat it.
    [ Fact( DisplayName = "The preflight finds margins that reach the printer's edge on even pages only, for pages and not for sheets" ) ]
    public void PreflightChecksBothParities()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        var profile = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "margin", PrintSettingValue.Of( "narrow" ) ), "oddEven", PrintSettingValue.Of( - 12m ) );
        const double pointsPerMillimetre = 72 / 25.4;
        var sheets = PrintImpositionPlan.Create( 2, 148_000, 210_000, PrintImpositionSettings.Read( profile ) );
        PrintArtifacts print = new( [ 1 ], [ 1 ], 2, 148 * pointsPerMillimetre, 210 * pointsPerMillimetre, sheets, [], [] );
        PrintPreflightItem warning = new( PrintPreflightSeverity.Warning, PrintSetupText.PrintPreviewTextInPrinterMargin );
        Assert.Contains( warning, PrintPreflightReport.Create( print, profile, PrintPreviewSurface.Pages ).Items );
        Assert.DoesNotContain( warning, PrintPreflightReport.Create( print, profile, PrintPreviewSurface.Sheets ).Items );
        Assert.DoesNotContain( warning, PrintPreflightReport.Create( print with
        {
            PageCount = 1
        }, profile, PrintPreviewSurface.Pages ).Items );
    }

    private static string[] Listed( PrintSettingsPanel panel ) => [ .. Picker( panel ).Presets.Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];

    private static string? Selected( PrintSettingsPanel panel ) => ( Picker( panel ).Presets.SelectedItem as ViewChoice<string> )?.Value;

    private static void Pick( PrintSettingsPanel panel, string value )
    {
        var presets = Picker( panel ).Presets;
        presets.SelectedItem = presets.Items.OfType<ViewChoice<string>>().Single( choice => choice.Value == value );
    }
}
