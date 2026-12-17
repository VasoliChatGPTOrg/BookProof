using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #467, #521, #659. A used source keeps each locator and its own label, including the original term if unknown.
    [ Fact( DisplayName = "Reference rows translate known locator labels and preserve unfamiliar terms" ) ]
    public void ReferenceLabels()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
            var choices = CitationRecordText.Locators();
            Assert.True( choices[ 0 ].Type is null );
            Assert.True( choices[ 0 ].Label == "Bez lokatora" );
            Assert.True( choices.Skip( 1 ).Select( choice => choice.Type ).SequenceEqual( CitationLinks.LocatorTypes ) );
            Assert.True( choices.Skip( 1 ).Select( choice => choice.Label ).SequenceEqual( [ "Strana", "Poglavlje", "Odeljak", "Pasus", "Tom" ] ) );
            var record = new BibliographicItem( new( "bibtex", "library", "alpha" ), new()
            {
                Title = "Kritika",
                Edition = "2"
            } );
            Assert.True( CitationRecordText.Describe( record ) == "Kritika · izdanje 2" );
            CitationOccurrence citation = new( Guid.NewGuid(),
                CitationOwnership.LinkedExisting,
                new( "a.xhtml", "p1", "Kant" ),
                [ new( record.Key, "page", "19" ), new( record.Key, "volume", "3" ), new( record.Key, "folio", "7" ) ] );
            var locations = citation.Items.Select( item => new ReferenceLocation( citation, item, CitationAnchorStatus.Resolved, 1 ) );
            var rows = locations.Select( ReferenceUsageText.Row ).ToArray();
            Assert.EndsWith( "Strana 19", rows[ 0 ], StringComparison.Ordinal );
            Assert.EndsWith( "Tom 3", rows[ 1 ], StringComparison.Ordinal );
            Assert.EndsWith( "folio 7", rows[ 2 ], StringComparison.Ordinal );
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            Assert.True( CitationRecordText.Describe( record ) == "Kritika · издање 2" );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
