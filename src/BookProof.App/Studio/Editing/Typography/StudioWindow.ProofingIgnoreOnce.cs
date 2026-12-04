using Vipl.BookProof.App.Shell.Panels;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const int ProofingContextCharacters = 16;

    private sealed record SuppressedProofingOccurrence( ProofingDiagnostic Finding, string Context );

    private readonly HashSet<SuppressedProofingOccurrence> _ignoredOccurrences = [];
    private EditingSession? _ignoredOccurrenceSession;

    private string? IgnoreProofingUnavailable() => ListedProofingIssueUnavailable() ?? ProofingCorrectionPaneUnavailable() ??
        ( VisibleProofingIssues().Contains( _activeProofingIssue! ) ? null : UiText.ProofingFindingResolved );

    /// <summary>
    /// Corrections and ignores start only from the revision: while the read-only original or the PDF is the active pane they
    /// are refused, and going to the finding opens it in the revision.
    /// </summary>
    private string? ProofingCorrectionPaneUnavailable() => State.ActiveSide == BookSide.Revision && !PdfFocused ? null : UiText.ProofingReadOnlyPane;

    private void IgnoreProofingOccurrence()
    {
        if ( CommandRefused( "ignore-once" ) || CurrentProofingQueue is not { } queue || _activeProofingIssue is not { } finding )
            return;
        var source = queue.Request.Sources.Single( item => item.Path == finding.Path ).Text;
        _ignoredOccurrences.Add( new( finding, ProofingContext( source, finding.Range )! ) );
        _proofingQueue = queue.Resolve( [ finding ], ProofingFindingStatus.Ignored ) with
        {
            Findings = queue.Findings.Remove( finding )
        };
        _activeProofingIssue = null;
        GlobalStatus.Text = UiText.ProofingOccurrenceIgnored;
        UpdateContentCommands();
    }

    private ImmutableArray<ProofingDiagnostic> RetainUnsuppressedFindings( ProofingScope request, IReadOnlyList<ProofingDiagnostic> findings )
    {
        if ( !ReferenceEquals( request.Session, _ignoredOccurrenceSession ) )
        {
            _ignoredOccurrences.Clear();
            _ignoredOccurrenceSession = request.Session;
        }
        if ( _ignoredOccurrences.Count == 0 )
            return [ .. findings ];
        var sources = request.Sources.ToDictionary( source => source.Path, source => source.Text, StringComparer.Ordinal );
        _ignoredOccurrences.RemoveWhere( item => sources.TryGetValue( item.Finding.Path, out var source ) &&
            ProofingContext( source, item.Finding.Range ) != item.Context );
        return [ .. findings.Where( finding => !_ignoredOccurrences.Contains( new( finding, ProofingContext( sources[ finding.Path ], finding.Range )! ) ) ) ];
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
