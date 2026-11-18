using static BookProof.Core.InspectionRow;

namespace BookProof.Core;

public sealed class ReviewAnalysis( Func<ReviewProject, IEnumerable<InspectionRow>>? inspect = null )
{
    private sealed record BookStamp( Book? Book, long Resources, ( ContentDocument Document, long Revision )[] Documents, ImmutableArray<MetadataItem> Metadata )
    {
        internal static BookStamp Capture( Book? book ) => new( book,
            book?.Resources.Revision ?? 0,
            book?.AllDocuments.Select( document => ( document, document.Revision ) ).ToArray() ?? [],
            book?.Metadata ?? [] );

        internal bool Matches( BookStamp? other ) => other is not null && ReferenceEquals( Book, other.Book ) && Resources == other.Resources && Documents.SequenceEqual( other.Documents ) && Metadata.SequenceEqual( other.Metadata );

        internal bool MatchesCurrent( Book? book )
        {
            if ( !ReferenceEquals( Book, book ) )
                return false;
            if ( book is null )
                return true;
            return Resources == book.Resources.Revision && Documents.SequenceEqual( book.AllDocuments.Select( document => ( document, document.Revision ) ) ) && Metadata.SequenceEqual( book.Metadata );
        }
    }

    private BookStamp? _original, _revision;
    private CompareOptions? _options;
    private string? _profile;
    private long _generation;
    private readonly SemaphoreSlim _worker = new( 1, 1 );

    public Comparison? Comparison { get; private set; }

    public Book? ComparedOriginal => _original?.Book;

    public IReadOnlyList<PageMarker> OriginalPages { get; private set; } = [];
    public ValidationCheck Validation { get; private set; } = new();
    public int ComparisonRuns { get; private set; }
    public int ValidationRuns { get; private set; }

    public bool IsComparisonCurrent( ReviewProject project ) => Comparison is not null && project.Options == _options && IsContentCurrent( project );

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
        Comparison = null;
        Validation = new();
        OriginalPages = [];
        _original = _revision = null;
        _options = null;
        _profile = null;
    }

    public async Task<bool> PrepareAsync( ReviewProject project, long version, bool forceValidation = false, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var generation = ++ _generation;
        var before = BookStamp.Capture( project.Before );
        var after = BookStamp.Capture( project.After );
        var profile = project.Profile.ToJson();
        var options = project.Options;
        var booksChanged = !before.Matches( _original ) || !after.Matches( _revision );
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
        var input = new AnalysisInput( original, revision, before.Book, after.Book, options, profile, version, booksChanged, compare, validate,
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
        Book? OriginalIdentity,
        Book? RevisionIdentity,
        CompareOptions Options,
        string Profile,
        long Version,
        bool BooksChanged,
        bool Compare,
        bool Validate,
        Comparison? PriorComparison,
        ValidationCheck PriorValidation,
        IReadOnlyList<PageMarker> PriorPages );

    private sealed record AnalysisOutput( Comparison? Comparison, ValidationCheck Validation, IReadOnlyList<PageMarker> Pages );

    private async Task<AnalysisOutput> AnalyzeAsync( AnalysisInput input, CancellationToken cancellationToken )
    {
        var before = input.Original is { } original ? await original.RestoreAsync( cancellationToken ).ConfigureAwait( false ) : null;
        var after = input.Revision is { } revision ? await revision.RestoreAsync( cancellationToken ).ConfigureAwait( false ) : null;
        var comparison = input.PriorComparison;
        if ( input.Compare )
        {
            comparison = before is null || after is null ? null : comparison is null
                ? ComparisonEngine.Compare( before, after, input.Options, cancellationToken )
                : ComparisonEngine.Update( comparison, before, after, input.Options, cancellationToken );
        }

        var pages = input.BooksChanged ? before is null ? [] : TextProjection.Build( before, new(), cancellationToken ).Pages : input.PriorPages;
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
            issues = ( inspect?.Invoke( frozen ) ?? Inspect( frozen, cancellationToken ) ).ToArray();
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            failure = error.Message;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new( input.RevisionIdentity,
            input.OriginalIdentity,
            input.Profile,
            failure is null ? input.Version : ValidationCheck.UnvalidatedVersion,
            issues,
            failure,
            ValidationReportSnapshot.Capture( after, before, frozen.Profile, input.Version, issues, failure, time ) );
    }

    public static IEnumerable<InspectionRow> Inspect( ReviewProject project ) => Inspect( project, default );

    private static IEnumerable<InspectionRow> Inspect( ReviewProject project, CancellationToken cancellationToken )
    {
        var findings = Inspector.Inspect( project.After!, project.Profile, cancellationToken: cancellationToken ).Where( row => row.Category == IssueCategory );
        return project.Before is null ? findings : findings.Concat( Inspector.CompareSemantics( project.Before, project.After!, cancellationToken ).Where( row => row.Severity != InformationSeverity ) );
    }
}
