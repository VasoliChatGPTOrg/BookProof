using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #592 ("installed font enumeration/selector"; #447 "real installed font selector", "missing font warning"): the
    // inspector's font field offers its listed families and then every family the print engine finds installed; choosing an
    // installed family states it, a stated family that is not installed is shown with the print's warning under the field,
    // and the field's reset returns the default without a warning, all without changing the book.
    [ AvaloniaFact( DisplayName = "The print font field offers the installed font families, states a chosen one, warns about a stated family that is not installed and resets" ) ]
    public void PrintInstalledFontSelector()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-font-options" );
        var definition = PrintSettingRegistry.Find( "font" )!;
        var installed = PrintEngine.InstalledFonts;
        var offered = Offered();
        Assert.True( panel.ShownCategory == PrintSettingCategory.Fonts && offered.Take( definition.Choices.Length ).SequenceEqual( definition.Choices )
                                                                 && installed.Families.All( family => offered.Contains( family, StringComparer.OrdinalIgnoreCase ) ),
            "The font field does not offer its listed families and then the installed ones: " + string.Join( ", ", offered ) );
        Assert.True( panel.ProblemsOf( "font" ) is null, "The default font reports a problem: " + panel.ProblemsOf( "font" ) );

        if ( installed.Families.FirstOrDefault( family => !definition.Choices.Contains( family, StringComparer.OrdinalIgnoreCase ) ) is { } chosen )
        {
            Field().SelectedItem = Field().Items.OfType<ViewChoice<string>>().First( choice => choice.Value == chosen );
            Dispatcher.UIThread.RunJobs();
            var expected = installed.Problems( chosen );
            Assert.True( Value() == chosen && ( panel.ProblemsOf( "font" ) ?? "" ) == string.Join( Environment.NewLine, expected ),
                $"Choosing the installed family {chosen} did not state it with the print's report: {Value()} / {panel.ProblemsOf( "font" )}" );
        }

        const string missing = "Nepostojeća familija 592";
        panel.Show( PrintProfiles.Set( panel.Profile, "font", PrintSettingValue.Of( missing ) ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Field().SelectedItem is ViewChoice<string> { Value: missing } && panel.ProblemsOf( "font" ) == ErrorText.Format( PrintModelText.PrintFontFamilyNotAvailable, missing ),
            "A stated family that is not installed is not shown with the print's warning: " + panel.ProblemsOf( "font" ) );

        panel.ResetOf( "font" )!.RaiseEvent( new( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Value() == definition.Default.Text && panel.ProblemsOf( "font" ) is null && !panel.Profile.Values.ContainsKey( "font" ),
            "Resetting the font field did not return the default without a warning: " + Value() );
        ClosePrintSession( studio, untouched, "An installed font choice" );
        return;

        ComboBox Field() => ( ComboBox ) panel.Editor( "font" )!;

        string[] Offered() => [ .. Field().Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];

        string Value() => PrintProfiles.Value( panel.Profile, "font" ).Text;
    }

    // Issue #688, from #592 ("installed-font selection"): the ribbon's font field offers the same families as the inspector's. It shows a family
    // the profile states although its own list does not name it, offers the installed ones when its list opens, without stating anything, and
    // keeps its width, so that a long name does not move the ribbon.
    [ AvaloniaFact( DisplayName = "The print ribbon's font field offers the installed families the inspector offers and shows any family the profile states" ) ]
    public void PrintRibbonFontField()
    {
        const string unlisted = "Porodica sa veoma dugačkim imenom koje nijedan spisak ne navodi";
        var ( studio, booksPreserved, _, draft ) = OpenWithoutPreference( PrintProfileStore.SettingsFileName );
        var panel = studio.PrintSettings;
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-print" );
        SelectRibbonPage( studio, StudioRibbonTab.PageLayout );
        Dispatcher.UIThread.RunJobs();
        var field = studio.Commands[ "print-font-family" ].OfType<ComboBox>().Single();
        var width = field.Bounds.Width;
        var listed = PrintSettingRegistry.Find( "font" )!.Choices;
        Assert.Equal( listed, Offered() );

        Execute( studio, "print-font-options" );
        panel.Change( PrintProfiles.Edit( panel.Profile, "font", PrintSettingValue.Of( unlisted ) ), "Font" );
        Assert.Equal( unlisted, ( field.SelectedItem as ViewChoice<string> )?.Value );
        var profile = panel.Profile;
        field.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var inspector = ( ( ComboBox ) panel.Editor( "font" )! ).Items.OfType<ViewChoice<string>>().Select( option => option.Value ).ToHashSet( StringComparer.Ordinal );
        Assert.NotEmpty( PrintEngine.InstalledFonts.Families );
        Assert.Equal( inspector.Order( StringComparer.Ordinal ), Offered().Order( StringComparer.Ordinal ) );
        Assert.Equal( unlisted, ( field.SelectedItem as ViewChoice<string> )?.Value );
        Assert.Equal( width, field.Bounds.Width );
        Assert.Same( profile, panel.Profile );

        var installed = PrintEngine.InstalledFonts.Families.First( family => !listed.Contains( family ) );
        SetPrintField( studio, "print-font-family", PrintSettingValue.Of( installed ) );
        Assert.Equal( installed, PrintProfiles.Value( PrintProfileFile.Parse( studio.State.PrintProfile! ), "font" ).Text );
        field.IsDropDownOpen = false;
        ClosePrintSession( studio, () => PrintSessionUntouched( studio, draft, booksPreserved ), "The font field" );
        return;

        IEnumerable<string> Offered() => field.Items.OfType<ViewChoice<string>>().Select( option => option.Value );
    }
}
