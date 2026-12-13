using System.Globalization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task CitationStyleChecks()
    {
        // #392, #393 and #659. The settings commands share the preview and Undo policy of the package.
        await Test( "Citation style and bibliography settings save independently as one Undo step each", ProjectSettings );
        await Test( "Citation settings cannot follow a replacement revision to its library", ReplacedSettingsTarget );
        await Test( "Closing, switching and cancelling citation settings leave the project unchanged", DismissedSettings );
        await Test( "Style search keeps the saved style and offers one replacement per imported ID", ReimportStyle );
        await Test( "Style, bibliography and refresh previews share the finding count and first five messages", PreviewFindings );

        // Issue #392 (switching style previews affected generated citations; queries/preview/cancel leave dirty/history unchanged;
        // persist project style ID/version and locale): previewing must not touch the book, and committing a style changes only the
        // project setting as one undoable step that survives saving and reopening.
        await Test( "Choosing a citation style previews without changes, then saves its ID, version and locale as one Undo step without touching the book",
            async () =>
            {
                var ( session, library ) = await StyledCitationSession();
                var revision = session.Project.After!;
                var bytes = ResourceBytes( revision );
                var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
                var sample = new CitationStylePreview( library, revision );
                var choice = BundledStyle( ApaStyleId, "sr-Cyrl-RS" );
                var preview = sample.Render( choice );
                Check( preview.Citations.Length == 3 && preview.Bibliography.Length == 2 && preview.Language == "sr-Cyrl-RS", "The preview did not render the cited records" );
                Check( session.HistoryCount == history && session.ChangeVersion == version && ReferenceEquals( session.Project.Citations, library ),
                    "Previewing a style changed the project" );

                session.ChangeCitations( library, CitationStyleCatalog.Choose( library, choice ) );
                var chosen = session.Project.Citations;
                Check( chosen.Style == ApaStyleId && chosen.StyleVersion == choice.Option.Style.Updated && chosen is { StyleLocale: "sr-Cyrl-RS", CustomStyle: null },
                    "The project did not save the style ID, version and locale" );
                Check( chosen.Items.SequenceEqual( library.Items ) && chosen.Occurrences.SequenceEqual( library.Occurrences ), "Choosing a style changed references or citations" );
                Check( session.HistoryCount == history + 1 && session.Dirty && SameResources( revision, bytes ), "Choosing a style was not one step or changed the book" );
                session.ChangeCitations( chosen, CitationStyleCatalog.Choose( chosen, choice ) );
                Check( session.HistoryCount == history + 1, "Choosing the current style again created a step" );

                var reopened = await SavedAndReopened( session.Project );
                var resolved = CitationStyleCatalog.Resolve( reopened.Citations );
                Check( resolved is { Problem: null, VersionChanged: false, Option.Id: ApaStyleId } && reopened.Citations.StyleLocale == "sr-Cyrl-RS",
                    "The reopened project did not resolve its saved style and locale" );
                Check( SameResources( reopened.After!, bytes ), "Saving the style setting changed the saved book" );

                await session.UndoAsync();
                Check( session.Project.Citations.Style is null && session.Project.Citations.StyleLocale is null && SameResources( revision, bytes ), "Undo did not restore the previous setting" );
            } );

        // #392 and #659: preserve the no-citations assertion from 38679ab6 and count every unresolved anchor.
        await TestStylePreview( "A style preview without resolved citations lists only the first library records and reports missing anchors",
            ( revision, library, records ) =>
            {
                var choice = BundledStyle( IeeeStyleId );
                var uncited = new CitationStylePreview( library with
                {
                    Occurrences = []
                }, revision ).Render( choice );
                Check( uncited.Citations.IsEmpty && uncited.Bibliography.Length == 2, "Without citations the preview did not list the library records" );

                var missing = WithRemovedAnchor( library ).Occurrences[ ^ 1 ];
                var many = library with
                {
                    Items = [ .. records ],
                    Occurrences = [ missing with
                    {
                        Items = [ new( records[ 0 ].Key ) ]
                    } ]
                };
                many.Validate();
                var sample = new CitationStylePreview( many, revision );
                Check( sample is { CitationCount: 0, Unresolved: 1 } && sample.Render( choice ).Bibliography.Select( entry => entry.ItemId )
                    .SequenceEqual( many.Items.Take( 8 ).Select( item => CslItemData.IdOf( item.Key ) ) ),
                    "The uncited preview lost the library order, bound or missing count" );
            } );

        // #659: only the first eight resolved clusters participate, even when the saved bibliography includes other records.
        await TestStylePreview( "Style changes reuse the same eight citations in reading order and retain the full counts",
            ( revision, library, records ) =>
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
                Check( sample is { CitationCount: 9, Unresolved: 0 }, "The preview cap changed the revision totals" );
                foreach ( var choice in new[] { BundledStyle( IeeeStyleId ), BundledStyle( ChicagoNotesStyleId ) } )
                {
                    var rendered = sample.Render( choice );
                    Check( rendered.Citations.Select( citation => citation.ClusterId ).SequenceEqual( citations.Take( 8 ).Select( citation => citation.Id.ToString( "D" ) ) ),
                        "The preview used library order or changed the scope between styles" );
                    Check( rendered.Bibliography.Length == 8 && rendered.Bibliography.All( entry => records.Take( 8 ).Any( item => CslItemData.IdOf( item.Key ) == entry.ItemId ) ),
                        "The preview included records outside its cited sample" );
                }
                var cancelled = new CancellationToken( true );
                Check( Throws<OperationCanceledException>( () => _ = new CitationStylePreview( source, revision, cancelled ) ) &&
                    Throws<OperationCanceledException>( () => sample.Render( BundledStyle( IeeeStyleId ), cancelled ) ),
                    "Cancelled preview work was retained" );
            } );
    }

    private Task TestStylePreview( string name, Action<Book, CitationLibrary, BibliographicItem[]> check ) => Test( name,
        async () =>
        {
            var ( session, library ) = await StyledCitationSession();
            var records = Enumerable.Range( 1, 10 ).Select( index => PreviewRecord( library.Items[ 0 ], index ) ).ToArray();
            check( session.Project.After!, library, records );
        } );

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
