namespace Vipl.BookProof.Proofing;

/// <summary>Window services needed to review proofing results in the active workspace.</summary>
public interface IProofingReviewHost
{
    EditingSession? Current { get; }
    ProofingSession? Participant { get; }
    string? WorkspaceId { get; }
    string IgnoreAllTitle { get; }

    bool Refused( string command );

    bool Known( ProofingDiagnostic finding );

    Task<T> ShowAsync<T>( DialogView dialog );

    Task RevealAsync( ProofingQueue queue, ProofingDiagnostic finding );

    void Report( string message );

    void Refresh();
}

/// <summary>Owns the queue, filtering, navigation and ignore decisions for one view across session changes.</summary>
public sealed partial class ProofingReview( IProofingReviewHost host, FindingsRegistry registry, InstalledSpellingDictionaries dictionaries )
{
    public ProofingResults Results => field ??= new( registry, () => Select( null ) );

    public ProofingQueue? Queue => host.Current is { } session ? Results.Current( session ) : null;

    public ProofingDiagnostic? Active => host.Participant?.ActiveFinding;

    public ProofingFilters Filters => host.Participant?.Filters( host.WorkspaceId ) ?? default;

    public ProofingList Rows => new( Queue?.Listed( Filters, host.Known ) ?? [], Active );

    public bool HasSelection() => Active is not null && Rows.ContainsActive;

    public void Search( string text )
    {
        host.Participant?.SetSearch( host.WorkspaceId, text );
        RefreshFilters();
    }

    /// <summary>The finding's context in the text it was found in, while its queue is current.</summary>
    public ProofingFindingContext? Context( ProofingDiagnostic finding ) =>
        Queue?.Request.Sources.FirstOrDefault( candidate => candidate.Path == finding.Path ) is { } source
            ? ProofingFindingContext.Of( source.Text, finding.Range ) : null;

    public void RefreshFilters()
    {
        if ( Active is not null && !HasSelection() )
        {
            host.Participant?.SelectFinding( null );
        }
        host.Refresh();
    }

    public async Task ShowAsync()
    {
        if ( host.Refused( ProofingCommands.Show ) || Queue is not { } queue )
            return;
        var dialog = new ProofingResultsDialog( queue.Request.Label, queue.Settings, Rows.Unresolved, queue.Providers, dictionaries.Root );
        if ( await host.ShowAsync<ProofingDiagnostic?>( dialog ) is { } finding )
        {
            await host.RevealAsync( queue, finding );
        }
    }

    public async Task MoveAsync( int direction )
    {
        if ( host.Refused( direction < 0 ? ProofingCommands.Previous : ProofingCommands.Next ) || Queue is not { } queue )
            return;
        if ( Rows.Next( direction ) is not { } next )
        {
            host.Report( ProofingText.ProofingFilterEmpty );
            return;
        }
        await host.RevealAsync( queue, next );
    }

    public void Select( ProofingDiagnostic? issue )
    {
        host.Participant?.SelectFinding( issue );
        host.Refresh();
    }

    public Task RevealSelectedAsync()
    {
        if ( host.Refused( ProofingCommands.Reveal ) || Queue is not { } queue || Active is not { } finding )
            return Task.CompletedTask;
        return host.RevealAsync( queue, finding );
    }

    public void IgnoreOnce()
    {
        if ( host.Refused( ProofingCorrectionCommands.IgnoreOnce ) || Queue is not { } queue || Active is not { } finding )
            return;
        if ( !Results.IgnoreOnce( queue, finding ) )
            return;
        host.Participant?.SelectFinding( null );
        host.Report( ProofingText.ProofingOccurrenceIgnored );
        host.Refresh();
    }

    public async Task IgnoreMatchingAsync()
    {
        if ( host.Refused( ProofingCorrectionCommands.IgnoreAll ) || Queue is not { } queue ||
            Active is not { } issue || queue.Request.IgnoreRule( issue ) is not { } rule )
            return;
        var message = ControlsText.Format( ProofingText.ProofingIgnoreAllConfirmation, rule.Text, issue.Language ?? ControlsText.NotSpecified, queue.Request.Label );
        var dialog = new ConfirmationDialog( "StudioIgnoreMatchingProofingIssues", StudioClasses.ConfirmChangesDialog, host.IgnoreAllTitle,
            message, ( host.IgnoreAllTitle, ConfirmationChoice.Discard ) );
        if ( await host.ShowAsync<ConfirmationChoice>( dialog ) != ConfirmationChoice.Discard )
            return;
        if ( !queue.MatchesConfirmation( Queue, issue, Active ) )
        {
            host.Report( ProofingText.ProofingQueueRequiresCheck );
            return;
        }
        Results.IgnoreMatching( queue, rule );
        host.Participant?.SelectFinding( null );
        host.Report( ProofingText.ProofingIgnoreRuleSaved );
        host.Refresh();
    }
}
