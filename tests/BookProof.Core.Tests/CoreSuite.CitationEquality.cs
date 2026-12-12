namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task CitationEqualityChecks()
    {
        // Issue #500 (TD-53): citation records keep creators, cited items, references and clusters in immutable arrays, whose own
        // equality compares array identity. The records compare and hash those arrays by content, so a record built again from
        // equal parts equals the first one, and reordering or changing one element makes them differ.
        await Test( "Citation records with equal creators, cited items, references and clusters in the same order are equal and hash alike",
            () =>
            {
                var key = new BibliographicKey( "csl", "fixture", "17" );
                var anchor = new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length );
                var id = Guid.NewGuid();

                CheckContent( Item( "Žić", "Institut" ), Item( "Žić", "Institut" ), Item( "Institut", "Žić" ) );
                CheckContent( Cluster( "1", "2" ), Cluster( "1", "2" ), Cluster( "1", "3" ) );
                CheckContent( Library( Item( "Žić" ), Cluster( "1" ) ), Library( Item( "Žić" ), Cluster( "1" ) ), Library( Item( "Žić" ), Cluster( "2" ) ) );
                var first = Unset();
                var second = Unset();
                Check( first.Equals( second ) && first.GetHashCode() == second.GetHashCode() && !first.Equals( new BibliographicMetadata() ),
                    "An unset creator list did not equal only another unset list" );
                return Task.CompletedTask;

                BibliographicItem Item( params string[] families ) => new( key, new BibliographicMetadata
                {
                    Title = "Čitanje",
                    Creators = [ .. families.Select( family => new BibliographicCreator( "author", family ) ) ]
                } );

                CitationOccurrence Cluster( params string[] pages ) =>
                    new( id, CitationOwnership.LinkedExisting, anchor, [ .. pages.Select( page => new CitationItem( key, "page", page ) ) ] );

                CitationLibrary Library( BibliographicItem item, CitationOccurrence cluster ) => new()
                {
                    Items = [ item ],
                    Occurrences = [ cluster ]
                };

                void CheckContent<T>( T original, T copy, T changed ) where T : IEquatable<T>
                {
                    Check( original.Equals( copy ) && original.GetHashCode() == copy.GetHashCode(), "A record differs from its copy with equal arrays: " + original );
                    Check( !original.Equals( changed ), "A changed array element left the record equal: " + changed );
                }

                BibliographicMetadata Unset() => new()
                {
                    Creators = default
                };
            } );
    }
}
