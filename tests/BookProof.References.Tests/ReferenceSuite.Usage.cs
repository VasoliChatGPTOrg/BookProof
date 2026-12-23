using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // MOD-16 (#659): moved with its original anchor and byte-preservation checks from 8c60a4f4.
    // Issue #467 ("Reuse existing Zotero/CSL provider and citation model; catalog/search, item details, used sources and
    // linked document locations ...; Exact anchor selection and navigation; distinguish absent provider from demo data";
    // "Test ... multiple locators"): the usage of the project's own library lists every record with the places that cite
    // it in reading order, keeps each place's own locator, states a place whose text is gone, searches the catalog by a
    // record's own fields and changes nothing.
    [ Fact( DisplayName = "Reference usage lists every library record with its citing places in reading order, their own locators and the places that are no longer found" ) ]
    public async Task ReferenceUsageChecks()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p id='a'>First (A 1) and (A 2).</p>" ), ( "two.xhtml", "<p id='b'>Second (B).</p><p id='c'>Third (C) and (C).</p>" ) );
        var bytes = ResourceBytes( book );
        var ( first, second, unused ) = ( Record( "a", "First work" ), Record( "b", "Second work" ), Record( "c", "Unused work" ) );
        var later = Cited( "two.xhtml", "b", "(B)", Item( second ), Item( first, "page", "5" ) );
        var middle = Cited( "one.xhtml", "a", "(A 2)", Item( first, "page", "9" ) );
        var earliest = Cited( "one.xhtml", "a", "(A 1)", Item( first, "chapter", "2" ) );
        var removed = Cited( "two.xhtml", "gone", "(B)", Item( second ) );
        var repeated = Cited( "two.xhtml", "c", "(C)", Item( second ) );
        var edited = Cited( "two.xhtml", "b", "(earlier wording)", Item( second ) );
        var library = new CitationLibrary
        {
            Items = [ first, second, unused ],
            Occurrences = [ later, middle, earliest, removed, repeated, edited ]
        };
        var usage = ReferenceUsage.Read( library, book, cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( usage is { Citations: 6, NotFound: 3, Used: 2, Unused: 1 }
            && usage.References.Select( reference => reference.Item ).SequenceEqual( library.Items )
            && usage.References[ 2 ].Locations.IsEmpty,
            $"The usage does not count the library's records and citations: {usage.Citations}, {usage.NotFound}, {usage.Used}, {usage.Unused}" );
        var places = usage.References[ 0 ].Locations;
        Assert.True( places.Select( place => ( place.Occurrence.Id, place.Order, place.Item.LocatorType, place.Item.LocatorValue ) ).SequenceEqual( [ ( earliest.Id, 1, "chapter", "2" ), ( middle.Id, 2, "page", "9" ), ( later.Id, 3, "page", "5" ) ] )
            && places.All( place => place.Found )
            && places[ 0 ].Occurrence.Anchor is { Path: "one.xhtml", ElementId: "a", Start: 6 },
            "The places of a source are not in reading order with their own locators and resolved anchors" );
        var others = usage.References[ 1 ].Locations;
        Assert.True( others.Select( place => ( place.Occurrence.Id, place.Status, place.Order ) ).SequenceEqual( [ ( later.Id, CitationAnchorStatus.Resolved, 3 ),
            ( removed.Id, CitationAnchorStatus.Missing, null ),
            ( repeated.Id, CitationAnchorStatus.Ambiguous, null ),
            ( edited.Id, CitationAnchorStatus.TextChanged, null ) ] )
            && others[ 1 ].Occurrence.Anchor == removed.Anchor && others[ 3 ].Occurrence.Anchor == edited.Anchor,
            "A place whose text is gone or repeated is not stated with its saved anchor: " + string.Join( ", ", others.Select( place => place.Status ) ) );
        Assert.True( usage.Matching( "  second WORK " ).Select( reference => reference.Item ).SequenceEqual( [ second ] )
            && usage.Matching( "work" ).Length == 3
            && usage.Matching( null ).Length == 3
            && usage.Matching( "c" ).Select( reference => reference.Item ).SequenceEqual( [ second, unused ] )
            && usage.Matching( "absent" ).IsEmpty,
            "Searching the records does not match their title or key regardless of case" );
        var one = book.GetDocumentSource( "one.xhtml" );
        var two = book.GetDocumentSource( "two.xhtml" );
        Assert.True( CitationAnchors.SourceRange( book, middle.Anchor, ct: TestContext.Current.CancellationToken ) == ( "one.xhtml", one.IndexOf( "(A 2)", StringComparison.Ordinal ), 5 )
            && CitationAnchors.SourceRange( book, new( "two.xhtml", "c", "(C)", "Third (C) and ".Length ), ct: TestContext.Current.CancellationToken ) == ( "two.xhtml", two.LastIndexOf( "(C)", StringComparison.Ordinal ), 3 )
            && CitationAnchors.SourceRange( book, removed.Anchor, ct: TestContext.Current.CancellationToken ) is null,
            "A citation's source range is not its own cited text" );
        var marked = await ChapterBook( ( "one.xhtml", "<p id='a'>See (A <i>1</i>) there.</p>" ) );
        Assert.True( Selected( marked, new( "one.xhtml", "a", "(A 1)", 4 ) ) == "<p id='a'>See (A <i>1</i>) there.</p>", "A citation split by markup does not fall back to its element: " + Selected( marked, new( "one.xhtml", "a", "(A 1)", 4 ) ) );
        Assert.True( ReferenceUsage.Read( new(), book, cancellationToken: TestContext.Current.CancellationToken ) is { References.IsEmpty: true, Citations: 0, NotFound: 0, Used: 0 }, "An empty library is not an empty usage" );
        Assert.True( SameResources( book, bytes ), "Reading the usage changed the book" );
        return;
        BibliographicItem Record( string id, string title ) => new( new( "bibtex", "works.bib", id ), new()
        {
            Title = title
        } );
        static CitationOccurrence Cited( string path, string element, string text, params CitationItem[] items ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, element, text ), [ .. items ] );
        static CitationItem Item( BibliographicItem record, string? locator = null, string? value = null ) => new( record.Key, locator, value );
        // #467 "Exact anchor selection": the source range is the cited text itself, the second of two equal texts when
        // that one is cited, the whole element when markup splits the text, and nothing for a place that is gone.
        string Selected( Book from, CitationAnchor anchor ) => CitationAnchors.SourceRange( from, anchor, ct: TestContext.Current.CancellationToken ) is { } range ? from.GetDocumentSource( range.Path ).Substring( range.Offset, range.Length ) : "";
    }

    // #467/#659: a single cluster can cite the same record at two different pages. Grouping must preserve both.
    [ Fact( DisplayName = "Used sources preserves repeated locators within a cluster and respects cancellation without citations" ) ]
    public async Task RepeatedCitationLocations()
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
        var usage = ReferenceUsage.Read( library, book, cancellationToken: TestContext.Current.CancellationToken );
        var places = usage.References.Single().Locations;
        Assert.True( usage.Citations == 1
            && places is [ { Order: 1, Item.LocatorValue: "19" }, { Order: 1, Item.LocatorValue: "7" } ], "Grouping by record changed or dropped a locator in the same cluster" );
        var uncited = library with
        {
            Occurrences = []
        };
        var cancelled = new CancellationToken( true );
        Assert.True( Throws<OperationCanceledException>( () => ReferenceUsage.Read( uncited, book, cancelled ) ), "An uncited library ignored cancellation" );
    }

    // #659 and #467 (8c60a4f4, e480dd6f). Later edits in the same file leave the cited range
    // intact. Earlier edits can move the text even before the reader chooses a place. The Sources pane names the citation by its ID,
    // where the dialog of 8c60a4f4 returned the place.
    [ Fact( DisplayName = "Used sources selects only an unchanged citation range within a pending draft" ) ]
    public async Task UsageDraftSelection()
    {
        var ( session, buffer ) = await RefreshSession();
        ReferenceUsageNavigation navigation = new( () => session );
        var history = session.HistoryCount;
        const string citation = "(Žić, 2024)";
        var original = buffer.Draft;
        var selected = 0;
        session.UpdateDraft( buffer, original.Replace( "</p>", " More.</p>", StringComparison.Ordinal ) );
        var shown = await Navigate();
        Assert.True( shown == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceUsageOpened, buffer.Path ) );
        Assert.True( selected == 1 && buffer.Modified );
        var shifted = original.Replace( "See ", "See also ", StringComparison.Ordinal );
        session.UpdateDraft( buffer, shifted );
        Assert.True( await Navigate() == ReferenceUiText.ReferenceUsageContextChanged );
        Assert.True( selected == 1 && buffer.Draft == shifted );
        session.UpdateDraft( buffer, original.Replace( citation, "(Žić, 2025)", StringComparison.Ordinal ) );
        Assert.True( await Navigate() == ReferenceUiText.ReferenceUsageContextChanged );
        Assert.True( selected == 1 && session.HistoryCount == history );
        return;
        Task<string?> Navigate() => navigation.OpenAsync( CitedPlace( session ),
            ( range, current ) =>
        {
            Assert.True( current() && range.Path == buffer.Path );
            Assert.True( buffer.Draft.Substring( range.Offset, range.Length ) == citation );
            selected ++;
            return Task.FromResult( true );
        },
            ( _, _ ) => throw new InvalidOperationException(),
            ct: TestContext.Current.CancellationToken );
    }

    // #648 and #659 (e480dd6f). The async Code editor must still belong to the original
    // view when it selects text, even when a replacement session shares the same project.
    [ Fact( DisplayName = "Used sources does not publish a selection to a replacement session" ) ]
    public async Task RetiredUsageSelection()
    {
        var ( session, buffer ) = await RefreshSession();
        var active = session;
        ReferenceUsageNavigation navigation = new( () => active );
        var message = await navigation.OpenAsync( CitedPlace( session ),
            ( range, current ) =>
        {
            Assert.True( current() && range.Path == buffer.Path );
            active = new( session.Project );
            Assert.False( current() );
            return Task.FromResult( true );
        },
            ( _, _ ) => throw new InvalidOperationException(),
            ct: TestContext.Current.CancellationToken );
        Assert.True( active != session && message is null && !buffer.Modified );
    }

    private static Guid CitedPlace( EditingSession session ) => session.Project.Citations.Occurrences.Single().Id;
}
