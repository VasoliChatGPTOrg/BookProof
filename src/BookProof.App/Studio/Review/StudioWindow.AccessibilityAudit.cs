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
        var book = session.Project.After!;
        var version = session.ChangeVersion;
        var spine = book.Documents.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal );
        var sources = CaptureRevisionTextSources( book ).Where( source => spine.Contains( source.Path ) ).ToArray();
        var ordered = book.Documents.Select( document => sources.FirstOrDefault( source => source.Path == document.Path ) ).Where( source => source.Path is not null ).ToArray();
        var language = book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
        // The audit is a registry run; a cancelled or outdated audit publishes nothing and the last result stays.
        var run = _findings.Begin( FindingSource.Accessibility, new( session, book, version ) );
        FindingsSnapshot results;
        try
        {
            var findings = await Task.Run( () => AccessibilityAudit.Run( ordered, book.PackagePath, language, work.Token ), work.Token );
            results = FindingsSnapshot.ForAccessibility( run, findings );
            if ( !Current() || !_findings.Publish( results ) )
                return;
        }
        finally
        {
            _findings.Cancel( run );
        }

        ShowAccessibilityProblems();
        GlobalStatus.Text = UiText.Format( UiText.AccessibilityAuditSummary, results.Counts.Errors, results.Counts.Warnings );
        var audited = results.Findings.OfType<AccessibilityAuditFinding>().ToImmutableArray();
        if ( await Dialogs.AccessibilityFindingsAsync( this, [ .. audited.Select( finding => finding.Audit ) ] ) is not { } chosen ||
            audited.FirstOrDefault( finding => finding.Audit == chosen ) is not { } selected )
            return;
        if ( !work.IsCurrent )
        {
            GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            return;
        }

        await NavigateAccessibilityFindingAsync( selected );
        return;

        bool Current() => work.IsCurrent && ReferenceEquals( Session, session ) && session.ChangeVersion == version && !FileWriteInProgress;
    } );

    private void ShowAccessibilityProblems()
    {
        var result = CurrentFindings( FindingSource.Accessibility );
        _problems.ShowAccessibility( result, result is not null && !AuditedInputIsCurrent( result.Input ) );
    }

    private bool AuditedInputIsCurrent( FindingsInput input ) => ReferenceEquals( input.Context, Session ) &&
        ReferenceEquals( input.Revision, Session.Project.After ) && input.DraftVersion == Session.ChangeVersion;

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
            ShowOperationFailure( ex, UiText.RibbonAccessibilityAudit, UiText.CouldNotOpenValidationProblemMessage );
        }
        return;

        bool Current() => !_closed && !FileWriteInProgress && CurrentFindings( FindingSource.Accessibility ) is { } result &&
            result.Run.Number == finding.Id.Run && AuditedInputIsCurrent( result.Input );
    }

    /// <summary>Opens a source location in Code and selects the given length there.</summary>
    private async Task RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool>? current = null )
    {
        await OpenExplorerLocationAsync( location );
        if ( current?.Invoke() == false )
            return;
        if ( !ContentUsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        if ( current?.Invoke() != false && Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) && location.SourceOffset is { } offset )
        {
            new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        }
    }
}
