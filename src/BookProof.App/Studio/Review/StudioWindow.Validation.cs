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
        ApplyValidationLabel( _validation.Scope, status.Detail, status.Stale );
        ApplyValidationLabel( _validation.Summary, status.Summary, status.Stale );
        ApplyValidationLabel( _status.ValidationText, status.Global, status.Stale );
        ApplyValidationLabel( _validationCounter, status.Global, status.Stale );
        ShowValidationFamilyCounts( state, status.Stale );
        _problems.MarkStale( status.Stale );
        ShowAccessibilityProblems();
        Describe( ValidationStatus, UiText.Format( UiText.ValidationStatusName, status.Global ), status.Help );
    }

    private static void ApplyValidationLabel( TextBlock label, string text, bool stale )
    {
        label.Text = text;
        Describe( label, text );
        label.Classes.Set( StudioClasses.ValidationStale, stale );
    }
}
