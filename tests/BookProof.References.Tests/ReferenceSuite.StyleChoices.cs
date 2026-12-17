using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #392 and #659. Importing files only changes the available choices and keeps the saved version identifiable.
    [ Fact( DisplayName = "Style search keeps the saved style and offers one replacement per imported ID" ) ]
    public async Task ReimportStyle()
    {
        const string locale = "de-AT";
        var revision = await LocatorBook();
        var saved = ImportStyle( "First" );
        var library = CitationStyleCatalog.Choose( new(), new( saved, locale ) );
        var options = CitationStyleOptions.Read( library, revision, CancellationToken.None );
        Assert.True( options.Locales.Count( name => name == locale ) == 1 );
        Assert.True( options.Search( "  FIRST  " ).Single() == options.Saved.Option );
        var reread = options.Offer( ImportStyle( "First" ) );
        Assert.True( ReferenceEquals( reread, options.Saved.Option ) );
        Assert.True( !options.CanChoose( new( reread, locale ) ) );
        Assert.True( options.CanChoose( new( reread, "en-US" ) ) );
        options.Offer( ImportStyle( "Second" ) );
        var replacement = options.Offer( ImportStyle( "Third" ) );
        Assert.True( options.Search( "URN:TEST:ALPHA" ).SequenceEqual( [ reread, replacement ] ) );
        Assert.True( options.CanChoose( new( replacement, locale ) ) );
        Assert.True( !options.CanChoose( null ) );
        Assert.True( library.CustomStyle == saved.Source );
        Assert.True( options.Offer( saved ) == reread );
        Assert.True( options.Search( saved.Id ).Single() == reread );
    }

    private static CitationStyleOption ImportStyle( string title )
    {
        var source = $"""
            <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0">
              <info><title>{title}</title><id>urn:test:alpha</id></info>
              <citation><layout><text variable="title"/></layout></citation>
            </style>
            """;
        return CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( source ), ct: TestContext.Current.CancellationToken );
    }

    // #392, #393, #394. Display the total even when the list of processor messages is truncated.
    [ Fact( DisplayName = "Style, bibliography and refresh previews share the finding count and first five messages" ) ]
    public void PreviewFindings()
    {
        Assert.True( CitationStyleText.Findings( [] ) == ReferenceUiText.CitationStyleAllRendered );
        ImmutableArray<CslFinding> findings = [ .. Enumerable.Range( 1, 6 ).Select( line => new CslFinding( CslFindingKind.UnsupportedElement, $"field-{line}", line ) ) ];
        var lines = CitationStyleText.Findings( findings ).Split( Environment.NewLine );
        Assert.True( lines[ 0 ] == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.CitationStyleFindings, 6 ) );
        Assert.True( lines.Skip( 1 ).SequenceEqual( findings.Take( 5 ).Select( finding => "• " + finding.Message ) ) );
    }
}
