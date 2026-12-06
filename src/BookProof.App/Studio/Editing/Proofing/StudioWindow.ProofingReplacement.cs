using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ( ProofingDiagnostic Finding, string Replacement )? _chosenProofingReplacement;

    /// <summary>The replacement Replace applies to a finding: the one chosen for it in the panel, otherwise its suggestion.</summary>
    private string? ChosenProofingReplacement( ProofingDiagnostic finding ) =>
        _chosenProofingReplacement is { } chosen && chosen.Finding == finding ? chosen.Replacement : finding.Suggestion?.After;

    private void ChooseProofingReplacement( string replacement )
    {
        if ( _activeProofingIssue is not { } finding || !finding.Replacements.Contains( replacement, StringComparer.Ordinal ) )
            return;
        _chosenProofingReplacement = ( finding, replacement );
        UpdateContentCommands();
    }

    private string? ProofingReplacementUnavailable() => IgnoreProofingUnavailable() ??
        ( _activeProofingIssue?.Suggestion is null ? UiText.NoProofingReplacement : null );

    private Task ReplaceProofingIssueAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CaptureProofingReplacement( "replace-proof-issue" ) is not { } replacement )
            return;
        var ( queue, finding, chosen ) = replacement;
        var suggestion = chosen.Suggestion!;
        var message = UiText.Format( UiText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, suggestion.Before, suggestion.After );
        var dialog = new ConfirmationDialog( "StudioReplaceProofingSuggestion", "studio-confirm-changes-dialog", UiText.RibbonReplaceProofingSuggestion,
            message, ( UiText.Apply, ConfirmationChoice.Discard ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ).ConfigureAwait(false) != ConfirmationChoice.Discard )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, [ chosen ], finding ).ConfigureAwait(false);
    } );

    private Task ReplaceMatchingProofingIssuesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CaptureProofingReplacement( "replace-all-proof" ) is not { } replacement )
            return;
        var ( queue, active, chosen ) = replacement;
        var after = chosen.Suggestion!.After;
        var choices = VisibleProofingIssues()
            .Where( Matches )
            .Select( finding => finding.WithReplacement( OfferedAs( finding )! ) )
            .ToArray();
        await ApplyChosenProofingReplacementsAsync( work, queue, choices, active ).ConfigureAwait(false);
        return;

        // A matching finding offers the replacement chosen for the active one, in its own casing, and then applies it.
        bool Matches( ProofingDiagnostic finding ) => finding.Category == active.Category && finding.OcrArtifact == active.OcrArtifact &&
            string.Equals( finding.Language, active.Language, StringComparison.OrdinalIgnoreCase ) &&
            string.Equals( finding.MatchText, active.MatchText, StringComparison.OrdinalIgnoreCase ) && OfferedAs( finding ) is not null;

        string? OfferedAs( ProofingDiagnostic finding ) => finding == active ? after
            : finding.Replacements.FirstOrDefault( offered => string.Equals( offered, after, StringComparison.OrdinalIgnoreCase ) );
    } );

    /// <summary>Every listed finding with a suggestion; the list is the queue's scope narrowed by the kind and text filters.</summary>
    private ProofingDiagnostic[] ListedProofingReplacements() => [ .. VisibleProofingIssues().Where( finding => finding.Suggestion is not null ) ];

    private string? ListedProofingReplacementUnavailable() => ProofingNavigationUnavailable() ?? ProofingCorrectionPaneUnavailable() ??
        ( ListedProofingReplacements().Length == 0 ? UiText.NoProofingReplacement : null );

    private Task ReplaceListedProofingIssuesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "replace-listed-proof" ) || CurrentProofingQueue is not { } queue )
            return;
        await ApplyChosenProofingReplacementsAsync( work, queue, ListedProofingReplacements(), null, UiText.RibbonAcceptListedSuggestions ).ConfigureAwait(false);
    } );

    // The dialog names the checked scope and lists every suggestion it would apply, all chosen at first, so accepting
    // them all is explicit; the chosen replacements commit as one undoable transaction.
    private async Task ApplyChosenProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, ProofingDiagnostic[] choices,
        ProofingDiagnostic? startedFrom, string? title = null )
    {
        var dialog = new ProofingReplacementSelectionDialog( queue.Request.Label, choices, title );
        if ( await dialog.ShowDialog<ProofingDiagnostic[]?>( this ).ConfigureAwait(false) is not { Length: > 0 } selected )
            return;
        await ApplyConfirmedProofingReplacementsAsync( work, queue, selected, startedFrom ).ConfigureAwait(false);
    }

    /// <summary>Applies confirmed replacements unless the queue, or the finding the command started from, changed while a dialog was open.</summary>
    private async Task ApplyConfirmedProofingReplacementsAsync( LatestOperation.Ticket work, ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings,
        ProofingDiagnostic? startedFrom )
    {
        if ( !work.IsCurrent || !ReferenceEquals( queue, CurrentProofingQueue ) || ( startedFrom is not null && _activeProofingIssue != startedFrom ) )
        {
            GlobalStatus.Text = UiText.ProofingQueueRequiresCheck;
            return;
        }
        await ApplyProofingReplacementsAsync( queue, findings, work.Token ).ConfigureAwait(false);
    }

    /// <summary>The queue, the active finding and that finding with the replacement chosen for it.</summary>
    private ( ProofingQueue Queue, ProofingDiagnostic Finding, ProofingDiagnostic Chosen )? CaptureProofingReplacement( string command ) =>
        !CommandRefused( command ) && CurrentProofingQueue is { } queue && _activeProofingIssue is { Suggestion: not null } finding
            ? ( queue, finding, finding.WithReplacement( ChosenProofingReplacement( finding )! ) ) : null;

    private async Task ApplyProofingReplacementsAsync( ProofingQueue queue, IReadOnlyList<ProofingDiagnostic> findings, CancellationToken ct )
    {
        var request = queue.Request;
        var sources = request.Sources.ToDictionary( item => item.Path, item => item.Text, StringComparer.Ordinal );
        var files = await Task.Run( () => ProofingRun.PrepareReplacements( sources, findings, ct ), ct ).ConfigureAwait(false);
        if ( files.IsEmpty || !ReferenceEquals( queue, CurrentProofingQueue ) )
            return;
        await request.Session.ApplySourceTransformationsAsync( files, ct ).ConfigureAwait(false);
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
        var providers = new ProofingProviders( queue.Providers?.Lexicons );
        var recounted = await Task.Run( () => replacedSources
                .SelectMany( source =>
                    source.Included( ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, queue.Settings, providers, ct ), finding => finding.Range ) )
                .Concat( remaining )
                .ToLookup( finding => finding.Path, StringComparer.Ordinal ),
            ct ).ConfigureAwait(false);
        if ( CurrentProofingQueueRequest( updated ) )
        {
            // The accepted findings, and those resolved before, stay listed at their ranges in the corrected text.
            ImmutableArray<ResolvedProofingFinding> resolved = [ .. queue.Resolved
                .Concat( findings.Select( finding => new ResolvedProofingFinding( finding, ProofingFindingStatus.Accepted ) ) )
                .Select( entry => entry with
                {
                    Finding = MapRange( entry.Finding, byPath.GetValueOrDefault( entry.Finding.Path ) )
                } ) ];
            SetProofingResults( updated, queue.Settings, updated.Sources.SelectMany( source => recounted[ source.Path ] ).ToArray(), providers: queue.Providers,
                resolved: resolved );
            await RefreshLiveAsync( false ).ConfigureAwait(false);
            GlobalStatus.Text = UiText.Format( UiText.ProofingReplacementsApplied, findings.Count );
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

        static ScopedProofingSource Map( ScopedProofingSource source, SourceFileTransformation? change ) => change is null ? source : source with
        {
            Text = change.After,
            Anchor = change.MapOffset( source.Anchor ),
            Active = change.MapOffset( source.Active )
        };
    }
}
