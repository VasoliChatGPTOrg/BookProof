namespace Vipl.BookProof.Proofing;

public sealed record SuppressedProofingOccurrence( ProofingDiagnostic Finding, string Context );

/// <summary>One view's published check and temporary ignores. Late scans cannot change the active results or their ignore list.</summary>
public sealed class ProofingResults( FindingsRegistry registry, Action? published = null )
{
    private sealed record Publication( FindingsRun Run, ProofingScope Request, ProofingSettings Settings, bool Live, ProofingProviders? Providers );

    private Publication? _publication;
    private const int ProofingContextCharacters = 16;

    private HashSet<SuppressedProofingOccurrence> _ignoredOccurrences = [];
    private EditingSession? _ignoredOccurrenceSession;

    public bool Live => _publication?.Live == true;

    public ProofingQueue? Current( EditingSession session ) =>
        Last( session ) is { } queue && queue.Request.IsCurrent( session ) && registry.IsCurrent( session, queue.Results ) ? queue : null;

    /// <summary>The last published check, which stays after the book or a draft changed. Only <see cref="Current"/> may be acted on.</summary>
    public ProofingQueue? Last( EditingSession session ) =>
        _publication is { } publication && ReferenceEquals( publication.Request.Session, session ) &&
        registry.Current( session, FindingSource.Proofing ) is { } findings && ReferenceEquals( publication.Run, findings.Run )
            ? new( publication.Request, publication.Settings, findings, publication.Live, publication.Providers ) : null;

    public void Clear( EditingSession session )
    {
        _publication = null;
        registry.Withdraw( session, FindingSource.Proofing );
    }

    public void ChangeSettings( EditingSession session, Action change )
    {
        var publication = Current( session ) is null ? null : _publication;
        change();
        session.Touch();
        if ( publication is not null && ReferenceEquals( publication, _publication ) )
        {
            _publication = publication with
            {
                Request = publication.Request with
                {
                    Version = session.ChangeVersion
                }
            };
        }
    }

    public IEnumerable<SuppressedProofingOccurrence> Ignored( EditingSession session ) =>
        ReferenceEquals( session, _ignoredOccurrenceSession ) ? _ignoredOccurrences : [];

    public void Restore( SuppressedProofingOccurrence occurrence ) => _ignoredOccurrences.Remove( occurrence );

    public bool IgnoreOnce( ProofingQueue queue, ProofingDiagnostic finding )
    {
        var source = queue.Request.Sources.Single( item => item.Path == finding.Path ).Text;
        if ( Context( source, finding.Range ) is not { } context || !Resolve( queue, [ finding ], FindingResolution.Ignored ) )
            return false;
        _ignoredOccurrences.Add( new( finding, context ) );
        return true;
    }

    public void IgnoreMatching( ProofingQueue queue, ProofingIgnoreRule rule )
    {
        var request = queue.Request;
        if ( !queue.SameVersion( Current( request.Session ) ) )
            return;
        var state = request.Session.Workspace;
        state.ProofingIgnoreRules.Add( rule );
        request.Session.Touch();
        Resolve( queue,
            queue.Open.Where( finding => state.ProofingIgnoreRules.Any( item => item.Matches( finding ) ) ),
            FindingResolution.Ignored,
            request with
            {
                Version = request.Session.ChangeVersion
            } );
    }

    /// <summary>
    /// Publishes the findings of <paramref name="run"/> as the registry's proofing result and makes it the queue. A run that
    /// is no longer the latest, or reads an older draft, publishes nothing and the current queue stays.
    /// </summary>
    public bool Publish( FindingsRun run, ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false,
        ProofingProviders? providers = null, IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )>? resolved = null )
    {
        var retainedIgnores = RetainProofingIgnores( request );
        var ignored = retainedIgnores.Count == 0 ? null : retainedIgnores.Select( item => item.Finding ).ToHashSet();
        var open = findings.Where( finding => ignored?.Contains( finding ) != true &&
            !request.Session.Workspace.ProofingIgnoreRules.Any( rule => rule.Matches( finding ) ) ).ToImmutableArray();
        // An occurrence ignored once returns when its context changed; it is then listed once, as unresolved.
        var results = FindingsSnapshot.ForProofing( run, open, ( resolved ?? [] ).Where( entry => !open.Contains( entry.Diagnostic ) ) );
        if ( !registry.Publish( results ) )
            return false;
        _ignoredOccurrences = retainedIgnores;
        _ignoredOccurrenceSession = request.Session;
        _publication = new( run, request, settings, live, providers );
        published?.Invoke();
        return true;
    }

    /// <summary>
    /// Records that <paramref name="findings"/> were accepted or ignored as a new registry snapshot of the queue's run, and
    /// keeps the queue on it. Refused when the queue's result is no longer the published one.
    /// </summary>
    private bool Resolve( ProofingQueue queue, IEnumerable<ProofingDiagnostic> findings, FindingResolution resolution, ProofingScope? request = null )
    {
        if ( _publication is not { } publication || !ReferenceEquals( publication.Request, queue.Request ) )
            return false;
        var chosen = findings.ToHashSet();
        var ids = queue.Findings
            .Where( finding => finding.Resolution == FindingResolution.Open && chosen.Contains( finding.Diagnostic ) )
            .Select( finding => finding.Id );
        var revised = queue.Results.Resolve( ids, resolution );
        if ( !registry.Revise( queue.Results, revised ) )
            return false;
        if ( request is not null && ReferenceEquals( publication, _publication ) )
        {
            _publication = publication with
            {
                Request = request
            };
        }
        return true;
    }

    /// <summary>Keeps a remembered ignore if its source was outside this scan or its local context still matches.</summary>
    private HashSet<SuppressedProofingOccurrence> RetainProofingIgnores( ProofingScope request )
    {
        if ( !ReferenceEquals( request.Session, _ignoredOccurrenceSession ) || _ignoredOccurrences.Count == 0 )
            return [];
        var sources = request.Sources.ToDictionary( source => source.Path, source => source.Text, StringComparer.Ordinal );
        return [ .. _ignoredOccurrences.Where( item => !sources.TryGetValue( item.Finding.Path, out var source ) ||
            Context( source, item.Finding.Range ) == item.Context ) ];
    }

    public static string? Context( string source, SourceTextRange range )
    {
        if ( range.Offset < 0 || range.Length < 0 || range.Offset > source.Length - range.Length )
            return null;
        var first = Math.Max( 0, range.Offset - ProofingContextCharacters );
        var last = Math.Min( source.Length, range.Offset + range.Length + ProofingContextCharacters );
        return source[ first .. last ];
    }
}
