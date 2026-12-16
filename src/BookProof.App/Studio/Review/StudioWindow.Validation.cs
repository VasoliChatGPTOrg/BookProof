using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ReviewAnalysis _analysis;

    private string ValidationProfileKey() => Session.Project.Profile.ToJson();

    private void RenderValidationState()
    {
        _problems.Show( CurrentFindings( FindingSource.Validation ), _analysis.Validation, Session.Project.After is not null );
        UpdateValidationStatus();
        if ( _analysis.Validation.Version != ValidationCheck.UnvalidatedVersion && !_analysis.StateFor( Session ).IsStale )
        {
            Announcer.Announce( AnnouncementTopic.Validation, _status.ValidationText.Text ?? "" );
        }
    }

    private void UpdateValidationStatus()
    {
        UpdateSourceDiagnostics();
        var state = _analysis.StateFor( Session );
        var counts = CurrentFindings( FindingSource.Validation )?.Counts ?? default;
        var status = ValidationStatusText.Describe( state, counts, CurrentDraftReview );
        _validation.Show( status, _status.ValidationText, _validationCounter );
        ShowValidationFamilyCounts( state, status.Stale );
        _problems.MarkStale( status.Stale );
        ShowAccessibilityProblems();
        Describe( ValidationStatus, UiText.Format( UiText.ValidationStatusName, status.Global ), status.Help );
    }
}
