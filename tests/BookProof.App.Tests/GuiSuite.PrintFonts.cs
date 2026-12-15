using Vipl.BookProof.App.Print;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #592 ("installed font enumeration/selector"; #447 "real installed font selector", "missing font warning"): the
    // inspector's font field offers its listed families and then every family the print engine finds installed; choosing an
    // installed family states it, a stated family that is not installed is shown with the print's warning under the field,
    // and the field's reset returns the default without a warning, all without changing the book.
    private void PrintInstalledFontSelector() => Test( "The print font field offers the installed font families, states a chosen one, warns about a stated family that is not installed and resets",
        () =>
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-font-options" );
        var definition = PrintSettingRegistry.Find( "font" )!;
        var installed = PrintEngine.InstalledFonts;
        var offered = Offered();
        Check( panel.ShownCategory == PrintSettingCategory.Fonts && offered.Take( definition.Choices.Length ).SequenceEqual( definition.Choices )
                                                                 && installed.Families.All( family => offered.Contains( family, StringComparer.OrdinalIgnoreCase ) ),
            "The font field does not offer its listed families and then the installed ones: " + string.Join( ", ", offered ) );
        Check( panel.ProblemsOf( "font" ) is null, "The default font reports a problem: " + panel.ProblemsOf( "font" ) );

        if ( installed.Families.FirstOrDefault( family => !definition.Choices.Contains( family, StringComparer.OrdinalIgnoreCase ) ) is { } chosen )
        {
            Field().SelectedItem = Field().Items.OfType<ViewChoice<string>>().First( choice => choice.Value == chosen );
            Dispatcher.UIThread.RunJobs();
            var expected = installed.Problems( chosen );
            Check( Value() == chosen && ( panel.ProblemsOf( "font" ) ?? "" ) == string.Join( Environment.NewLine, expected ),
                $"Choosing the installed family {chosen} did not state it with the print's report: {Value()} / {panel.ProblemsOf( "font" )}" );
        }

        const string missing = "Nepostojeća familija 592";
        panel.Show( PrintProfiles.Set( panel.Profile, "font", PrintSettingValue.Of( missing ) ) );
        Dispatcher.UIThread.RunJobs();
        Check( Field().SelectedItem is ViewChoice<string> { Value: missing } && panel.ProblemsOf( "font" ) == ErrorText.Format( PrintModelText.PrintFontFamilyNotAvailable, missing ),
            "A stated family that is not installed is not shown with the print's warning: " + panel.ProblemsOf( "font" ) );

        panel.ResetOf( "font" )!.RaiseEvent( new( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Check( Value() == definition.Default.Text && panel.ProblemsOf( "font" ) is null && !panel.Profile.Values.ContainsKey( "font" ),
            "Resetting the font field did not return the default without a warning: " + Value() );
        ClosePrintSession( studio, untouched, "An installed font choice" );
        return;

        ComboBox Field() => ( ComboBox ) panel.Editor( "font" )!;

        string[] Offered() => [ .. Field().Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];

        string Value() => PrintProfiles.Value( panel.Profile, "font" ).Text;
    } );
}
