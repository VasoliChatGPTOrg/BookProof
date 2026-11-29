namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string? ProofingReplacementUnavailable() => IgnoreProofingUnavailable() ??
        ( _activeProofingIssue?.Suggestion is null ? UiText.NoProofingReplacement : null );

    private Task ReplaceProofingIssueAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "replace-proof-issue" ) || CurrentProofingQueue is not { } queue ||
            _activeProofingIssue is not { Suggestion: { } suggestion } finding )
            return;
        var message = UiText.Format( UiText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, suggestion.Before, suggestion.After );
        var dialog = new ConfirmationDialog( "StudioReplaceProofingSuggestion", "studio-confirm-changes-dialog", UiText.RibbonReplaceProofingSuggestion,
            message, ( UiText.Apply, ConfirmationChoice.Discard ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard )
            return;
        if ( !work.IsCurrent || !ReferenceEquals( queue, CurrentProofingQueue ) || _activeProofingIssue != finding )
        {
            GlobalStatus.Text = UiText.ProofingQueueRequiresCheck;
            return;
        }
        await ApplyProofingReplacementsAsync( queue, [ finding ], work.Token );
    } );

    private async Task ApplyProofingReplacementsAsync( ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings, CancellationToken ct )
    {
        var request = queue.Request;
        var sources = request.Sources.ToDictionary( item => item.Path, item => item.Text, StringComparer.Ordinal );
        var files = await Task.Run( () => ProofingRun.PrepareReplacements( sources, findings, ct ), ct );
        if ( files.IsEmpty || !ReferenceEquals( queue, CurrentProofingQueue ) )
            return;
        await request.Session.ApplySourceTransformationsAsync( files, ct );
        if ( _closed || !ReferenceEquals( request.Session, Session ) || Session.Project.After is not { } book )
            return;

        var byPath = files.ToDictionary( file => file.Path, StringComparer.Ordinal );
        var updated = request with
        {
            Book = book,
            Version = Session.ChangeVersion,
            Sources = request.Sources.Select( source => Map( source, byPath.GetValueOrDefault( source.Path ) ) ).ToArray()
        };
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var remaining = queue.Findings.Where( finding => !byPath.ContainsKey( finding.Path ) ).ToArray();
        var replacedSources = updated.Sources.Where( source => byPath.ContainsKey( source.Path ) ).ToArray();
        var recounted = await Task.Run( () => replacedSources
            .SelectMany( source =>
            source.Included( ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, queue.Settings, ct ), finding => finding.Range ) )
            .Concat( remaining )
            .ToLookup( finding => finding.Path, StringComparer.Ordinal ),
            ct );
        if ( CurrentProofingQueueRequest( updated ) )
        {
            SetProofingResults( updated, queue.Settings, updated.Sources.SelectMany( source => recounted[ source.Path ] ).ToArray() );
            await RefreshLiveAsync( false );
            GlobalStatus.Text = UiText.Format( UiText.ProofingReplacementsApplied, findings.Count );
        }

        static ScopedProofingSource Map( ScopedProofingSource source, SourceFileTransformation? change ) => change is null ? source : source with
        {
            Text = change.After,
            Anchor = change.MapOffset( source.Anchor ),
            Active = change.MapOffset( source.Active )
        };
    }
}
