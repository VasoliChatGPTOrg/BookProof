namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProblemsPanel _problems;

    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    private static string[] ProblemNavigationCommands => [ "problem-previous", "problem-next" ];

    private void RegisterProblemNavigation()
    {
        _commandRouter.Register( "problem-previous", () => StepProblemAsync( - 1 ), ProblemNavigationUnavailable );
        _commandRouter.Register( "problem-next", () => StepProblemAsync( 1 ), ProblemNavigationUnavailable );
        RegisterValidationRibbonCommands();
    }

    private string? ProblemNavigationUnavailable() => _problems.HasListedProblems ? null : UiText.NoValidationProblemsListed;

    /// <summary>
    /// Selects the listed validation problem after the selected one, or before it, and opens its source as Enter does in
    /// the list. The steps follow the severity filter and wrap at either end.
    /// </summary>
    private Task StepProblemAsync( int direction )
    {
        if ( CommandRefused( direction < 0 ? "problem-previous" : "problem-next" ) || _problems.Step( direction ) is not { } row )
            return Task.CompletedTask;
        return ProblemNavigationTask = NavigateProblemAsync( row );
    }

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
                UiText.ValidationSourceChangedRunValidationBeforeNavigatingThisFinding ).ConfigureAwait(false);
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Validation, UiText.CouldNotOpenValidationProblemMessage );
        }
    }
}
