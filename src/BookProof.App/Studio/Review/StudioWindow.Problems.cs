namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProblemsPanel _problems;

    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    internal async Task NavigateProblemAsync( InspectionRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        try
        {
            if ( !_analysis.IsFindingCurrent( Session.Project, row ) )
            {
                GlobalStatus.Text = UiText.ValidationProblemIsStaleRunValidationAndSelectThe;
                return;
            }
            if ( row.Source is not { } source )
            {
                GlobalStatus.Text = UiText.ThisIsABookWideFindingWithoutOneSource;
                return;
            }
            await OpenAnalyzedSourceAsync( source, () => _analysis.IsFindingCurrent( Session.Project, row ),
                UiText.ValidationSourceChangedRunValidationBeforeNavigatingThisFinding );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Validation, UiText.CouldNotOpenValidationProblemMessage );
        }
    }
}
