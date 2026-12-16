using Vipl.BookProof.Findings.Accessibility;
using Vipl.BookProof.Findings.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Audits the revision's live XHTML, including valid drafts, and lists the findings. Go to selects the exact element in Code while the
    /// audited text is still current; a later edit makes the list stale instead of pointing at moved text. Nothing is changed.
    /// </summary>
    private Task AuditAccessibilityAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "accessibility-audit" ) )
            return;
        var session = Session;
        var result = await Findings.AuditAccessibilityAsync( session, Current, work.Token );
        if ( result is null )
            return;

        ShowAccessibilityProblems();
        if ( !Current() || !Findings.IsCurrent( session, result ) )
            return;

        GlobalStatus.Text = ValidationStatusText.AuditSummary( result );
        if ( await Dialogs.AccessibilityFindingsAsync( this, result ) is not { } selected )
            return;
        if ( !Current() || !Findings.IsCurrent( session, result ) || selected.Id.Run != result.Run.Number )
        {
            GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            return;
        }

        await NavigateAccessibilityFindingAsync( selected );
        return;

        bool Current() => work.IsCurrent && ReferenceEquals( Session, session ) && !FileWriteInProgress;
    } );

    private void ShowAccessibilityProblems()
    {
        var result = CurrentFindings( FindingSource.Accessibility );
        _problems.ShowAccessibility( result, result is not null && !Findings.IsCurrent( Session, result ) );
    }

    private async Task NavigateAccessibilityFindingAsync( AccessibilityAuditFinding finding )
    {
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            return;
        }
        try
        {
            await RevealSourceRangeAsync( new DocumentLocation( finding.Anchor.Side, finding.Audit.Path )
            {
                SourceOffset = finding.Audit.Offset
            }, finding.Audit.Length, Current );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, FindingsText.RibbonAccessibilityAudit, UiText.CouldNotOpenValidationProblemMessage );
        }
        return;

        bool Current() => !_closed && !FileWriteInProgress && Findings.IsCurrent( Session, finding );
    }

    /// <summary>Opens a source range in Code and reports whether its unchanged target was still active for selection.</summary>
    private async Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool>? current = null )
    {
        var snapshot = Selections.CaptureSource( Session.Open( location.Side, location.Path ) );
        await OpenExplorerLocationAsync( location, OwnsTarget );
        if ( !OwnsTarget() )
            return false;
        if ( !Selections.UsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        if ( !OwnsTarget() || !Selections.UsesCode || !Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) ||
             location.SourceOffset is not { } offset )
            return false;
        new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        return true;

        bool OwnsTarget() => Selections.OwnsSource( snapshot ) && snapshot.DraftUnchanged && current?.Invoke() != false;
    }
}
