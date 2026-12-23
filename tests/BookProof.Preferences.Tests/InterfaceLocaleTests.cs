using System.Globalization;
using Vipl.BookProof.Preferences;
using Xunit;

namespace Vipl.BookProof.Preferences.Tests;

public sealed class InterfaceLocaleTests
{
    // #521 fixes the scope: 73 languages by number and tag, each "independent of OS culture availability", with Prakrit as a
    // chosen literary variety (Maharashtri, pmh). The Italian alias is counted apart from them.
    [ Fact ]
    public void RegistryHoldsTheRequiredLanguages()
    {
        const string required = "en zh-Hans hi es ar fr bn pt id ur ru de ja pcm arz mr vi te sw ha tr pnb-Arab tl ta yue-Hant wuu fa ko am th sr-Cyrl sr-Latn el grc "
            + "la-x-classic la-x-eccles la-x-neo la-x-vulgar eo pi sa jv gu kn pl uk nl cs hu ro sv da nb fi he hy ka lzh bo-x-classic hbo syc arc cu cop akk sux ae pmh io ia jbo tok tlh";
        Assert.Equal( required.Split( ' ' ), InterfaceLocales.All.Select( locale => locale.Tag ) );
        Assert.Equal( 73, InterfaceLocales.All.Length );
        Assert.Equal( 73, InterfaceLocales.All.Select( locale => locale.Name ).Distinct().Count() );
        Assert.Equal( 73, InterfaceLocales.All.Select( locale => locale.EnglishName ).Distinct().Count() );
        Assert.Equal( "ar ur arz pnb-Arab fa he hbo syc arc".Split( ' ' ), InterfaceLocales.All.Where( locale => locale.RightToLeft ).Select( locale => locale.Tag ) );
    }

    // #521: "never require OS language packs". .NET must keep each catalog culture apart from every other one, which the
    // private-use tags of Latin and Tibetan are not: it reads la-x-classic and la-x-vulgar both as la.
    [ Fact ]
    public void EveryLanguageHasACultureOfItsOwn()
    {
        Assert.Equal( CultureInfo.GetCultureInfo( "la-x-classic" ).Name, CultureInfo.GetCultureInfo( "la-x-vulgar" ).Name );
        foreach ( var locale in InterfaceLocales.All )
        {
            Assert.Equal( locale.Catalog, CultureInfo.GetCultureInfo( locale.Catalog ).Name );
            var culture = locale.InterfaceCulture;
            Assert.True( culture.Name == locale.Catalog || culture.Parent.Name == locale.Catalog, locale.Tag );
            Assert.False( CultureInfo.GetCultureInfo( locale.Formatting ).IsNeutralCulture, locale.Tag );
        }
        Assert.Equal( 73, InterfaceLocales.All.Select( locale => locale.InterfaceCulture.Name ).Distinct( StringComparer.OrdinalIgnoreCase ).Count() );
    }

    // #521: generic "la" means Classical Latin, Italian means Vulgar Latin, and the assignment asks for a tested meaning of
    // plain sr and sr-RS: Cyrillic on every system, and Latin in Montenegro (Unicode CLDR).
    [ Theory ]
    [ InlineData( "la", "la-x-classic" ) ]
    [ InlineData( "la-VA", "la-x-classic" ) ]
    [ InlineData( "la-CLASSIC", "la-x-classic" ) ]
    [ InlineData( "LA-X-NEO", "la-x-neo" ) ]
    [ InlineData( "it", "la-x-vulgar" ) ]
    [ InlineData( "it-IT", "la-x-vulgar" ) ]
    [ InlineData( "sr", "sr-Cyrl" ) ]
    [ InlineData( "sr-RS", "sr-Cyrl" ) ]
    [ InlineData( "sr-ME", "sr-Latn" ) ]
    [ InlineData( "sr-Latn-RS", "sr-Latn" ) ]
    [ InlineData( "zh", "zh-Hans" ) ]
    [ InlineData( "zh-Hans-CN", "zh-Hans" ) ]
    [ InlineData( "zh-TW", null ) ]
    [ InlineData( "zh-Hant-HK", null ) ]
    [ InlineData( "nn-NO", null ) ]
    [ InlineData( "fil-PH", "tl" ) ]
    [ InlineData( "de-AT", "de" ) ]
    [ InlineData( "xx-YY", null ) ]
    [ InlineData( "", null ) ]
    public void TagsNameTheirLanguage( string tag, string? expected ) => Assert.Equal( expected, InterfaceLocales.Find( tag )?.Tag );

    // #521 gives Italian its meaning "when explicitly selected". An operating system in Italian has selected nothing.
    [ Fact ]
    public void ItalianSystemIsNotAskedForVulgarLatin()
    {
        Assert.Null( InterfaceLocales.ForCulture( "it-IT" ) );
        Assert.Equal( "la-x-vulgar", Assert.Single( InterfaceLocales.Aliases ).Target.Tag );
        Assert.DoesNotContain( InterfaceLocales.All, locale => locale.Tag.StartsWith( "it", StringComparison.Ordinal ) );
    }

    // #521: "separate translation selection from formatting culture and provide explicit documented fallbacks".
    [ Theory ]
    [ InlineData( "de", "de-AT", "de-AT" ) ]
    [ InlineData( "de", "en-US", "de-DE" ) ]
    [ InlineData( "sr-Cyrl", "sr-Latn-RS", "sr-Cyrl-RS" ) ]
    [ InlineData( "grc", "sr-Latn-RS", "el-GR" ) ]
    [ InlineData( "la-x-classic", "sr-Latn-RS", "en-GB" ) ]
    public void FormatsFollowTheLanguage( string tag, string system, string expected ) =>
        Assert.Equal( expected, InterfaceLocales.Find( tag )!.FormattingCulture( CultureInfo.GetCultureInfo( system ) ).Name );

    // #521: "Include searchable autonyms": by either name, without regard to case and accents.
    [ Theory ]
    [ InlineData( "cs", "cestina" ) ]
    [ InlineData( "cs", " CZECH " ) ]
    [ InlineData( "grc", "ελληνικη" ) ]
    [ InlineData( "hi", "हिन्दी" ) ]
    [ InlineData( "tlh", "tlh" ) ]
    public void LanguagesAreFoundByTheirNames( string tag, string search )
    {
        Assert.True( InterfaceLocales.Find( tag )!.Matches( search ) );
        Assert.False( InterfaceLocales.English.Matches( search ) );
    }
}
