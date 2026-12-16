using Vipl.BookProof.Core;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite
{
    private static PlaceSearchProvider Comparisons( ReviewAnalysis review ) =>
        DocumentPlaceProviders.Changes( review, ( change, scope ) => ( change.AfterText, scope.ToString() ) );

    private async Task ProviderChecks()
    {
        // #647 and #223 (84bf36b9). A new comparison can reuse the old fingerprint even when its options changed.
        await Test( "Only the comparison that supplied a result can authorize opening it",
            async () =>
        {
            var session = await OpenRevisionAsync();
            session.SetBook( BookSide.Original, await Load( "original.html" ) );
            using ReviewAnalysis review = new();
            var provider = Comparisons( review );
            var project = session.Project;
            var options = project.Options;
            Check( ( await Find( "1792" ) ).Count == 0 );
            Check( await review.PrepareAsync( project, session.ChangeVersion ) );
            var revised = ( await Find( "1792" ) ).Single();
            var original = ( await Find( "1791" ) ).Single();
            Check( revised.Category == SearchCategory.Changes && ReferenceEquals( original.Target, revised.Target ) );
            var change = ( TextChange ) revised.Target;
            Check( revised.Title == change.AfterText && revised.Detail == options.Scope.ToString() );
            Check( revised.CanOpen?.Invoke( session ) == true && !revised.CanOpen( new() ) );
            Check( session.ChangeComparisonOptions( options with
            {
                IgnoreWhitespace = !options.IgnoreWhitespace
            } ) );
            Check( revised.CanOpen?.Invoke( session ) == false && ( await Find( "1792" ) ).Count == 0 );

            review.Clear();
            Check( session.ChangeComparisonOptions( options ) );
            Check( await review.PrepareAsync( project, session.ChangeVersion ) );
            var updated = ( await Find( "1792" ) ).Single();
            Check( ( ( TextChange ) updated.Target ).Fingerprint == change.Fingerprint );
            Check( revised.CanOpen?.Invoke( session ) == false && updated.CanOpen?.Invoke( session ) == true );
            Check( session is { HasDrafts: false, Buffers.Count: 0 } );
            return;

            Task<IReadOnlyList<PlaceMatch>> Find( string query ) => provider.FindAsync( session, Query( query ), 1, CancellationToken.None );
        } );

        // #647 and #648 (4f142518). Replacement can race matching or happen after the palette has displayed a result.
        await Test( "Text results reject a replaced book before publication and before opening identical source",
            async () =>
        {
            var session = await OpenRevisionAsync();
            var snapshot = Snapshot( session, "judgement" );
            Check( snapshot.Result.Matches.Count > 1 );
            var request = Query( "judgement" );
            TaskCompletionSource<SearchSnapshot> pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var provider = DocumentPlaceProviders.Text( ( _, _, _ ) => pending.Task, match => match.Document.Path );
            var ready = provider.FindAsync( session, request, 1, CancellationToken.None );
            pending.SetResult( snapshot );
            var result = ( await ready ).Single();
            Check( result is { Category: SearchCategory.Text, Detail: Chapter } );
            Check( ReferenceEquals( result.Target, snapshot.Result.Matches[ 0 ] ) && ReferenceEquals( result.SearchedBooks, snapshot.Books ) );
            Check( result.CanOpen?.Invoke( session ) == true );

            pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var late = provider.FindAsync( session, request, 1, CancellationToken.None );
            session.SetBook( Revision, await Load( "revision.epub" ) );
            pending.SetResult( snapshot );
            Check( ( await late ).Count == 0 && result.CanOpen?.Invoke( session ) == false );
            Check( session is { Buffers.Count: 0, HasDrafts: false } );
        } );
    }
}
