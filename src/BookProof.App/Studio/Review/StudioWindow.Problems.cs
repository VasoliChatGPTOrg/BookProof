using Vipl.BookProof.Findings.Navigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProblemsPanel _problems;

    private FindingNavigator ProblemNavigation => field ??= new( Findings, _analysis, new ProblemNavigationHost( this ) );

    private sealed class ProblemNavigationHost( StudioWindow window ) : FeatureHost( window ), IFindingNavigationHost, IFileBlockHost
    {
        public EditingSession? AvailableSession => Window._closed || Window.FileWriteInProgress ? null : Window.Session;

        public ValidationCheck Validation => Window._analysis.Validation;

        public Task FocusProblemsAsync() => Window.FocusToolAsync( WorkspaceDockingState.ValidationPane );

        public async Task<string?> OpenDraftAsync( SourceBuffer buffer, string source, SourceDiagnostic diagnostic )
        {
            await Window.Navigator.OpenAsync( new SourceDiagnosticRow( buffer, source, diagnostic, true ) );
            return Window.GlobalStatus.Text;
        }

        public void SelectProblem( InspectionRow problem ) => Window._problems.SelectError( problem );

        public async Task<string?> OpenProblemAsync( InspectionRow problem )
        {
            Window.ProblemNavigationTask = Window.NavigateProblemAsync( problem );
            await Window.ProblemNavigationTask;
            return Window.GlobalStatus.Text;
        }

        public void ShowAudit() => Window.ShowAccessibilityProblems();

        public Task<AccessibilityAuditFinding?> ChooseAsync( FindingsSnapshot result ) => Window.Dialogs.AccessibilityFindingsAsync( Window, result );

        public Task RevealAsync( DocumentLocation location, int length, Func<bool> current ) => Window.Navigator.RevealAsync( location, length, current );

        public Task OpenAsync( InspectionSource source, Func<bool> current, string changed ) => Window.OpenAnalyzedSourceAsync( source, current, changed );

        public void Failed( Exception exception, string title ) => Window.ShowOperationFailure( exception, title, FindingsText.CouldNotOpenValidationProblemMessage );
    }

    /// <summary>
    /// The latest navigation to a listed problem or finding. The idle wait includes it (TD-87, #640); checks read it only to
    /// prove that an input started no navigation.
    /// </summary>
    internal Task ProblemNavigationTask { get; private set; } = Task.CompletedTask;

    private void RegisterProblemNavigation()
    {
        ProblemNavigationCommands commands = new( () => _problems.DisplayedRows, snapshot => Findings.IsCurrent( Session, snapshot ), UiText.Lookup );
        commands.Register( _commandRouter, StepProblemAsync );
        RegisterValidationRibbonCommands();
    }

    private Task StepProblemAsync( int direction ) => _problems.OpenStep( direction ) ? ProblemNavigationTask : Task.CompletedTask;

    internal Task NavigateProblemAsync( InspectionRow row ) => ProblemNavigation.NavigateAsync( row );

    private Task NavigateAccessibilityFindingAsync( AccessibilityAuditFinding finding ) => ProblemNavigation.NavigateAsync( finding );
}
