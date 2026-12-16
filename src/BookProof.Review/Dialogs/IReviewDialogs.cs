using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Review;

/// <summary>Creates the Review views and requests their typed results from the current platform.</summary>
public interface IReviewDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<InspectionSource?> ComparisonDetailsAsync( TOwner owner, ComparisonDetails report ) =>
        ShowAsync<InspectionSource?>( owner, new ComparisonDetailsDialog( report ) );

    async Task<bool> ReviewBatchAsync( TOwner owner, ReviewBatchRequest request ) =>
        await ShowAsync<bool?>( owner, new ReviewBatchDialog( request ) ) == true;

    Task SourceComparisonAsync( TOwner owner, ImmutableArray<SourceFileComparison> files ) =>
        ShowAsync<object?>( owner, new SourceComparisonDialog( files ) );
}
