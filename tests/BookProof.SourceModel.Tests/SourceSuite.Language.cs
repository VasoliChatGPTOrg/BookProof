using CultureInfo = System.Globalization.CultureInfo;
using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite
{
    [ Fact( DisplayName = "Language tags normalize BCP 47 scripts regions extensions and grandfathered forms without changing culture" ) ]
    public void LanguageTags()
    {
        var culture = CultureInfo.CurrentCulture;
        var ui = CultureInfo.CurrentUICulture;
        foreach ( var ( input, expected ) in new[]
        {
            ( "SR-latn-rs", "sr-Latn-RS" ),
            ( "sr-CYRL", "sr-Cyrl" ),
            ( "zh-hant-tw", "zh-Hant-TW" ),
            ( "es-419", "es-419" ),
            ( "sl-rozaj-biske-1994", "sl-rozaj-biske-1994" ),
            ( "EN-us-U-CA-gregory-X-PROOF", "en-US-u-ca-gregory-x-proof" ),
            ( "x-Editor", "x-editor" ),
            ( "I-KLINGON", "i-klingon" ),
            ( "SGN-be-fr", "sgn-BE-FR" ),
            ( "de-CH-1901", "de-CH-1901" ),
            ( "ZH-yue-hk", "zh-yue-HK" ),
            ( "ABCD-latn", "abcd-Latn" ),
            ( "sr-X-A-b", "sr-x-a-b" )
        }

        )
        {
            Assert.True( LanguageTag.Normalize( input ) == expected, input );
        }

        foreach ( var input in new[]
        {
            "",
            "sr_RS",
            "sr--Latn",
            "en-",
            " sr-Latn",
            "sr-Latn ",
            "en-ＵＳ",
            "e",
            "x",
            "en-u",
            "en-u-ca-u-nu",
            "sl-rozaj-ROZAJ",
            "en-x",
            "x-editorial",
            "en-x-editorial",
            "en-a-1",
            "en-US-a-foo-a-bar",
            "zh-yue-yue-yue-yue",
            "en-Latn-Latn",
            "1en",
            new string ( 'a', 256 )
        }

        )
        {
            Assert.ThrowsAny<InvalidDataException>( () => LanguageTag.Normalize( input ) );
        }

        Assert.True( ReferenceEquals( culture, CultureInfo.CurrentCulture ) && ReferenceEquals( ui, CultureInfo.CurrentUICulture ) );
    }
}
