using CultureInfo = System.Globalization.CultureInfo;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : Vipl.BookProof.TestFixtures.DocumentFixtures
{
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );

    private static int OffsetOf( string source, string text ) => source.IndexOf( text, StringComparison.Ordinal );

    private static Task<Book> LoadSourceSample( string name, CancellationToken token ) =>
        Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ), token );

    // #643. A document must stay editable without loading any session, workspace or validation provider.
    [ Fact ]
    public async Task StandaloneDocumentRoundTrip()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await LoadSourceSample( "revision.epub", token );
        var original = book.GetDocumentSource( "book.xhtml" );
        var updated = original.Replace( "OCR error", "Independent edit", StringComparison.Ordinal );
        Assert.NotEqual( original, updated );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", updated, ct: token );
        var bytes = await book.ExportBytesAsync( ct: token );
        var reopened = await Book.LoadBytesAsync( "edited.epub", bytes, ct: token );
        Assert.Contains( "Independent edit", DefaultProjection( reopened ).Text, StringComparison.Ordinal );
    }

    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): shared
    // markup policies keep distinct structural, Design projection and completion boundaries.
    [ Fact( DisplayName = "Shared markup policies retain distinct structural Design projection and completion boundaries" ) ]
    public void SharedMarkupPolicy()
    {
        Assert.True( HtmlGrammar.Paragraphs.SequenceEqual( new[]
        {
            "p", "h1", "h2", "h3", "h4", "h5", "h6"
        } ) );
        Assert.True( HtmlGrammar.Phrasing.Contains( HtmlTags.Anchor ) && !HtmlGrammar.EditableInline.Contains( HtmlTags.Anchor ) );
        Assert.True( HtmlGrammar.PhrasingParents.Contains( HtmlTags.Main ) && !HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Main ) );
        Assert.True( HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Div ) && !HtmlGrammar.DesignBlocks.Contains( HtmlTags.Div ) );
        Assert.True( HtmlGrammar.DesignBlocks.Contains( HtmlTags.TableCell ) && !HtmlGrammar.StyleBlocks.Contains( HtmlTags.TableCell ) );
        Assert.True( HtmlGrammar.ProjectionExcludedContainers.Contains( HtmlTags.Noscript )
            && !HtmlGrammar.DesignExcludedContainers.Contains( HtmlTags.Noscript ) );
        Assert.True( HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.TableCell )
            && !HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.Paragraph ) );
        Assert.True( HtmlGrammar.ResourceReferenceAttributes.SequenceEqual( new[] { "src", "href", "poster", "data" } ) );
        Assert.True( !HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Anchor ) && HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Emphasis ) );
        Assert.True( !HtmlGrammar.Phrasing.Contains( "SPAN" )
            && string.Equals( XmlNamespaces.Xhtml, "http://www.w3.org/1999/xhtml", StringComparison.Ordinal ) );
    }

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
