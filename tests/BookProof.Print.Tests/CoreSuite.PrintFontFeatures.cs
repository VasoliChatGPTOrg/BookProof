using Xunit;

namespace Vipl.BookProof.Tests;
// Issue #688 (follow-up to #591 and #597; the title's "advanced output fidelity"): the OpenType features a book states for its fonts by
// their tags. CSS Fonts 4, section 7.2, applies font-feature-settings after every font-variant property and after font-kerning; the print
// ignored a setting for any feature one of those also controls, which are most of those a book states.
public sealed partial class CoreSuite
{
    // CSS Fonts 4, section 6.11: the font-variant shorthand leaves font-feature-settings alone. CSS Text 3, section 7.2: spaced text has no
    // optional ligatures unless they are asked for by tag. A deterministic PDF has the same bytes when it holds the same glyphs in the same places.
    [ Fact( DisplayName = "The font features a book states by their tags print as the font-variant and font-kerning values that say the same, and spaced text prints without optional ligatures" ) ]
    public async Task FeaturesByTag()
    {
        ( string Stated, string Same, string Without )[] cases = [ ( "font-feature-settings: 'onum'", "font-variant-numeric: oldstyle-nums", "" ),
            ( "font-feature-settings: 'smcp'", "font-variant-caps: small-caps", "" ),
            ( "font-feature-settings: 'liga' 0", "font-variant-ligatures: no-common-ligatures", "" ),
            ( "font-variant-ligatures: none; font-feature-settings: 'liga'", "", "font-variant-ligatures: none" ),
            ( "font-feature-settings: 'kern' 0", "font-kerning: none", "" ),
            ( "font-feature-settings: 'onum'; font-variant: small-caps", "font-variant: oldstyle-nums small-caps", "font-variant: small-caps" ),
            ( "letter-spacing: 2pt", "letter-spacing: 2pt; font-variant-ligatures: none", "letter-spacing: 2pt; font-feature-settings: 'liga'" ) ];
        foreach ( var ( stated, same, without ) in cases )
        {
            var pdf = await PrintedWithFeatures( stated );
            Assert.True( pdf == await PrintedWithFeatures( same ), $"\"{stated}\" does not print as \"{same}\"" );
            Assert.False( pdf == await PrintedWithFeatures( without ), $"\"{stated}\" prints as \"{without}\"" );
        }
    }

    // Issue #447 ("separate Unicode ligature codepoints from shaping ligatures"): a profile without shaping ligatures prints none. The switch
    // is a font-variant-ligatures declaration, which a ligature the book asks for by tag would win over, so the print takes those out of the
    // copy of the styles it reads. The other features of the book stay.
    [ Fact( DisplayName = "A profile without shaping ligatures prints none a book asks for by tag and keeps the other features the book states" ) ]
    public async Task LigaturesByTagYieldToTheProfile()
    {
        var policy = PrintStylePolicy.Read( PrintProfileStating( ( "fontLigatures", false ) ) );
        var sheet = policy.Stylesheet( "p { font-feature-settings: \"liga\", \"onum\" ,'calt' 1, 'kern' 0 } q { -webkit-font-feature-settings: 'dlig' on !important } a { font-feature-settings: 'ss01' } @font-face { font-feature-settings: 'liga' }" );
        Assert.Equal( "p { font-feature-settings: \"onum\", 'kern' 0 } q { -webkit-font-feature-settings: normal !important } a { font-feature-settings: 'ss01' } @font-face { font-feature-settings: 'liga' }", sheet.Text );
        Assert.True( sheet is { Unligated: 2, Changed: true } && PrintStylePolicy.Read( PrintProfileStating() ).KeepsLigatureFeatures );

        const string stated = "font-feature-settings: 'liga', 'onum'", figures = "font-variant-numeric: oldstyle-nums";
        var pdf = await PrintedWithFeatures( stated, ( "fontLigatures", false ) );
        Assert.True( pdf == await PrintedWithFeatures( figures, ( "fontLigatures", false ) ), "The profile without ligatures printed one the book asks for" );
        Assert.False( pdf == await PrintedWithFeatures( stated ), "The ligatures were lost without the profile asking for it" );
    }

    /// <summary>The bytes of the PDF, as text to compare, of a line that has ligatures, kerning, small letters and figures, set in a font that has the features and styled as given.</summary>
    private static async Task<string> PrintedWithFeatures( string style, params ( string Key, object Value )[] settings )
    {
        var book = await PrintFontBook( PrintTestFace + $" p {{ {style} }}", "<p>office AVATAR 0123</p>", PrintTestFont( "SourceSans3-Regular.ttf" ) );
        var output = await PrintOnA6( book, PrintProfileStating( settings ) );
        Assert.True( UsesTestFont( output ), "The line was not set in the font of the book" );
        return Convert.ToHexString( output.Pdf.AsSpan() );
    }
}
