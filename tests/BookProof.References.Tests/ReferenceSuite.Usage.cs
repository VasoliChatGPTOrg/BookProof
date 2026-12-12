using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // MOD-16 (#659): moved with its original anchor and byte-preservation checks from 8c60a4f4.
    // Issue #467 ("Reuse existing Zotero/CSL provider and citation model; catalog/search, item details, used sources and
    // linked document locations ...; Exact anchor selection and navigation; distinguish absent provider from demo data";
    // "Test ... multiple locators"): the usage of the project's own library lists every record with the places that cite
    // it in reading order, keeps each place's own locator, states a place whose text is gone, searches the catalog by a
    // record's own fields and changes nothing.
    private Task ReferenceUsageChecks() => Test( "Reference usage lists every library record with its citing places in reading order, their own locators and the places that are no longer found",
        async () =>
    {
        var book = await ChapterBook( ( "one.xhtml", "<p id='a'>First (A 1) and (A 2).</p>" ), ( "two.xhtml", "<p id='b'>Second (B).</p><p id='c'>Third (C) and (C).</p>" ) );
        var bytes = ResourceBytes( book );

        var ( first, second, unused ) = ( Record( "a", "First work" ), Record( "b", "Second work" ), Record( "c", "Unused work" ) );
        var later = Cited( "two.xhtml", "b", "(B)", Item( second ), Item( first, "page", "5" ) );
        var middle = Cited( "one.xhtml", "a", "(A 2)", Item( first, "page", "9" ) );
        var earliest = Cited( "one.xhtml", "a", "(A 1)", Item( first, "chapter", "2" ) );
        var removed = Cited( "two.xhtml", "gone", "(B)", Item( second ) );
        var repeated = Cited( "two.xhtml", "c", "(C)", Item( second ) );
        var library = new CitationLibrary
        {
            Items = [ first, second, unused ],
            Occurrences = [ later, middle, earliest, removed, repeated ]
        };

        var usage = ReferenceUsage.Read( library, book );
        Check( usage is { Citations: 5, NotFound: 2, Used: 2, Unused: 1 } && usage.References.Select( reference => reference.Item ).SequenceEqual( library.Items ) && usage.References[ 2 ].Locations.IsEmpty,
            $"The usage does not count the library's records and citations: {usage.Citations}, {usage.NotFound}, {usage.Used}, {usage.Unused}" );
        var places = usage.References[ 0 ].Locations;
        Check( places.Select( place => ( place.Occurrence.Id, place.Order, place.Item.LocatorType, place.Item.LocatorValue ) ).SequenceEqual(
            [
                ( earliest.Id, 1, "chapter", "2" ), ( middle.Id, 2, "page", "9" ), ( later.Id, 3, "page", "5" )
            ] ) && places.All( place => place.Found ) && places[ 0 ].Occurrence.Anchor is { Path: "one.xhtml", ElementId: "a", Start: 6 },
            "The places of a source are not in reading order with their own locators and resolved anchors" );
        var others = usage.References[ 1 ].Locations;
        Check( others.Select( place => ( place.Occurrence.Id, place.Status, place.Order ) ).SequenceEqual(
            [
                ( later.Id, CitationAnchorStatus.Resolved, 3 ), ( removed.Id, CitationAnchorStatus.Missing, null ), ( repeated.Id, CitationAnchorStatus.Ambiguous, ( int? ) null )
            ] ) && others[ 1 ].Occurrence.Anchor == removed.Anchor,
            "A place whose text is gone or repeated is not stated with its saved anchor: " + string.Join( ", ", others.Select( place => place.Status ) ) );
        Check( usage.Matching( "  second WORK " ).Select( reference => reference.Item ).SequenceEqual( [ second ] ) && usage.Matching( "work" ).Length == 3 && usage.Matching( null ).Length == 3
            && usage.Matching( "c" ).Select( reference => reference.Item ).SequenceEqual( [ second, unused ] ) && usage.Matching( "absent" ).IsEmpty,
            "Searching the records does not match their title or key regardless of case" );
        var one = book.GetDocumentSource( "one.xhtml" );
        var two = book.GetDocumentSource( "two.xhtml" );
        Check( CitationAnchors.SourceRange( book, middle.Anchor ) == ( "one.xhtml", one.IndexOf( "(A 2)", StringComparison.Ordinal ), 5 )
            && CitationAnchors.SourceRange( book, new( "two.xhtml", "c", "(C)", "Third (C) and ".Length ) ) == ( "two.xhtml", two.LastIndexOf( "(C)", StringComparison.Ordinal ), 3 )
            && CitationAnchors.SourceRange( book, removed.Anchor ) is null,
            "A citation's source range is not its own cited text" );
        var marked = await ChapterBook( ( "one.xhtml", "<p id='a'>See (A <i>1</i>) there.</p>" ) );
        Check( Selected( marked, new( "one.xhtml", "a", "(A 1)", 4 ) ) == "<p id='a'>See (A <i>1</i>) there.</p>", "A citation split by markup does not fall back to its element: " + Selected( marked, new( "one.xhtml", "a", "(A 1)", 4 ) ) );

        Check( ReferenceUsage.Read( new(), book ) is { References.IsEmpty: true, Citations: 0, NotFound: 0, Used: 0 }, "An empty library is not an empty usage" );
        Check( SameResources( book, bytes ), "Reading the usage changed the book" );
        return;

        BibliographicItem Record( string id, string title ) => new( new( "bibtex", "works.bib", id ), new()
        {
            Title = title
        } );

        static CitationOccurrence Cited( string path, string element, string text, params CitationItem[] items ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, element, text ), [ .. items ] );
        static CitationItem Item( BibliographicItem record, string? locator = null, string? value = null ) => new( record.Key, locator, value );

        // #467 "Exact anchor selection": the source range is the cited text itself, the second of two equal texts when
        // that one is cited, the whole element when markup splits the text, and nothing for a place that is gone.
        string Selected( Book from, CitationAnchor anchor ) => CitationAnchors.SourceRange( from, anchor ) is { } range ? from.GetDocumentSource( range.Path ).Substring( range.Offset, range.Length ) : "";
    } );

    // #467/#659: a single cluster can cite the same record at two different pages. Grouping must preserve both.
    private Task RepeatedCitationLocations() => Test( "Used sources preserves repeated locators within a cluster and respects cancellation without citations",
        async () =>
    {
        var book = await ChapterBook( ( "one.xhtml", "<p id='a'>See (A).</p>" ) );
        var item = new BibliographicItem( new( "bibtex", "works.bib", "a" ), new()
        {
            Title = "First work"
        } );
        var library = new CitationLibrary
        {
            Items = [ item ],
            Occurrences = [ new( Guid.NewGuid(),
                CitationOwnership.LinkedExisting,
                new( "one.xhtml", "a", "(A)", 4 ),
                [ new( item.Key, "page", "19" ), new( item.Key, "page", "7" ) ] ) ]
        };
        library.Validate();
        var usage = ReferenceUsage.Read( library, book );
        var places = usage.References.Single().Locations;
        Check( usage.Citations == 1 && places is [ { Order: 1, Item.LocatorValue: "19" }, { Order: 1, Item.LocatorValue: "7" } ],
            "Grouping by record changed or dropped a locator in the same cluster" );

        var uncited = library with
        {
            Occurrences = []
        };
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Check( Throws<OperationCanceledException>( () => ReferenceUsage.Read( uncited, book, cancellation.Token ) ),
            "An uncited library ignored cancellation" );
    } );
}
