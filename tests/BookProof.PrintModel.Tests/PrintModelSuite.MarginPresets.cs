using Xunit;
using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>Issue #416 (margin presets, mirrored book margins, gutter and page setup): the documented presets and editable custom margins.</summary>
public sealed partial class PrintModelSuite
{
    // #416, #670. Invalid custom margins must identify the actual edge and report the localized limit.
    [ Theory ]
    [ InlineData( 0, "top" ) ]
    [ InlineData( 1, "right" ) ]
    [ InlineData( 2, "bottom" ) ]
    [ InlineData( 3, "left" ) ]
    public void IdentifiesInvalidMargin( int index, string parameter )
    {
        var edges = new long[ 4 ];
        foreach ( var invalid in new[] { - 1L, PrintMargins.MaximumCustomEdgeMicrometers + 1 } )
        {
            edges[ index ] = invalid;
            var failure = Assert.Throws<ArgumentOutOfRangeException>( parameter,
                () => PrintMargins.Custom( edges[ 0 ], edges[ 1 ], edges[ 2 ], edges[ 3 ], false ) );
            Assert.Equal( invalid, failure.ActualValue );
            Assert.Contains( ErrorText.Format( PrintModelText.CustomMarginRange, PrintMargins.MaximumCustomEdgeMicrometers ), failure.Message );
        }
    }

    // #416: "Word-compatible Normal (1 in each), Narrow (0.5 in each), Moderate (1 in top/bottom, .75 in sides), Wide
    // (1 in top/bottom, 2 in sides), Mirrored and legacy Office-style where verified; explicit metric symmetric presets
    // (5/10/15/20/25/30 mm)". Values are those of Word's margin gallery; the presets are conventions, not ISO standards.
    [ Fact( DisplayName = "The margin presets hold the documented Word, Office 2003 and metric values, each under one identifier" ) ]
    public void HoldsMarginPresets()
    {
        Assert.Equal( PrintMargins.All.Length, PrintMargins.All.Select( preset => preset.Id ).Distinct( StringComparer.Ordinal ).Count() );
        Assert.Equal( new PrintMarginPreset( "office-2003", 25_400, 31_750, 25_400, 31_750, false ), PrintMargins.Find( "office-2003" ) );
        Assert.Equal( new PrintMarginPreset( "word-mirrored", 25_400, 25_400, 25_400, 31_750, true ), PrintMargins.Find( "word-mirrored" ) );
        Assert.True( new[]
        {
            5, 10, 15, 20, 25, 30
        }.All( millimeters => PrintMargins.Find( "metric-" + millimeters ) is { Mirrored: false } preset
            && new[]
            {
                preset.Top, preset.Right, preset.Bottom, preset.Left
            }.All( edge => edge == millimeters * 1_000L ) ),
            "A metric preset is not symmetric at the millimeters it names" );
    }

    // #416: "More/Custom ... make user presets editable"; "Test page parity, custom units"; "no silent clamping". A custom
    // value states its own edges in micrometers, mirrors with the binding like a preset and survives the profile file.
    [ Fact( DisplayName = "A custom margin value states its own edges, mirrors by page parity and survives the profile file, and a malformed one is no preset" ) ]
    public void TakesCustomMargins()
    {
        var value = PrintMargins.Custom( 20_000, 15_000, 25_000, 30_000, true );
        Assert.Equal( "custom:20000,15000,25000,30000,mirrored", value );
        var profile = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Create( "p1", "Novel" ), "margin", Of( value ) ), "gutter", Of( 0m ) );
        var preset = PrintMargins.Preset( profile )!;
        Assert.Equal( new PrintPageMargins( 20_000, 15_000, 25_000, 30_000 ), PrintMargins.ForPage( preset, profile, true ) );
        Assert.Equal( new PrintPageMargins( 20_000, 30_000, 25_000, 15_000 ), PrintMargins.ForPage( preset, profile, false ) );
        Assert.Equal( profile, PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) ) );
        Assert.Equal( new PrintMarginPreset( "custom:0,1,2,3", 0, 1, 2, 3, false ), PrintMargins.Find( "custom:0,1,2,3" ) );

        string[] malformed = [ "custom:1,2,3", "custom:-1,2,3,4", "custom:1,2,3,4,inside", "custom:1,2,3,200001", "custom:1.5,2,3,4", "Custom:1,2,3,4" ];
        Assert.All( malformed, text => Assert.Null( PrintMargins.Find( text ) ) );
        Assert.Throws<ArgumentOutOfRangeException>( () => PrintMargins.Custom( 0, 0, 0, PrintMargins.MaximumCustomEdgeMicrometers + 1, false ) );
    }
}
