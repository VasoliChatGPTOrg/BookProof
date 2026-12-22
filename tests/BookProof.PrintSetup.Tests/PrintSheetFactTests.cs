using System.Globalization;
using Avalonia;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>Issue #419 (imposition): what the sheets add to the pages of a print or change about them is said where the sheets are looked at or written.</summary>
public sealed class PrintSheetFactTests
{
    private const double PointsPerMillimetre = 72 / 25.4;
    private const int PageCount = 38, SignaturePages = 16;

    private static readonly PrintProfile Profile = PrintProfiles.Create( "novel", "Novel" );

    /// <summary>Thirty-eight A5 pages in signatures of sixteen on landscape A4, whose printer margins leave less room than two pages need at their own size.</summary>
    private static PrintArtifacts Signatures( PrintSheetScaling scaling, long hardMargin = 3_000 )
    {
        PrintImpositionSettings settings = new( PrintImpositionKind.Signatures, SignaturePages, PrintSheetDuplex.LongEdge, 297_000, 210_000, hardMargin, 0, 0, false, Scaling: scaling );
        return new( [ 1 ], [ 1 ], PageCount, 148 * PointsPerMillimetre, 210 * PointsPerMillimetre, PrintImpositionPlan.Create( PageCount, 148_000, 210_000, settings ), [], [] );
    }

    /// <summary>The three sentences for those sheets: 204 of 210 mm is 97.14 %, and the six pages after two full signatures stand on two folded sheets, which hold eight.</summary>
    private static string[] Facts() =>
    [
        ControlsText.Format( PrintSetupText.PrintSheetScaled, 97.14m.ToString( CultureInfo.CurrentCulture ) ),
        ControlsText.Format( PrintSetupText.PrintSheetBlankPages, 2 ),
        ControlsText.Format( PrintSetupText.PrintSheetSignatureRemainder, 6, SignaturePages )
    ];

    // #419: "no undocumented scaling"; "blank padding"; "signature remainders". The preflight of the sheets lists all three as
    // notes, since the profile asked for them. The pages of the book are written at their own size without blanks, so their
    // preflight does not mention the sheets.
    [ Theory( DisplayName = "The preflight of the sheets names their scale, blank positions and short last signature in every language, and that of the pages does not" ) ]
    [ InlineData( "en" ) ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void PreflightNamesSheetFacts( string language )
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        var print = Signatures( PrintSheetScaling.Fit );
        var notes = Facts().Select( fact => new PrintPreflightItem( PrintPreflightSeverity.Note, fact ) ).ToArray();
        Assert.Equal( notes, PrintPreflightReport.Create( print, Profile, PrintPreviewSurface.Sheets ).Items.Intersect( notes ) );
        Assert.Empty( PrintPreflightReport.Create( print, Profile, PrintPreviewSurface.Pages ).Items.Intersect( notes ) );
    }

    // #419: "preview sheet sides and page mapping"; "no undocumented scaling". The same sentences stand under the sheet view,
    // apart from its problems, and leave with it.
    [ AvaloniaFact( DisplayName = "The sheet view states the scale, the blank positions and the short last signature, and the page view does not" ) ]
    public void SheetViewStatesFacts()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        Application.Current!.Styles.Add( new PrintSetupModule().CreateStyles() );
        using PrintPreviewPanel panel = new( new() );
        panel.Show( Signatures( PrintSheetScaling.Fit ), Profile );
        Assert.Equal( "", panel.SheetText );
        Show( PrintPreviewSurface.Sheets );
        Assert.Equal( string.Join( " ", Facts() ), panel.SheetText );
        Assert.Equal( "", panel.ProblemText );
        Show( PrintPreviewSurface.Pages );
        Assert.Equal( "", panel.SheetText );
        return;

        void Show( PrintPreviewSurface surface ) => panel.Change( ( view, _ ) => view with
        {
            Surface = surface
        } );
    }

    // #419: "actual size/fit policy"; "no undocumented scaling". Sheets that cannot be printed say why instead of describing
    // pages nobody gets: at actual size with the numbers of #591, and for fitted pages that the sheet has no room at all.
    [ Fact( DisplayName = "Sheets with a problem state the problem of their policy and nothing about pages that are not printed" ) ]
    public void ProblemsReplaceSheetFacts()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        var actual = Signatures( PrintSheetScaling.ActualSize );
        Assert.Empty( PrintProblemText.SheetFacts( actual ) );
        Assert.Equal( ControlsText.Format( PrintSetupText.PrintPreviewPagesDoNotFitSheet, 296, 210, 291, 204 ), PrintProblemText.Of( actual ) );

        var without = Signatures( PrintSheetScaling.Fit, 105_000 );
        Assert.Empty( PrintProblemText.SheetFacts( without ) );
        Assert.Equal( PrintSetupText.PrintPreviewNoRoomOnSheet, PrintProblemText.Of( without ) );
    }
}
