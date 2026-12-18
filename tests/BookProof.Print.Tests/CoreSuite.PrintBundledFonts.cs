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
        var withBundle = await PrintBundled( styled, PrintProfileStating(), [ bundled ] );
        var mapped = await PrintBundled( generic, PrintProfileStating( ( "serif", PrintBundledFamily ) ), [ bundled ] );
        var withoutBundle = await PrintBundled( generic, PrintProfileStating( ( "serif", PrintBundledFamily ) ), [] );
        foreach ( var output in new[] { withBundle, mapped } )
        {
            Assert.True( UsesTestFont( output )
                && output.Layout.Fonts.Where( IsTestFont ).All( font => font.Rights is { FsType: FontEmbeddingRights.Editable } )
                && Encoding.Latin1.GetString( [ .. output.Pdf ] ).Contains( "/FontFile", StringComparison.Ordinal ),
                "The bundled font did not set the text with its own rights, or was not embedded: " + Faces( output ) );
            Assert.Contains( "Neprestanim", PdfText( output ), StringComparison.Ordinal );
        }

        Assert.True( !UsesTestFont( withoutBundle )
            && withoutBundle.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.FontNotAvailable ),
            "Without the bundle the family was used or not reported: " + Faces( withoutBundle ) );
        Assert.True( SameResources( styled, before ), "Printing with a bundled font changed the book" );
        return;

        static Task<PrintOutput> PrintBundled( Book source, PrintProfile profile, ImmutableArray<PrintBundledFont> fonts ) =>
            BookPrintService.RenderAsync( BookSnapshot.Capture( source, ct: TestContext.Current.CancellationToken ), PrintProfiles.Set( profile, "paper", PrintSettingValue.Of( "A6" ) ), fonts,
                TestContext.Current.CancellationToken );
    }
}
