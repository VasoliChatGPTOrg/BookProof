using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // Issue #392 (switching style previews affected generated citations; queries/preview/cancel leave dirty/history unchanged;
    // persist project style ID/version and locale): previewing must not touch the book, and committing a style changes only the
    // project setting as one undoable step that survives saving and reopening.
    [ Fact( DisplayName = "Choosing a citation style previews without changes, then saves its ID, version and locale as one Undo step without touching the book" ) ]
    public async Task StylePreview()
    {
        var ( session, library ) = await StyledCitationSession();
        var revision = session.Project.After!;
        var bytes = ResourceBytes( revision );
        var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
        var sample = new CitationStylePreview( library, revision );
        var choice = BundledStyle( ApaStyleId, "sr-Cyrl-RS" );
        var preview = sample.Render( choice, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Citations.Length == 3
            && preview.Bibliography.Length == 2
            && preview.Language == "sr-Cyrl-RS", "The preview did not render the cited records" );
        Assert.True( session.HistoryCount == history
            && session.ChangeVersion == version
            && ReferenceEquals( session.Project.Citations, library ), "Previewing a style changed the project" );
        session.ChangeCitations( library, CitationStyleCatalog.Choose( library, choice ) );
        var chosen = session.Project.Citations;
        Assert.True( chosen.Style == ApaStyleId
            && chosen.StyleVersion == choice.Option.Style.Updated
            && chosen is { StyleLocale: "sr-Cyrl-RS", CustomStyle: null }, "The project did not save the style ID, version and locale" );
        Assert.True( chosen.Items.SequenceEqual( library.Items )
            && chosen.Occurrences.SequenceEqual( library.Occurrences ), "Choosing a style changed references or citations" );
        Assert.True( session.HistoryCount == history + 1
            && session.Dirty
            && SameResources( revision, bytes ), "Choosing a style was not one step or changed the book" );
        session.ChangeCitations( chosen, CitationStyleCatalog.Choose( chosen, choice ) );
        Assert.True( session.HistoryCount == history + 1, "Choosing the current style again created a step" );
        var reopened = await SavedAndReopened( session.Project );
        var resolved = CitationStyleCatalog.Resolve( reopened.Citations, ct: TestContext.Current.CancellationToken );
        Assert.True( resolved is { Problem: null, VersionChanged: false, Option.Id: ApaStyleId }
            && reopened.Citations.StyleLocale == "sr-Cyrl-RS", "The reopened project did not resolve its saved style and locale" );
        Assert.True( SameResources( reopened.After!, bytes ), "Saving the style setting changed the saved book" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Style is null
            && session.Project.Citations.StyleLocale is null
            && SameResources( revision, bytes ), "Undo did not restore the previous setting" );
    }

    // #392 and #659: preserve the no-citations assertion from 38679ab6 and count every unresolved anchor.
    [ Fact( DisplayName = "A style preview without resolved citations lists only the first library records and reports missing anchors" ) ]
    public async Task MissingAnchorPreview()
    {
        await TestStylePreview( ( revision, library, records ) =>
        {
            var choice = BundledStyle( IeeeStyleId );
            var uncited = new CitationStylePreview( library with
            {
                Occurrences = []
            }, revision ).Render( choice, ct: TestContext.Current.CancellationToken );
            Assert.True( uncited.Citations.IsEmpty
                && uncited.Bibliography.Length == 2, "Without citations the preview did not list the library records" );
            var missing = WithRemovedAnchor( library ).Occurrences[ ^ 1 ];
            var many = library with
            {
                Items = [ .. records ],
                Occurrences = [ missing with
                {
                    Items = [ new( records[ 0 ].Key ) ]
                }

                ]
            };
            many.Validate();
            var sample = new CitationStylePreview( many, revision );
            Assert.True( sample is { CitationCount: 0, Unresolved: 1 }
                && sample.Render( choice, ct: TestContext.Current.CancellationToken ).Bibliography.Select( entry => entry.ItemId ).SequenceEqual( many.Items.Take( 8 ).Select( item => CslItemData.IdOf( item.Key ) ) ),
                "The uncited preview lost the library order, bound or missing count" );
        } );
    }

    // #659: only the first eight resolved clusters participate, even when the saved bibliography includes other records.
    [ Fact( DisplayName = "Style changes reuse the same eight citations in reading order and retain the full counts" ) ]
    public async Task StablePreviewOrder()
    {
        await TestStylePreview( ( revision, library, records ) =>
        {
            var first = library.Occurrences.Single( occurrence => occurrence.Anchor.ElementId == "a1" );
            var last = library.Occurrences.Single( occurrence => occurrence.Anchor.ElementId == "b1" );
            var citations = records
                .Take( 9 )
                .Select( ( item, index ) => ( index == 8 ? last : first ) with
                {
                    Id = Guid.NewGuid(),
                    Items = [ new( item.Key ) ]
                } )
                .ToArray();
            var source = library with
            {
                Items = [ .. records ],
                Occurrences = [ citations[ ^ 1 ], .. citations.Take( 8 ) ],
                Bibliography = new( "Works" )
                {
                    AdditionalItems = [ records[ ^ 1 ].Key ]
                }
            };
            source.Validate();
            var sample = new CitationStylePreview( source, revision );
            Assert.True( sample is { CitationCount: 9, Unresolved: 0 }, "The preview cap changed the revision totals" );
            foreach ( var choice in new[] { BundledStyle( IeeeStyleId ), BundledStyle( ChicagoNotesStyleId ) }

            )
            {
                var rendered = sample.Render( choice, ct: TestContext.Current.CancellationToken );
                Assert.True( rendered.Citations.Select( citation => citation.ClusterId ).SequenceEqual( citations.Take( 8 ).Select( citation => citation.Id.ToString( "D" ) ) ), "The preview used library order or changed the scope between styles" );
                Assert.True( rendered.Bibliography.Length == 8
                    && rendered.Bibliography.All( entry => records.Take( 8 ).Any( item => CslItemData.IdOf( item.Key ) == entry.ItemId ) ),
                    "The preview included records outside its cited sample" );
            }

            var cancelled = new CancellationToken( true );
            Assert.True( Throws<OperationCanceledException>( () => _ = new CitationStylePreview( source, revision, cancelled ) )
                && Throws<OperationCanceledException>( () => sample.Render( BundledStyle( IeeeStyleId ), cancelled ) ),
                "Cancelled preview work was retained" );
        } );
    }

    private static async Task TestStylePreview( Action<Book, CitationLibrary, BibliographicItem[]> check )
    {
        var ( session, library ) = await StyledCitationSession();
        var records = Enumerable.Range( 1, 10 ).Select( index => PreviewRecord( library.Items[ 0 ], index ) ).ToArray();
        check( session.Project.After!, library, records );
    }

    private static BibliographicItem PreviewRecord( BibliographicItem original, int index ) => original with
    {
        Key = original.Key with
        {
            Item = index.ToString( CultureInfo.InvariantCulture )
        },
        Metadata = original.Metadata with
        {
            Title = $"Work {index}"
        }
    };
}
