using Vipl.BookProof.BookModel.Localization;
using static Vipl.BookProof.Validation.InspectionRow;

namespace Vipl.BookProof.ReviewEngine;

public sealed record DraftReview( long Version, Comparison? Comparison, ValidationCheck Validation )
{
    /// <summary>The comparison of the committed books that the drafts were added to. Another one there makes this review outdated.</summary>
    public Comparison? Committed { get; init; }
}

/// <summary>
/// Compares and validates the current drafts on one worker at a time. It owns that worker's semaphore and is disposed by
/// its owner, the application's service provider, after the last window closed.
/// </summary>
public sealed class ReviewAnalysis( Func<ReviewProject, IEnumerable<InspectionRow>>? inspect = null ) : IDisposable
{
    private static readonly CompareOptions PrintedPageOptions = new();

    private BookRevision? _original, _revision;
    private CompareOptions? _options;
    private string? _profile;
    private long _generation;
    private long _previewReset;
    private readonly SemaphoreSlim _worker = new( 1, 1 );

    public Comparison? Comparison { get; private set; }

    public Book? ComparedOriginal => _original?.Book;

    public IReadOnlyList<PageMarker> OriginalPages { get; private set; } = [];
    public ValidationCheck Validation { get; private set; } = new();
    public int ComparisonRuns { get; private set; }
    public int ValidationRuns { get; private set; }

    public bool IsComparisonCurrent( ReviewProject project ) => Comparison is not null && project.Options == _options && IsContentCurrent( project );

    /// <summary>The committed comparison available to read-only consumers of this session.</summary>
    public Comparison? CurrentComparison( EditingSession session ) => IsComparisonCurrent( session.Project ) ? Comparison : null;

    /// <summary>
    /// Reconciles imported or externally changed review state only against a current committed comparison. While drafts wait, decisions about
    /// differences that only the drafts have stay (#739); the change that applies or discards the drafts is followed by another reconciliation.
    /// </summary>
    public bool ReconcileReviewDecisions( EditingSession session ) => Comparison is not null && session.Project.Options == _options &&
        _original is not null && _revision is not null && !session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } ) &&
        session.RetainReviewed( Comparison, _original, _revision );

    public bool IsContentCurrent( ReviewProject project ) => _original?.MatchesCurrent( project.Before ) == true && _revision?.MatchesCurrent( project.After ) == true;

    public bool IsFindingCurrent( ReviewProject project, InspectionRow finding ) => IsContentCurrent( project ) &&
        Validation.Profile == project.Profile.ToJson() && Validation.Issues.Any( current => ReferenceEquals( current, finding ) );

    public ValidationState StateFor( EditingSession session )
    {
        var drafts = session.Buffers.Where( buffer => buffer.Modified ).ToArray();
        return new( Validation,
            session.Project.After is not null,
            !IsContentCurrent( session.Project ),
            Validation.Profile != session.Project.Profile.ToJson(),
            drafts.Length,
            drafts.Count( buffer => buffer.Error is not null ) );
    }

    public void Clear()
    {
        _generation ++;
        _previewReset ++;
        Forget();
    }

    /// <summary>
    /// Forgets the results of books that the project no longer holds, for a workspace that is shown before it has new ones.
    /// The results of an earlier state of its books stay and are outdated until the next preparation.
    /// </summary>
    public void ForgetOtherBooks( ReviewProject project )
    {
        if ( !ReferenceEquals( _original?.Book, project.Before ) || !ReferenceEquals( _revision?.Book, project.After ) )
        {
            Forget();
        }
    }

    private void Forget()
    {
        Comparison = null;
        Validation = new();
        OriginalPages = [];
        _original = _revision = null;
        _options = null;
        _profile = null;
    }

    /// <summary>Analyzes a private draft snapshot and returns it only while its session inputs remain current.</summary>
    public async Task<DraftReview?> PreviewDraftsAsync( EditingSession session, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        // Each view cancels its own superseded requests. Only a workspace reset
        // invalidates every preview sharing this worker, including queued requests.
        var reset = _previewReset;
        var buffers = session.Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } ).ToArray();
        var after = session.Project.After;
        if ( buffers.Length == 0 || buffers.Any( buffer => buffer.Error is not null ) || after is null )
            return null;

        var project = session.Project;
        var version = session.ChangeVersion;
        var original = BookRevision.Capture( project.Before );
        var revision = BookRevision.Capture( project.After );
        var input = new AnalysisInput( project.Before is { } before ? BookSnapshot.Capture( before, ct ) : null,
            BookSnapshot.Capture( after, ct ),
            project.Options,
            project.Profile.ToJson(),
            version,
            true,
            true,
            true,
            Comparison,
            Validation,
            OriginalPages )
        {
            Drafts = [ .. buffers.Select( buffer => new TextResourceEdit( buffer.Path, buffer.Draft ) ) ]
        };
        await _worker.WaitAsync( ct );
        AnalysisOutput output;
        try
        {
            if ( reset != _previewReset || session.ChangeVersion != version )
                return null;
            output = await Task.Run( () => AnalyzeAsync( input, ct ), ct );
        }
        finally
        {
            _worker.Release();
        }
        ct.ThrowIfCancellationRequested();
        if ( reset != _previewReset || session.ChangeVersion != version ||
            !original.MatchesCurrent( project.Before ) || !revision.MatchesCurrent( project.After ) ||
            project.Options != input.Options || project.Profile.ToJson() != input.Profile )
            return null;
        return new( version, output.Comparison, output.Validation )
        {
            Committed = input.PriorComparison
        };
    }

    public async Task<bool> PrepareAsync( ReviewProject project, long version, bool forceValidation = false, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var generation = ++ _generation;
        var before = BookRevision.Capture( project.Before );
        var after = BookRevision.Capture( project.After );
        var profile = project.Profile.ToJson();
        var options = project.Options;
        var originalChanged = !before.Matches( _original );
        var booksChanged = originalChanged || !after.Matches( _revision );
        var compare = booksChanged || options != _options;
        var validate = booksChanged || profile != _profile || forceValidation;
        if ( !compare && !validate )
            return true;
        var original = project.Before is { } left ? BookSnapshot.Capture( left, ct ) : null;
        var revision = project.After is { } right ? BookSnapshot.Capture( right, ct ) : null;
        if ( original is null && revision is null )
        {
            Comparison = null;
            Validation = new();
            OriginalPages = [];
            _original = before;
            _revision = after;
            _profile = profile;
            _options = options;
            return true;
        }
        var input = new AnalysisInput( original, revision, options, profile, version, originalChanged, compare, validate,
            Comparison, Validation, OriginalPages );
        await _worker.WaitAsync( ct );
        AnalysisOutput computed;
        try
        {
            if ( generation != _generation )
                return false;
            computed = await Task.Run( () => AnalyzeAsync( input, ct ), ct );
        }
        finally
        {
            _worker.Release();
        }
        ct.ThrowIfCancellationRequested();
        if ( generation != _generation || !before.MatchesCurrent( project.Before ) || !after.MatchesCurrent( project.After ) || profile != project.Profile.ToJson() || options != project.Options )
            return false;
        Comparison = computed.Comparison;
        Validation = computed.Validation;
        OriginalPages = computed.Pages;
        _original = before;
        _revision = after;
        _profile = profile;
        _options = options;
        if ( compare && Comparison is not null )
        {
            ComparisonRuns ++;
        }

        if ( validate && after.Book is not null )
        {
            ValidationRuns ++;
        }

        return true;
    }

    private sealed record AnalysisInput( BookSnapshot? Original,
        BookSnapshot? Revision,
        CompareOptions Options,
        string Profile,
        long Version,
        bool OriginalChanged,
        bool Compare,
        bool Validate,
        Comparison? PriorComparison,
        ValidationCheck PriorValidation,
        IReadOnlyList<PageMarker> PriorPages )
    {
        internal ImmutableArray<TextResourceEdit> Drafts { get; init; } = [];
    }

    private sealed record AnalysisOutput( Comparison? Comparison, ValidationCheck Validation, IReadOnlyList<PageMarker> Pages );

    private async Task<AnalysisOutput> AnalyzeAsync( AnalysisInput input, CancellationToken cancellationToken )
    {
        var before = input.Original is { } original ? await original.RestoreAsync( cancellationToken ).ConfigureAwait( false ) : null;
        var after = input.Revision is { } revision ? await revision.RestoreAsync( cancellationToken ).ConfigureAwait( false ) : null;
        if ( after is not null )
        {
            after = await after.ApplyTextSourcesAsync( input.Drafts, cancellationToken ).ConfigureAwait( false );
        }
        var comparison = input.PriorComparison;
        if ( input.Compare )
        {
            comparison = before is null || after is null ? null : comparison is null
                ? ComparisonEngine.Compare( before, after, input.Options, cancellationToken )
                : ComparisonEngine.Update( comparison, before, after, input.Options, cancellationToken );
            if ( comparison is not null )
            {
                // The Changes list asks each change's kind; footnote pairing reads both books once, here off the UI thread.
                FootnotePairing.Of( comparison, cancellationToken );
            }
        }

        var pages = !input.OriginalChanged ? input.PriorPages : before is null ? [] :
            input.Options == PrintedPageOptions && comparison is not null ? comparison.Before.Pages :
            TextProjection.Build( before, PrintedPageOptions, cancellationToken ).Pages;
        var validation = input.Validate ? after is null ? new() : Validate( input, before, after, cancellationToken ) : input.PriorValidation;
        return new( comparison, validation, pages );
    }

    private ValidationCheck Validate( AnalysisInput input, Book? before, Book after, CancellationToken cancellationToken )
    {
        var frozen = new ReviewProject
        {
            Before = before,
            After = after,
            Profile = ValidationProfile.FromJson( input.Profile ),
            Options = input.Options
        };
        InspectionRow[] issues = [];
        string? failure = null;
        var time = DateTimeOffset.UtcNow;
        try
        {
            issues = [ .. inspect?.Invoke( frozen ) ?? InspectSnapshot( frozen, cancellationToken ) ];
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            failure = FailureReason.Of( error );
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new( before is not null,
            input.Profile,
            failure is null ? input.Version : ValidationCheck.UnvalidatedVersion,
            issues,
            failure,
            ValidationReportSnapshot.Capture( after, before, frozen.Profile, input.Version, issues, failure, time ) );
    }

    public static IEnumerable<InspectionRow> Inspect( ReviewProject project ) => InspectSnapshot( project, CancellationToken.None );

    private static IEnumerable<InspectionRow> InspectSnapshot( ReviewProject project, CancellationToken cancellationToken )
    {
        var findings = Inspector.InspectIssues( project.After!, project.Profile, cancellationToken );
        return project.Before is null ? findings : findings.Concat( SemanticInspector.CompareSemantics( project.Before, project.After!, cancellationToken ).Where( row => row.Severity != InformationSeverity ) );
    }

    /// <summary>
    /// Disposes the worker semaphore when no analysis holds it. Work still running when the owner closes keeps it until it
    /// releases it in its finally block; the semaphore then holds no system handle, because this class never reads its
    /// AvailableWaitHandle, and later calls stop at their cancelled token before they wait.
    /// </summary>
    public void Dispose()
    {
        if ( _worker.Wait( 0 ) )
        {
            _worker.Dispose();
        }
    }
}
