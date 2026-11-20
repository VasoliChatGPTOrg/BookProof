namespace BookProof.App;

public sealed partial class StudioWindow
{
    private ProblemsPanel _problems = null!;

    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    private Control BuildProblems() => _problems = new( _names, Glyph, row => ProblemNavigationTask = NavigateProblemAsync( row ) );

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
            GlobalStatus.Text = UiText.Format( UiText.CouldNotOpenValidationProblemMessage, ex.Message );
        }
    }
}
