using System.Globalization;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    /// <summary>A book whose own class rules state a lower line height, an absolute one and a colour shorthand, beside the styled revision's body size and indent.</summary>
    private const string PrintPreviewCss = PrintBookCss + " .tight { line-height: 1 } .abs { line-height: 9pt } .note { background: #eee }";

    // Issue #587 ("effective computed preview"; "direct controls for minLeading/exactLine/noParaSpace/blankLine/
    // blankLineSize"; "element/class-specific minimum line height"; "review sourceCss default ... without silent source
    // edits"): each paragraph and CSS field says what the print makes of it with the other settings and the open book, as
    // the inspector's own fields and the ribbon's fields and toggles change it: the line height of the body text and the
    // setting that decides it, the space between paragraphs and the stated space a spacing mode replaces, the book's own
    // line heights the minimum raises or cannot compare, the shorthands that keep a filtered colour and the style attributes
    // the default leaves out. Assistive technology reads the same line; the book and the typed draft stay as they were.
    [ AvaloniaFact( DisplayName = "The print settings inspector shows the print's computed line height, paragraph spacing and effect on the book's own styles at each field as the inspector and the ribbon change them" ) ]
    public void PrintSettingComputedPreview()
    {
        var ( studio, untouched ) = OpenPrintStyledBook( PrintPreviewCss, "<p class='tight' style='color: navy'>Styled</p><p class='note'>Note</p>" );
        var panel = studio.PrintSettings;
        Execute( studio, "workspace-print", "print-paragraph-settings" );
        Dispatcher.UIThread.RunJobs();

        // The sample chapter's own p rule states a line height of 1.5, which the print keeps.
        var book = Line( PrintSetupText.PrintSettingComputedBookLine, 1.5m );
        Assert.True( panel.ShownCategory == PrintSettingCategory.Paragraphs && panel.ComputedOf( "leading" ) == book && panel.ComputedOf( "minLeading" ) == book
            && panel.ComputedOf( "exactLine" ) == book && panel.ComputedOf( "align" ) is null && panel.ComputedOf( "spaceAfter" ) is null
            && panel.ComputedOf( "noParaSpace" ) == PrintSetupText.PrintSettingComputedStatedSpacing
            && AutomationProperties.GetItemStatus( panel.Editor( "leading" )! ) == UiText.Format( ControlsText.TwoPartDetail, panel.StateOf( "leading" ), book ),
            "The paragraph fields do not show the book's line height and the stated spacing: " + panel.ComputedOf( "leading" ) );

        // The inspector's minimum keeps the book's higher line height and raises its lower class rule; the absolute one is counted.
        Number( "minLeading" ).Value = 140m;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ComputedOf( "minLeading" ) == Lines( book, UiText.Format( PrintSetupText.PrintSettingComputedRaised, 1 ), UiText.Format( PrintSetupText.PrintSettingComputedNotRaised, 1 ) )
            && panel.ComputedOf( "leading" ) == book,
            "The minimum line height does not show the book's rules it raises and cannot compare: " + panel.ComputedOf( "minLeading" ) );
        // A higher minimum, then the ribbon's line height field, then the inspector's exact line height decide in their
        // order of precedence.
        ( Action Edit, string Shown )[] decisions =
        [
            ( () => Number( "minLeading" ).Value = 160m, Line( PrintSetupText.PrintSettingComputedMinimumLine, 1.6m ) ),
            ( () => RibbonNumber( "print-line-height" ).Value = 2m, Line( PrintSetupText.PrintSettingComputedNormalLine, 2m ) ),
            ( () => Number( "exactLine" ).Value = 13m, Line( PrintSetupText.PrintSettingComputedExactLine, 13m ) )
        ];
        foreach ( var ( edit, shown ) in decisions )
        {
            edit();
            Dispatcher.UIThread.RunJobs();
            Assert.True( panel.ComputedOf( "leading" ) == shown && panel.ComputedOf( "exactLine" ) == shown, $"The computed line height is not {shown}: {panel.ComputedOf( "leading" )}" );
        }

        Assert.True( PrintProfiles.Value( panel.Profile, "leading" ).Number == 2m, "The ribbon's line height was not stated in the profile" );

        // A spacing mode replaces the stated space before and after, which say so, also for a value the ribbon states.
        Toggle( "blankLine" ).IsChecked = true;
        Number( "blankLineSize" ).Value = 0.8m;
        Dispatcher.UIThread.RunJobs();
        var unused = UiText.Format( PrintSetupText.PrintSettingComputedUnusedWhile, Label( "blankLine" ) );
        Assert.True( panel.ComputedOf( "blankLine" ) == Line( PrintSetupText.PrintSettingComputedBlankLine, 0.8m ) && panel.ComputedOf( "blankLineSize" ) == panel.ComputedOf( "blankLine" )
            && panel.ComputedOf( "spaceAfter" ) == unused && panel.ComputedOf( "spaceBefore" ) == unused,
            "The blank line does not show its size or the stated space it replaces: " + panel.ComputedOf( "spaceAfter" ) );
        Toggle( "noParaSpace" ).IsChecked = true;
        RibbonNumber( "print-space-after" ).Value = 1m;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ComputedOf( "noParaSpace" ) == PrintSetupText.PrintSettingComputedNoSpacing && Toggle( "blankLine" ).IsChecked == false
            && panel.ComputedOf( "spaceAfter" ) == UiText.Format( PrintSetupText.PrintSettingComputedUnusedWhile, Label( "noParaSpace" ) ) && PrintProfiles.Value( panel.Profile, "spaceAfter" ).Number == 1m,
            "No paragraph spacing does not show that the ribbon's space after is not used: " + panel.ComputedOf( "spaceAfter" ) );

        // The default leaves the book's style attribute out and says so; the ribbon's toggle keeps it. The colour filter
        // names the shorthand that keeps its colour.
        Execute( studio, "print-source-styles" );
        panel.Reveal( PrintSettingCategory.Css, focus: false );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ComputedOf( "sourceCss" ) is null && PrintProfiles.Value( panel.Profile, "sourceCss" ).Flag,
            "Keeping the book's style attributes still says they are left out" );
        Execute( studio, "print-source-styles" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ComputedOf( "sourceCss" ) == UiText.Format( PrintSetupText.PrintSettingComputedStyleAttributesLeftOut, 1 ) && panel.ComputedOf( "filterColors" ) is null,
            "The default does not say that the print leaves out the book's style attribute: " + panel.ComputedOf( "sourceCss" ) );
        Toggle( "filterColors" ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ComputedOf( "filterColors" ) == UiText.Format( PrintSetupText.PrintSettingComputedNotFiltered, 1 ),
            "The colour filter does not name the shorthand that keeps its colour: " + panel.ComputedOf( "filterColors" ) );
        CloseUntouchedPrintBook( studio, untouched, "The computed print preview changed the book or the draft" );
        return;

        NumericUpDown Number( string key ) => ( NumericUpDown ) panel.Editor( key )!;
        CheckBox Toggle( string key ) => ( CheckBox ) panel.Editor( key )!;
        NumericUpDown RibbonNumber( string id ) => studio.Commands[ id ].OfType<NumericUpDown>().Single();
        string Label( string key ) => PrintSettingText.Label( PrintSettingRegistry.Find( key )! );
        static string Line( string text, decimal amount ) => UiText.Format( text, amount.ToString( CultureInfo.CurrentCulture ) );
        static string Lines( params string[] lines ) => string.Join( Environment.NewLine, lines );
    }
}
