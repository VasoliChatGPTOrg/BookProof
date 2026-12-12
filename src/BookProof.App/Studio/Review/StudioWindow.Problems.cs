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

    private string? ProblemNavigationUnavailable()
    {
        var accessibility = _problems.StepsThroughAccessibility;
        if ( !_problems.HasListedProblems )
            return accessibility ? UiText.NoAccessibilityProblemsListed : UiText.NoValidationProblemsListed;

        var source = accessibility ? FindingSource.Accessibility : FindingSource.Validation;
        if ( CurrentFindings( source ) is { } result && Findings.IsCurrent( Session, result ) )
            return null;

        return accessibility ? UiText.AccessibilityFindingsStale : UiText.ValidationProblemIsStaleRunValidationAndSelectThe;
    }

    /// <summary>
    /// Selects the next or previous problem for the selected check and opens its source as Enter does in the list.
    /// The steps follow the table filters and wrap at either end.
    /// </summary>
    private Task StepProblemAsync( int direction )
    {
        if ( CommandRefused( direction < 0 ? "problem-previous" : "problem-next" ) )
            return Task.CompletedTask;
        return ProblemNavigationTask = _problems.Step( direction ) switch
        {
            InspectionRow row => NavigateProblemAsync( row ),
            AccessibilityAuditFinding audit => NavigateAccessibilityFindingAsync( audit ),
            _ => Task.CompletedTask
        };
    }

    /// <summary>Whether the problem belongs to the registry's validation result and that result checks the current revision and profile.</summary>
    private bool IsProblemCurrent( InspectionRow row ) =>
        _analysis.IsFindingCurrent( Session.Project, row ) && CurrentValidationFindings().Any( finding => ReferenceEquals( finding.Row, row ) );

    internal async Task NavigateProblemAsync( InspectionRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        try
        {
            if ( !IsProblemCurrent( row ) )
            {
                GlobalStatus.Text = UiText.ValidationProblemIsStaleRunValidationAndSelectThe;
                return;
            }
            if ( row.Source is not { } source )
            {
                GlobalStatus.Text = UiText.ThisIsABookWideFindingWithoutOneSource;
                return;
            }
            await OpenAnalyzedSourceAsync( source, () => IsProblemCurrent( row ),
                UiText.ValidationSourceChangedRunValidationBeforeNavigatingThisFinding );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Validation, UiText.CouldNotOpenValidationProblemMessage );
        }
    }
}
