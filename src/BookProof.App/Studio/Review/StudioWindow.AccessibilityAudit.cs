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
        var findings = await Task.Run( () => AccessibilityAudit.Run( ordered, book.PackagePath, language, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;

        GlobalStatus.Text = UiText.Format( UiText.AccessibilityAuditSummary, findings.Count( finding => finding.Severity == AccessibilitySeverity.Error ),
            findings.Count( finding => finding.Severity == AccessibilitySeverity.Warning ) );
        if ( await Dialogs.AccessibilityFindingsAsync( this, findings ).ConfigureAwait(false) is not { } chosen )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.AccessibilityFindingsStale;
            return;
        }

        await RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, chosen.Path )
        {
            SourceOffset = chosen.Offset
        }, chosen.Length ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && ReferenceEquals( Session, session ) && session.ChangeVersion == version && !FileWriteInProgress;
    } );

    /// <summary>Opens a source location in Code and selects the given length there.</summary>
    private async Task RevealSourceRangeAsync( DocumentLocation location, int length )
    {
        await OpenExplorerLocationAsync( location ).ConfigureAwait(false);
        if ( !ContentUsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code ).ConfigureAwait(false);
        }

        if ( Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) && location.SourceOffset is { } offset )
        {
            new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        }
    }
}
