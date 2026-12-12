using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // #392 and #659. Importing files only changes the available choices and keeps the saved version identifiable.
    private static async Task ReimportStyle()
    {
        const string locale = "de-AT";
        var revision = await LocatorBook();
        var saved = ImportStyle( "First" );
        var library = CitationStyleCatalog.Choose( new(), new( saved, locale ) );
        var options = CitationStyleOptions.Read( library, revision, CancellationToken.None );
        Check( options.Locales.Count( name => name == locale ) == 1 );
        Check( options.Search( "  FIRST  " ).Single() == options.Saved.Option );
        var reread = options.Offer( ImportStyle( "First" ) );
        Check( ReferenceEquals( reread, options.Saved.Option ) );
        Check( !options.CanChoose( new( reread, locale ) ) );
        Check( options.CanChoose( new( reread, "en-US" ) ) );

        options.Offer( ImportStyle( "Second" ) );
        var replacement = options.Offer( ImportStyle( "Third" ) );
        Check( options.Search( "URN:TEST:ALPHA" ).SequenceEqual( [ reread, replacement ] ) );
        Check( options.CanChoose( new( replacement, locale ) ) );
        Check( !options.CanChoose( null ) );
        Check( library.CustomStyle == saved.Source );
        Check( options.Offer( saved ) == reread );
        Check( options.Search( saved.Id ).Single() == reread );
    }

    private static CitationStyleOption ImportStyle( string title )
    {
        var source = $"""
            <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0">
              <info><title>{title}</title><id>urn:test:alpha</id></info>
              <citation><layout><text variable="title"/></layout></citation>
            </style>
            """;
        return CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( source ) );
    }

    // #392, #393, #394. Display the total even when the list of processor messages is truncated.
    private static Task PreviewFindings()
    {
        Check( CitationStyleText.Findings( [] ) == ReferenceUiText.CitationStyleAllRendered );
        ImmutableArray<CslFinding> findings = [ .. Enumerable.Range( 1, 6 ).Select( line => new CslFinding( CslFindingKind.UnsupportedElement, $"field-{line}", line ) ) ];
        var lines = CitationStyleText.Findings( findings ).Split( Environment.NewLine );
        Check( lines[ 0 ] == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.CitationStyleFindings, 6 ) );
        Check( lines.Skip( 1 ).SequenceEqual( findings.Take( 5 ).Select( finding => "• " + finding.Message ) ) );
        return Task.CompletedTask;
    }
}
