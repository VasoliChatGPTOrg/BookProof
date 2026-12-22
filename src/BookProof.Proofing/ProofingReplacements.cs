namespace Vipl.BookProof.Proofing;

/// <summary>Confirms one or more suggestions and recounts only the files changed by the accepted edit.</summary>
public sealed class ProofingReplacements( ProofingReview review, IProofingReviewHost host, FindingsRegistry registry )
{
    public async Task ReplaceAsync( LatestOperation.Ticket work )
    {
        if ( CaptureProofingReplacement( ProofingCorrectionCommands.Replace ) is not { } replacement )
            return;
        var ( queue, finding, chosen ) = replacement;
        var suggestion = chosen.Suggestion!;
        var message = ControlsText.Format( ProofingText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, suggestion.Before, suggestion.After );
        var dialog = new ConfirmationDialog( "StudioReplaceProofingSuggestion", StudioClasses.ConfirmChangesDialog, ProofingText.RibbonReplaceProofingSuggestion,
            message, ( ControlsText.Apply, ConfirmationChoice.Discard ) );
        if ( await host.ShowAsync<ConfirmationChoice>( dialog ) != ConfirmationChoice.Discard )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, [ chosen ], finding );
    }

    public async Task ReplaceMatchingAsync( LatestOperation.Ticket work )
    {
        if ( CaptureProofingReplacement( ProofingCorrectionCommands.ReplaceAll ) is not { } replacement )
            return;
        var ( queue, active, chosen ) = replacement;
        ProofingBatch batch = new( review.Rows.Unresolved, active, chosen.Suggestion!.After );
        await ApplyChosenProofingReplacementsAsync( work, queue, batch, active );
    }

    public async Task ReplaceListedAsync( LatestOperation.Ticket work )
    {
        if ( host.Refused( ProofingCorrectionCommands.ReplaceListed ) || review.Queue is not { } queue )
            return;
        await ApplyChosenProofingReplacementsAsync( work, queue, new( review.Rows.Unresolved ), null, ProofingText.RibbonAcceptListedSuggestions );
    }

    // The dialog names the checked scope and lists every suggestion it would apply, all chosen at first, so accepting
    // them all is explicit; the chosen replacements commit as one undoable transaction.
    private async Task ApplyChosenProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, ProofingBatch batch,
        ProofingDiagnostic? startedFrom, string? title = null )
    {
        var dialog = new ProofingReplacementSelectionDialog( queue.Request.Label, batch.Choices, title );
        if ( await host.ShowAsync<ProofingDiagnostic[]?>( dialog ) is not { Length: > 0 } selected )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, selected, startedFrom, batch );
    }

    /// <summary>Applies confirmed replacements unless the queue, or the finding the command started from, changed while a dialog was open.</summary>
    private async Task ApplyConfirmedProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings,
        ProofingDiagnostic? startedFrom, ProofingBatch? batch = null )
    {
        if ( !work.IsCurrent || review.PaneRefusal() is not null || !queue.MatchesConfirmation( review.Queue, startedFrom, review.Active ) ||
            batch?.StillListed( review.Rows.Unresolved ) == false )
        {
            host.Report( ProofingText.ProofingQueueRequiresCheck );
            return;
        }
        await ApplyProofingReplacementsAsync( queue, findings, work.Token );
    }

    /// <summary>The queue, the active finding and that finding with the replacement chosen for it.</summary>
    private ( ProofingQueue Queue, ProofingDiagnostic Finding, ProofingDiagnostic Chosen )? CaptureProofingReplacement( string command ) =>
        !host.Refused( command ) && review is { Queue: { } queue, Active: { Suggestion: not null } finding }
            ? ( queue, finding, finding.WithReplacement( review.Replacement( finding )! ) ) : null;

    private async Task ApplyProofingReplacementsAsync( ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings, CancellationToken ct )
    {
        var request = queue.Request;
        var sources = request.Sources.ToDictionary( item => item.Path, item => item.Text, StringComparer.Ordinal );
        var files = await Task.Run( () => ProofingRun.PrepareReplacements( sources, findings, ct ), ct );
        if ( files.IsEmpty || !ReferenceEquals( queue, review.Queue ) )
            return;
        await request.Session.ApplySourceTransformationsAsync( files, ct );
        if ( !ReferenceEquals( request.Session, host.Current ) || request.Session.Project.After is not { } book )
            return;

        var byPath = files.ToDictionary( file => file.Path, StringComparer.Ordinal );
        var updated = request with
        {
            Book = book,
            Version = request.Session.ChangeVersion,
            Sources = [ .. request.Sources.Select( source => source.Rebase( byPath.GetValueOrDefault( source.Path ) ) ) ]
        };
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var remaining = queue.Open.Where( finding => !byPath.ContainsKey( finding.Path ) ).ToArray();
        var replacedSources = updated.Sources.Where( source => byPath.ContainsKey( source.Path ) ).ToArray();
        var providers = new ProofingProviders( queue.Providers?.Lexicons );
        // The recount is a registry run of its own; when it is cancelled or outdated it publishes nothing.
        var run = registry.Begin( FindingSource.Proofing, updated.Input );
        try
        {
            var recounted = await Task.Run( () => replacedSources
                .SelectMany( source => source.Inspect( language, queue.Settings, providers, ct ) )
                .Concat( remaining )
                .ToLookup( finding => finding.Path, StringComparer.Ordinal ),
                ct );
            if ( host.Current is not { } current || !updated.IsCurrent( current ) )
                return;

            // The accepted findings, and those resolved before, stay listed at their ranges in the corrected text.
            var resolved = queue.Resolved
                .Concat( findings.Select( finding => ( Diagnostic: finding, Resolution: FindingResolution.Accepted ) ) )
                .Select( entry => ( MapRange( entry.Diagnostic, byPath.GetValueOrDefault( entry.Diagnostic.Path ) ), entry.Resolution ) )
                .ToArray();
            review.Results.Publish( run, updated, queue.Settings, [ .. updated.Sources.SelectMany( source => recounted[ source.Path ] ) ],
                providers: queue.Providers, resolved: resolved );
        }
        finally
        {
            registry.Cancel( run );
        }
        await host.RefreshAfterDraftEditAsync();
        if ( ReferenceEquals( request.Session, host.Current ) )
        {
            host.Report( ControlsText.Format( ProofingText.ProofingReplacementsApplied, findings.Count ) );
        }
        return;

        static ProofingDiagnostic MapRange( ProofingDiagnostic finding, SourceFileTransformation? change )
        {
            if ( change is null )
                return finding;
            var start = change.MapOffset( finding.Range.Offset );
            return finding with
            {
                Range = new( start, change.MapOffset( finding.Range.Offset + finding.Range.Length ) - start )
            };
        }
    }
}
