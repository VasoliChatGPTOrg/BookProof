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

        GlobalStatus.Text = UiText.Format( UiText.AccessibilityAuditSummary, results.Counts.Errors, results.Counts.Warnings );
        var audited = results.Findings.OfType<AccessibilityAuditFinding>().Select( finding => finding.Audit ).ToImmutableArray();
        if ( await Dialogs.AccessibilityFindingsAsync( this, audited ) is not { } chosen )
            return;
        // Going to a finding needs the audited text and the registry result it was chosen from to be current.
        if ( !Current() || !ReferenceEquals( _findings.Current( session, FindingSource.Accessibility ), results ) )
        {
            GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            return;
        }

        await RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, chosen.Path )
        {
            SourceOffset = chosen.Offset
        }, chosen.Length );
        return;

        bool Current() => work.IsCurrent && ReferenceEquals( Session, session ) && session.ChangeVersion == version && !FileWriteInProgress;
    } );

    /// <summary>Opens a source location in Code and selects the given length there.</summary>
    private async Task RevealSourceRangeAsync( DocumentLocation location, int length )
    {
        await OpenExplorerLocationAsync( location );
        if ( !ContentUsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        if ( Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) && location.SourceOffset is { } offset )
        {
            new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        }
    }
}
