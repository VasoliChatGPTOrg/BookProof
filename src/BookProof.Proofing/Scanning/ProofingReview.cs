namespace Vipl.BookProof.Proofing;

/// <summary>Window services needed to check the active workspace and to review the results.</summary>
public interface IProofingReviewHost : IContentEditHost
{
    EditingSession? Current { get; }
    ProofingSession? Participant { get; }
    string? WorkspaceId { get; }
    FindingTarget Target { get; }

    bool Refused( string command );

    bool Known( ProofingDiagnostic finding );

    ProofingRange CaptureSelection();

    ( string Path, string Text )[] ReadRevision( Book book, string? path = null );

    string? EditingUnavailable();

    Task<T> ShowAsync<T>( DialogView dialog );

    Task RevealAsync( ProofingQueue queue, ProofingDiagnostic finding );

    Task RevealAsync( DocumentLocation location );

    Task RefreshAfterDraftEditAsync();

    void Report( string message );

    void UpdateContentCommands();
}

/// <summary>Owns the checks, queue, filtering, navigation, corrections and ignore decisions for one view across session changes.</summary>
public sealed partial class ProofingReview( IProofingReviewHost host, ProofingScopeCommands scopes, FindingsRegistry registry,
    InstalledSpellingDictionaries dictionaries )
{
    public ProofingResults Results => field ??= new( registry, () => Select( null ) );

    public ProofingReplacements Replacements => field ??= new( this, host, registry );

    public ProofingQueue? Queue => host.Current is { } session ? Results.Current( session ) : null;

    public ProofingDiagnostic? Active => host.Participant?.ActiveFinding;

    public ProofingFilters Filters => host.Participant?.Filters( host.WorkspaceId ) ?? default;

    public ProofingList Rows => new( Queue?.Listed( Filters, host.Known ) ?? [], Active );

    /// <summary>What the findings table shows: the findings of the last check, marked as stale once the checked text changed.</summary>
    public ProofingList Table => new( LastCheck?.Listed( Filters, host.Known ) ?? [], Active );

    private ProofingQueue? LastCheck => host.Current is { } session ? Results.Last( session ) : null;

    public bool HasSelection() => Active is not null && Rows.ContainsActive;

    /// <summary>
    /// Why the active finding cannot be corrected or ignored, as the registry's capability says: from the read-only original
    /// or the PDF, for an outdated result, for a finding already resolved, or, for a correction, one without a suggestion.
    /// </summary>
    public string? Refusal( FindingAction action )
    {
        if ( host.Current is not { } session || Active is not { } active || Queue?.Find( active ) is not { } finding )
            return ProofingText.SelectProofingIssueFirst;
        return Reason( registry.Refusal( session, finding, host.Target, action ) );
    }

    /// <summary>
    /// Corrections and ignores start only from the editable revision: while the read-only original or the PDF is the active
    /// pane they are refused, and going to the finding opens it in the revision.
    /// </summary>
    public string? PaneRefusal() => Reason( FindingCapability.TargetRefusal( host.Target ) );

    private static string? Reason( FindingRefusal? refusal ) => refusal switch
    {
        null => null,
        FindingRefusal.ReadOnly => ProofingText.ProofingReadOnlyPane,
        FindingRefusal.Resolved => ProofingText.ProofingFindingResolved,
        FindingRefusal.NotCorrectable => ProofingText.NoProofingReplacement,
        _ => ProofingText.ProofingQueueRequiresCheck
    };

    /// <summary>The correction chosen for the finding, or the first one its check suggested.</summary>
    public string? Replacement( ProofingDiagnostic finding ) => host.Participant?.Replacement( finding );

    public void Choose( string replacement )
    {
        if ( Active is { } finding && host.Participant?.Choose( finding, replacement ) == true )
        {
            host.UpdateContentCommands();
        }
    }

    public void Search( string text )
    {
        host.Participant?.SetSearch( host.WorkspaceId, text );
        RefreshFilters();
    }

    /// <summary>The finding's context in the text it was found in.</summary>
    public ProofingFindingContext? Context( ProofingDiagnostic finding ) =>
        LastCheck?.Request.Sources.FirstOrDefault( candidate => candidate.Path == finding.Path ) is { } source
            ? ProofingFindingContext.Of( source.Text, finding.Range ) : null;

    public void RefreshFilters()
    {
        if ( Active is not null && !HasSelection() )
        {
            host.Participant?.SelectFinding( null );
        }
        host.UpdateContentCommands();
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
        host.UpdateContentCommands();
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
        host.UpdateContentCommands();
    }

    public async Task IgnoreMatchingAsync()
    {
        if ( host.Refused( ProofingCorrectionCommands.IgnoreAll ) || Queue is not { } queue ||
            Active is not { } issue || queue.Request.IgnoreRule( issue ) is not { } rule )
            return;
        var message = ControlsText.Format( ProofingText.ProofingIgnoreAllConfirmation, rule.Text, issue.Language ?? ControlsText.NotSpecified, queue.Request.Label );
        var dialog = new ConfirmationDialog( "StudioIgnoreMatchingProofingIssues", StudioClasses.ConfirmChangesDialog, ProofingText.RibbonIgnoreAll,
            message, ( ProofingText.RibbonIgnoreAll, ConfirmationChoice.Discard ) );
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
        host.UpdateContentCommands();
    }
}
