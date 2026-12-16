using Vipl.BookProof.Findings.Navigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProblemsPanel _problems;

    private FindingNavigator ProblemNavigation => field ??= new( Findings, _analysis, new ProblemNavigationHost( this ) );

    private sealed class ProblemNavigationHost( StudioWindow window ) : IFindingNavigationHost, IFileBlockHost
    {
        public EditingSession? AvailableSession => window._closed || window.FileWriteInProgress ? null : window.Session;

        public ValidationCheck Validation => window._analysis.Validation;

        public Task FocusProblemsAsync() => window.FocusToolAsync( WorkspaceDockingState.ValidationPane );

        public async Task<string?> OpenDraftAsync( SourceBuffer buffer, string source, SourceDiagnostic diagnostic )
        {
            window.DiagnosticNavigationTask = window.NavigateSourceDiagnosticAsync( new( buffer, source, diagnostic, true ) );
            await window.DiagnosticNavigationTask;
            return window.GlobalStatus.Text;
        }

        public void SelectProblem( InspectionRow problem ) => window._problems.SelectError( problem );

        public async Task<string?> OpenProblemAsync( InspectionRow problem )
        {
            window.ProblemNavigationTask = window.NavigateProblemAsync( problem );
            await window.ProblemNavigationTask;
            return window.GlobalStatus.Text;
        }

        public void ShowAudit() => window.ShowAccessibilityProblems();

        public Task<AccessibilityAuditFinding?> ChooseAsync( FindingsSnapshot result ) => window.Dialogs.AccessibilityFindingsAsync( window, result );

        public Task RevealAsync( DocumentLocation location, int length, Func<bool> current ) => window.RevealSourceRangeAsync( location, length, current );

        public Task OpenAsync( InspectionSource source, Func<bool> current, string changed ) => window.OpenAnalyzedSourceAsync( source, current, changed );

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public void Failed( Exception exception, string title ) => window.ShowOperationFailure( exception, title, FindingsText.CouldNotOpenValidationProblemMessage );
    }

    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    private void RegisterProblemNavigation()
    {
        ProblemNavigationCommands commands = new( () => _problems.DisplayedRows, snapshot => Findings.IsCurrent( Session, snapshot ), UiText.Lookup );
        commands.Register( _commandRouter, StepProblemAsync );
        RegisterValidationRibbonCommands();
    }

    /// <summary>
    /// Selects the next or previous problem for the selected check and opens its source as Enter does in the list.
    /// The steps follow the table filters and wrap at either end.
    /// </summary>
    private Task StepProblemAsync( int direction ) => ProblemNavigationTask = _problems.Step( direction ) switch
    {
        InspectionRow row => NavigateProblemAsync( row ),
        AccessibilityAuditFinding audit => NavigateAccessibilityFindingAsync( audit ),
        _ => Task.CompletedTask
    };

    internal Task NavigateProblemAsync( InspectionRow row ) => ProblemNavigation.NavigateAsync( row );

    private Task NavigateAccessibilityFindingAsync( AccessibilityAuditFinding finding ) => ProblemNavigation.NavigateAsync( finding );
}
