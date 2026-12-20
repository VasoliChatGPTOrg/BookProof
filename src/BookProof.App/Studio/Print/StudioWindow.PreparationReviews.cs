using static Vipl.BookProof.Automation.PreparationReviews;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterPreparationReviewCommands()
    {
        _commandRouter.Register( NormalizeTextCommand, Reviews.NormalizeTextAsync, RevisionUnavailable );
        _commandRouter.Register( HeuristicsCommand, Reviews.ReviewHeuristicsAsync, RevisionUnavailable );
        _commandRouter.Register( DetectChaptersCommand, () => Reviews.ReviewStructureAsync( DetectChaptersCommand ), RevisionUnavailable );
        _commandRouter.Register( PageBreakRulesCommand, () => Reviews.ReviewStructureAsync( PageBreakRulesCommand ), RevisionUnavailable );
    }
}
