using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingCorrections()
    {
        ProofingCorrectionCommands commands = new( ProofingTools, UiText.Lookup );
        commands.Register( _commandRouter,
            new(
                ReplaceProofingIssueAsync,
                ReplaceMatchingProofingIssuesAsync,
                ReplaceListedProofingIssuesAsync,
                IgnoreProofingOccurrence,
                IgnoreMatchingProofingIssuesAsync,
                EditProofingExclusionAsync,
                () => ProofingActionUnavailable( FindingAction.Correct ),
                () => ProofingActionUnavailable( FindingAction.Ignore ),
                ProofingCorrectionPaneUnavailable,
                InlineFormattingUnavailable,
                () => VisibleProofingIssues().Any( finding => finding.Suggestion is not null ) ) );
    }

    private string? ChosenProofingReplacement( ProofingDiagnostic finding ) => ActiveProofing?.Replacement( finding );

    private void ChooseProofingReplacement( string replacement )
    {
        if ( _activeProofingIssue is { } finding && ActiveProofing?.Choose( finding, replacement ) == true )
        {
            UpdateContentCommands();
        }
    }

    private Task ReplaceProofingIssueAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CaptureProofingReplacement( ProofingCorrectionCommands.Replace ) is not { } replacement )
            return;
        var ( queue, finding, chosen ) = replacement;
        var suggestion = chosen.Suggestion!;
        var message = UiText.Format( ProofingText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, suggestion.Before, suggestion.After );
        var dialog = new DialogViewWindow( new ConfirmationDialog( "StudioReplaceProofingSuggestion", StudioClasses.ConfirmChangesDialog, UiText.RibbonReplaceProofingSuggestion,
            message, ( ControlsText.Apply, ConfirmationChoice.Discard ) ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, [ chosen ], finding );
    } );

    private Task ReplaceMatchingProofingIssuesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CaptureProofingReplacement( ProofingCorrectionCommands.ReplaceAll ) is not { } replacement )
            return;
        var ( queue, active, chosen ) = replacement;
        ProofingBatch batch = new( VisibleProofingIssues(), active, chosen.Suggestion!.After );
        await ApplyChosenProofingReplacementsAsync( work, queue, batch, active );
    } );

    private Task ReplaceListedProofingIssuesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ProofingCorrectionCommands.ReplaceListed ) || CurrentProofingQueue is not { } queue )
            return;
        await ApplyChosenProofingReplacementsAsync( work, queue, new( VisibleProofingIssues() ), null, UiText.RibbonAcceptListedSuggestions );
    } );

    // The dialog names the checked scope and lists every suggestion it would apply, all chosen at first, so accepting
    // them all is explicit; the chosen replacements commit as one undoable transaction.
    private async Task ApplyChosenProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, ProofingBatch batch,
        ProofingDiagnostic? startedFrom, string? title = null )
    {
        var dialog = new ProofingReplacementSelectionDialog( queue.Request.Label, batch.Choices, title );
        if ( await DialogViewWindow.ShowAsync<ProofingDiagnostic[]?>( this, dialog ) is not { Length: > 0 } selected )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, selected, startedFrom, batch );
    }

    /// <summary>Applies confirmed replacements unless the queue, or the finding the command started from, changed while a dialog was open.</summary>
    private async Task ApplyConfirmedProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings,
        ProofingDiagnostic? startedFrom, ProofingBatch? batch = null )
    {
        if ( !work.IsCurrent || !ReferenceEquals( queue, CurrentProofingQueue ) || ProofingCorrectionPaneUnavailable() is not null ||
            ( startedFrom is not null && _activeProofingIssue != startedFrom ) || batch?.StillListed( VisibleProofingIssues() ) == false )
        {
            GlobalStatus.Text = ProofingText.ProofingQueueRequiresCheck;
            return;
        }
        await ApplyProofingReplacementsAsync( queue, findings, work.Token );
    }

    /// <summary>The queue, the active finding and that finding with the replacement chosen for it.</summary>
    private ( ProofingQueue Queue, ProofingDiagnostic Finding, ProofingDiagnostic Chosen )? CaptureProofingReplacement( string command ) =>
        !CommandRefused( command ) && CurrentProofingQueue is { } queue && _activeProofingIssue is { Suggestion: not null } finding
            ? ( queue, finding, finding.WithReplacement( ChosenProofingReplacement( finding )! ) ) : null;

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
            Sources = [ .. request.Sources.Select( source => source.Rebase( byPath.GetValueOrDefault( source.Path ) ) ) ]
        };
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var remaining = queue.Open.Where( finding => !byPath.ContainsKey( finding.Path ) ).ToArray();
        var replacedSources = updated.Sources.Where( source => byPath.ContainsKey( source.Path ) ).ToArray();
        var providers = new ProofingProviders( queue.Providers?.Lexicons );
        // The recount is a registry run of its own; when it is cancelled or outdated it publishes nothing.
        var run = Findings.Begin( FindingSource.Proofing, ProofingInput( updated ) );
        try
        {
            var recounted = await Task.Run( () => replacedSources
                .SelectMany( source => source.Inspect( language, queue.Settings, providers, ct ) )
                .Concat( remaining )
                .ToLookup( finding => finding.Path, StringComparer.Ordinal ),
                ct );
            if ( !CurrentProofingQueueRequest( updated ) )
                return;

            // The accepted findings, and those resolved before, stay listed at their ranges in the corrected text.
            var resolved = queue.Resolved
                .Concat( findings.Select( finding => ( Diagnostic: finding, Resolution: FindingResolution.Accepted ) ) )
                .Select( entry => ( MapRange( entry.Diagnostic, byPath.GetValueOrDefault( entry.Diagnostic.Path ) ), entry.Resolution ) )
                .ToArray();
            SetProofingResults( run, updated, queue.Settings, updated.Sources.SelectMany( source => recounted[ source.Path ] ).ToArray(), providers: queue.Providers,
                resolved: resolved );
        }
        finally
        {
            Findings.Cancel( run );
        }
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = UiText.Format( UiText.ProofingReplacementsApplied, findings.Count );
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
