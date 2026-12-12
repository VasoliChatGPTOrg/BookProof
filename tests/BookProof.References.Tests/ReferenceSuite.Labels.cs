using System.Globalization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // #467, #521, #659. A used source keeps each locator and its own label, including the original term if unknown.
    private static Task ReferenceLabels()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
            var choices = CitationRecordText.Locators();
            Check( choices[ 0 ].Type is null );
            Check( choices[ 0 ].Label == "Bez lokatora" );
            Check( choices.Skip( 1 ).Select( choice => choice.Type ).SequenceEqual( CitationLinks.LocatorTypes ) );
            Check( choices.Skip( 1 ).Select( choice => choice.Label ).SequenceEqual( [ "Strana", "Poglavlje", "Odeljak", "Pasus", "Tom" ] ) );
            var record = new BibliographicItem( new( "bibtex", "library", "alpha" ), new()
            {
                Title = "Kritika",
                Edition = "2"
            } );
            Check( CitationRecordText.Describe( record ) == "Kritika · izdanje 2" );
            CitationOccurrence citation = new( Guid.NewGuid(),
                CitationOwnership.LinkedExisting,
                new( "a.xhtml", "p1", "Kant" ),
                [ new( record.Key, "page", "19" ), new( record.Key, "volume", "3" ), new( record.Key, "folio", "7" ) ] );
            var locations = citation.Items.Select( item => new ReferenceLocation( citation, item, CitationAnchorStatus.Resolved, 1 ) );
            var rows = locations.Select( ReferenceUsageText.Row ).ToArray();
            Check( rows[ 0 ].EndsWith( "Strana 19", StringComparison.Ordinal ) );
            Check( rows[ 1 ].EndsWith( "Tom 3", StringComparison.Ordinal ) );
            Check( rows[ 2 ].EndsWith( "folio 7", StringComparison.Ordinal ) );
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            Check( CitationRecordText.Describe( record ) == "Kritika · издање 2" );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        return Task.CompletedTask;
    }
}
