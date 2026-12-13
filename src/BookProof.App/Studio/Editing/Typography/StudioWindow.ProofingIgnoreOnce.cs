namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const int ProofingContextCharacters = 16;

    private sealed record SuppressedProofingOccurrence( ProofingDiagnostic Finding, string Context );

    private HashSet<SuppressedProofingOccurrence> _ignoredOccurrences = [];
    private EditingSession? _ignoredOccurrenceSession;

    private string? IgnoreProofingUnavailable() => ProofingActionUnavailable( FindingAction.Ignore );

    /// <summary>
    /// Why the active finding cannot be corrected or ignored, as the registry's capability says: from the read-only original
    /// or the PDF, for an outdated result, for a finding already resolved, or, for a correction, one without a suggestion.
    /// </summary>
    private string? ProofingActionUnavailable( FindingAction action )
    {
        if ( ProofingTools.SelectionUnavailable() is { } unavailable )
            return unavailable;
        if ( CurrentProofingQueue?.Find( _activeProofingIssue! ) is not { } finding )
            return UiText.SelectProofingIssueFirst;
        return Findings.Refusal( Session, finding, CorrectionTarget, action ) is { } refusal ? ProofingRefusalText( refusal ) : null;
    }

    /// <summary>
    /// Corrections and ignores start only from the editable revision: while the read-only original or the PDF is the active
    /// pane they are refused, and going to the finding opens it in the revision.
    /// </summary>
    private string? ProofingCorrectionPaneUnavailable() =>
        FindingCapability.TargetRefusal( CorrectionTarget ) is { } refusal ? ProofingRefusalText( refusal ) : null;

    private void IgnoreProofingOccurrence()
    {
        if ( CommandRefused( "ignore-once" ) || CurrentProofingQueue is not { } queue || _activeProofingIssue is not { } finding )
            return;
        var source = queue.Request.Sources.Single( item => item.Path == finding.Path ).Text;
        if ( !ResolveProofingFindings( queue, [ finding ], FindingResolution.Ignored ) )
            return;
        _ignoredOccurrences.Add( new( finding, ProofingContext( source, finding.Range )! ) );
        _activeProofingIssue = null;
        GlobalStatus.Text = UiText.ProofingOccurrenceIgnored;
        UpdateContentCommands();
    }

    /// <summary>Prepares the visible findings and remaining ignores without changing the last published proofing state.</summary>
    private ( ImmutableArray<ProofingDiagnostic> Open, HashSet<SuppressedProofingOccurrence> Retained ) PrepareProofingIgnores(
        ProofingScope request, IReadOnlyList<ProofingDiagnostic> findings )
    {
        if ( !ReferenceEquals( request.Session, _ignoredOccurrenceSession ) || _ignoredOccurrences.Count == 0 )
            return ( [ .. findings ], [] );
        var sources = request.Sources.ToDictionary( source => source.Path, source => source.Text, StringComparer.Ordinal );
        var retained = _ignoredOccurrences.Where( item => !sources.TryGetValue( item.Finding.Path, out var source ) ||
            ProofingContext( source, item.Finding.Range ) == item.Context ).ToHashSet();
        return ( [ .. findings.Where( finding => !retained.Contains( new( finding, ProofingContext( sources[ finding.Path ], finding.Range )! ) ) ) ], retained );
    }

    private static string? ProofingContext( string source, SourceTextRange range )
    {
        if ( range.Offset < 0 || range.Length < 0 || range.Offset > source.Length - range.Length )
            return null;
        var first = Math.Max( 0, range.Offset - ProofingContextCharacters );
        var last = Math.Min( source.Length, range.Offset + range.Length + ProofingContextCharacters );
        return source[ first .. last ];
    }
}
