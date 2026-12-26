using System.Globalization;
using System.IO.Compression;
using System.Text;
using Vipl.BookProof.Validation.Localization;
using Xunit;

namespace Vipl.BookProof.Validation.Tests;

public sealed class ValidationSuite
{
    // #643. Every rule must retain its localized caption when the inspector is installed independently.
    [ Fact( DisplayName = "Every inspection rule resolves its composed caption from the domain catalog" ) ]
    public void InspectionMessages()
    {
        var rules = typeof( InspectionRow ).Assembly.GetType( "Vipl.BookProof.Validation.InspectionRule", throwOnError: true )!;
        Assert.True( Enum.GetNames( rules ).All( rule => ValidationErrors.Resources.GetString( "InspectionRule" + rule, CultureInfo.InvariantCulture ) is { Length: > 0 } ) );
    }

    // #643. Integrity validation must work without project editing or UI assemblies.
    [ Fact ]
    public async Task RejectBrokenDocumentLinks()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Book.LoadBytesAsync( "example.html", [ .. "<p>Start</p>"u8 ], ct: token );
        var profile = new ValidationProfile();
        var initial = EditConformance.Findings( book, profile, token );
        var broken = await Book.LoadBytesAsync( "example.html", [ .. "<p><a href=\"#missing\">Missing</a></p>"u8 ], ct: token );
        Assert.Throws<BookOperationRefusedException>( () => EditConformance.ThrowIfIntroduced( initial, broken, profile, token ) );
    }

    // #643. The source projection omits scripts, while the inspector must report them.
    [ Fact ]
    public async Task ScriptRemainsAnInspectionError()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Book.LoadBytesAsync( "script.html", [ .. "<p>Text</p><script>alert('junk')</script>"u8 ], ct: token );
        Assert.Contains( Inspector.Inspect( book, new ValidationProfile(), cancellationToken: token ), row => row is { Severity: "Error", Name: "Unapproved element" } );
    }

    private static async Task<Book> BookAsync( string body, string head = "", string items = "", string spine = "" )
    {
        var token = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();
        await using ( var archive = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
        {
            await WriteAsync( "META-INF/container.xml", "<container><rootfiles><rootfile full-path='book.opf'/></rootfiles></container>" );
            await WriteAsync( "book.opf", "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='c' href='c.xhtml' media-type='application/xhtml+xml'/>"
                + $"{items}</manifest><spine><itemref idref='c'/>{spine}</spine></package>" );
            await WriteAsync( "c.xhtml", $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title>{head}</head><body>{body}</body></html>" );
            await WriteAsync( "page.svg", "<svg xmlns='http://www.w3.org/2000/svg'/>" );

            async Task WriteAsync( string path, string text )
            {
                await using var entry = await archive.CreateEntry( path ).OpenAsync( token );
                await entry.WriteAsync( Encoding.UTF8.GetBytes( text ), token );
            }
        }

        return await Book.LoadBytesAsync( "book.epub", stream.ToArray(), ct: token );
    }

    private static ( InspectionRule?, string )[] Findings( Book book, string severity ) =>
    [
        .. Inspector.InspectIssues( book, new ValidationProfile(), TestContext.Current.CancellationToken )
            .Where( row => row.Severity == severity && row.Rule is not ( InspectionRule.UnapprovedAttribute or InspectionRule.UnapprovedElement ) )
            .Select( row => ( row.Rule, row.Value ) )
    ];

    // Stabilization of December 2026: validation agrees with EPUBCheck (RSC-007, RSC-026) on files that the book does not have. It reported only a
    // link with a fragment, and a reference that leads out of the book ended it.
    [ Fact( DisplayName = "A reference to a file that the book does not have is an error" ) ]
    public async Task MissingFiles()
    {
        var book = await BookAsync( "<p><a href='gone.xhtml'>a</a><a href='gone.xhtml#b'>b</a><a href='../../away.xhtml'>c</a><img src='gone.png' alt=''/><img src='page.svg' alt=''/>"
            + "<a href='c.xhtml'>d</a><a href='#'>e</a><a href='mailto:x%40example.org'>f</a><img src='data:image/gif;base64,R0lGODlhAQABAAAAACw=' alt=''/></p>",
            "<link rel='stylesheet' href='gone.css'/><link rel='stylesheet' href='../../away.css'/><link rel='schema.DC' href='http://purl.org/dc/elements/1.1/'/>" );
        Assert.Equal<( InspectionRule?, string )>( [ ( InspectionRule.MissingStylesheet, "gone.css" ),
            ( InspectionRule.MissingStylesheet, "../../away.css" ),
            ( InspectionRule.BrokenInternalLink, "gone.xhtml" ),
            ( InspectionRule.BrokenInternalLink, "gone.xhtml#b" ),
            ( InspectionRule.BrokenInternalLink, "../../away.xhtml" ),
            ( InspectionRule.BrokenInternalLink, "gone.png" ) ],
            Findings( book, InspectionRow.ErrorSeverity ) );
    }

    // Stabilization of December 2026: reading systems refuse a chapter that is not well-formed (EPUBCheck RSC-016), and validation called the book clean.
    [ Fact( DisplayName = "A chapter that is not well-formed is an error at its place" ) ]
    public async Task MalformedChapter()
    {
        var row = Assert.Single( Inspector.InspectIssues( await BookAsync( "<p>A & B</p>" ), new ValidationProfile(), TestContext.Current.CancellationToken ), row => row.Rule == InspectionRule.XhtmlSyntax );
        Assert.Equal( ( InspectionRow.ErrorSeverity, "c.xhtml", ' ' ), ( row.Severity, row.Location, row.Source!.Text[ row.Source.Offset!.Value ] ) );
    }

    // Stabilization of December 2026: nothing is left out of the views without a word. An SVG page is valid, so it does not stop an export.
    [ Fact( DisplayName = "A page of the reading order that is not text is named without an error" ) ]
    public async Task PagesThatAreNotText()
    {
        var book = await BookAsync( "<p>Text</p>", items: "<item id='s' href='page.svg' media-type='image/svg+xml'/>", spine: "<itemref idref='s'/>" );
        Assert.Empty( Findings( book, InspectionRow.ErrorSeverity ) );
        Assert.Contains( Findings( book, InspectionRow.WarningSeverity ), finding => finding.Item1 == InspectionRule.Import && finding.Item2.Contains( "page.svg", StringComparison.Ordinal ) );
    }

    // XHTML closes an empty anchor in its own tag; every identifier after it was reported twice, which stopped the export of every DocBook EPUB.
    [ Fact( DisplayName = "An empty anchor repeats no identifier" ) ]
    public async Task EmptyAnchors()
    {
        Assert.Empty( Findings( await BookAsync( "<h1><a id='a'/>One</h1><p><a id='b'/>Two</p><ul><li><a id='c'/>Three</li></ul>" ), InspectionRow.ErrorSeverity ) );
    }
}
