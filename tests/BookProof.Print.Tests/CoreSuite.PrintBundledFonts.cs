using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    private const string PrintBundledFamily = "Probni Bundled 567";

    // Issue #567 (owner decision: print must work in the WebAssembly head, which has no installed fonts): a host hands the
    // engine the fonts it ships, the layout sets text in a bundled family a stylesheet or the profile's generic mapping
    // names, the bundled face is embedded with the rights its own data states, and a print without the bundled font
    // reports the family as not available and sets the text in another face. The book itself is not changed.
    [ Fact( DisplayName = "A host's bundled font sets the text a stylesheet or a generic mapping gives its family, is embedded with its own rights, and is missing without the bundle" ) ]
    public async Task BundledFonts()
    {
        var bundled = new PrintBundledFont( PrintBundledFamily, [ .. WithFsType( PrintTestFont( "SourceSans3-Regular.ttf" ), FontEmbeddingRights.Editable ) ] );
        var styled = await PrintBodyBook( $"body {{ font-family: '{PrintBundledFamily}' }}", "", "<p>" + PrintLatinParagraph + "</p>" );
        var generic = await PrintBodyBook( "body { font-family: serif }", "", "<p>" + PrintLatinParagraph + "</p>" );
        var before = ResourceBytes( styled );
        var withBundle = await PrintOnA6( styled, PrintProfileStating(), bundled );
        var mapped = await PrintOnA6( generic, PrintProfileStating( ( "serif", PrintBundledFamily ) ), bundled );
        var withoutBundle = await PrintOnA6( generic, PrintProfileStating( ( "serif", PrintBundledFamily ) ) );
        foreach ( var output in new[] { withBundle, mapped } )
        {
            Assert.True( UsesTestFont( output )
                && output.Layout.Fonts.Where( IsTestFont ).All( font => font.Rights is { FsType: FontEmbeddingRights.Editable } )
                && Encoding.Latin1.GetString( [ .. output.Pdf ] ).Contains( "/FontFile", StringComparison.Ordinal ),
                "The bundled font did not set the text with its own rights, or was not embedded: " + Faces( output ) );
            Assert.Contains( "Neprestanim", PdfText( output ), StringComparison.Ordinal );
        }

        // #675, #567. The browser passes its fonts through the public engine, not directly to the layout service.
        var token = TestContext.Current.CancellationToken;
        var preview = await PrintEngine.RenderAsync( BookSnapshot.Capture( styled, ct: token ), PrintProfileStating( ( "paper", "A6" ) ), [ bundled ], token );
        Assert.Equal( withBundle.Layout.Pages.Length, preview.PageCount );
        Assert.Equal( withBundle.Layout.Findings.Select( finding => finding.Message ), preview.Findings );
        Assert.Contains( "/FontFile", Encoding.Latin1.GetString( preview.PagesPdf.AsSpan() ), StringComparison.Ordinal );

        Assert.True( !UsesTestFont( withoutBundle )
            && withoutBundle.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.FontNotAvailable ),
            "Without the bundle the family was used or not reported: " + Faces( withoutBundle ) );
        Assert.True( SameResources( styled, before ), "Printing with a bundled font changed the book" );
    }

    // Issue #447 ("generic families/fallback"; "missing font warning"): a book that names a well-known
    // family the machine does not have is set in the available family of the same widths, as browsers do; before, its code
    // and its body text were set in the default sans serif. The profile's own family is still reported as not installed.
    [ Fact( DisplayName = "A well-known family that is missing is replaced by an available one of the same widths, and a profile that names it still reports it" ) ]
    public async Task MissingFamilyOfTheSameWidths()
    {
        const string missing = "ITC Avant Garde Gothic";
        var replacement = new PrintBundledFont( "URW Gothic", [ .. PrintTestFont( "SourceSans3-Regular.ttf" ) ] );
        const string paragraph = "<p>" + PrintLatinParagraph + "</p>";
        var named = await PrintOnA6( await PrintBodyBook( $"body {{ font-family: '{missing}' }}", "", paragraph ), PrintProfileStating(), replacement );
        var stated = await PrintOnA6( await PrintBodyBook( "", "", paragraph ), PrintProfileStating( ( "font", missing ) ), replacement );
        Assert.True( UsesTestFont( named ), "The text was not set in the family of the same widths: " + Faces( named ) );
        Assert.True( UsesTestFont( stated ), "The profile's font was not replaced by the family of the same widths: " + Faces( stated ) );
        Assert.Contains( stated.Layout.Findings, finding => finding.Kind == PrintFindingKind.FontNotAvailable && finding.Message.Contains( missing, StringComparison.Ordinal ) );
    }

    // Issue #567 (browser print): the WebAssembly runtime throws for compatibility normalization (FormKC), which footnote
    // placement used to fold a printed text. The browser folding spells out the print's Unicode ligatures and composes the
    // text instead, and gives the same letters for ligatures, decomposed accents, case, spacing and Cyrillic.
    [ Theory( DisplayName = "Footnote text folds to the same letters without compatibility normalization, as the browser runtime needs" ) ]
    [ InlineData( "\uFB01rst \uFB02oor" ) ]
    [ InlineData( "Cafe\u0301 \u010Cokolada" ) ]
    [ InlineData( "Друго ПОГЛАВЉЕ, 1790." ) ]
    public void BrowserNoteFolding( string text ) =>
        Assert.Equal( PrintFootnotes.LettersAndDigits( text, compatibilityNormalization: true ), PrintFootnotes.LettersAndDigits( text, compatibilityNormalization: false ) );
}
