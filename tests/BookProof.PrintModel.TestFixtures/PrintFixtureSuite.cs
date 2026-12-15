using System.Globalization;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.PrintModel.TestFixtures;

/// <summary>
/// The print profile and imposition helpers that the print model, engine and contract suites share. They lived in the
/// common fixture suite while the print model was part of Core (#649).
/// </summary>
public abstract class PrintFixtureSuite : BookFixtureSuite
{
    protected static PrintSettingStatus SettingStatus( PrintProfile profile, string key, PrintAuthorStyle author ) =>
        PrintSettingStatuses.Of( profile, PrintSettingRegistry.Find( key )!, author );

    protected const long PrintA5Width = 148_000, PrintA5Height = 210_000;

    /// <summary>The sides of a plan in print order: sheet number, F or B, the pages from the left (one-based, a dash for a blank) and an R where the side is turned.</summary>
    protected static string PrintSides( PrintImpositionPlan plan ) => string.Join( " ",
        plan.Sides.Select( side =>
        $"{side.Sheet + 1}{( side.Back ? "B" : "F" )}[{string.Join( ",", side.Pages.Select( page => page is { } index ? ( index + 1 ).ToString( CultureInfo.InvariantCulture ) : "-" ) )}]{( side.Rotated ? "R" : "" )}" ) );

    protected static PrintImpositionPlan PrintPlan( int pages, params ( string Key, object Value )[] settings ) =>
        PrintImpositionPlan.Create( pages, PrintA5Width, PrintA5Height, PrintImpositionSettings.Read( PrintProfileStating( settings ) ) );

    protected static PrintProfile PrintProfileStating( params ( string Key, object Value )[] values ) => values.Aggregate( PrintProfiles.Create( "pasusi", "Pasusi" ),
        ( profile, entry ) => PrintProfiles.Set( profile,
            entry.Key,
            entry.Value switch
            {
                bool flag => PrintSettingValue.Of( flag ),
                string text => PrintSettingValue.Of( text ),
                _ => PrintSettingValue.Of( Convert.ToDecimal( entry.Value, CultureInfo.InvariantCulture ) )
            } ) );
}
