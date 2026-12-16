using Vipl.BookProof.Review;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterComparisonTools()
    {
        ComparisonTools commands = new( () => Decisions, ReviewActions.CurrentReviewQueue, UiText.Lookup );
        commands.Register( _commandRouter,
            ShowSourceComparisonAsync,
            ShowChangeTypesAsync,
            () => FileWriteInProgress,
            ExportReviewReportAsync,
            EditUniformComparisonAsync,
            ChangeUniformComparisonAsync );
    }

    private async Task ShowSourceComparisonAsync( ImmutableArray<SourceFileComparison> files )
    {
        if ( files.IsEmpty )
        {
            GlobalStatus.Text = UiText.TheSourcesAreIdentical;
            return;
        }

        GlobalStatus.Text = UiText.Format( UiText.SourceFilesDiffer, files.Length );
        await Dialogs.SourceComparisonAsync( this, files );
    }
}
