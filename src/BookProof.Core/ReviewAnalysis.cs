namespace BookProof.Core;

public sealed record ValidationCheck( Book? Revision = null,
Book? Original = null,
string? Profile = null,
    long Version = - 1,
InspectionRow[ ]? Findings = null,
string? Failure = null,
ValidationReportSnapshot? Report = null )
{
    public InspectionRow[ ] Issues=>Findings ?? [ ];
}

public sealed class ReviewAnalysis( Func<ReviewProject, IEnumerable<InspectionRow>>? inspect = null )
{
    private sealed record BookStamp( Book? Book, long Resources, ( ContentDocument Document, long Revision )[ ] Documents, MetadataItem[ ] Metadata )
    {
        internal static BookStamp Capture( Book? book )=>new( book,
book?.Resources.Revision ?? 0,
            book?.AllDocuments.Select( document=>( document, document.Revision ) ).ToArray( ) ?? [ ],
book?.Metadata.ToArray( ) ?? [ ] );
        internal bool Matches( BookStamp? other )=>other != null && ReferenceEquals( Book, other.Book ) && Resources == other.Resources && Documents.SequenceEqual( other.Documents ) && Metadata.SequenceEqual( other.Metadata );
    }
    private readonly SnapshotAssets _originalAssets = new( ), _revisionAssets = new( );
    private BookStamp? _original, _revision;
    private CompareOptions? _options;
    private string? _profile;
    private long _generation;
    private readonly SemaphoreSlim _worker = new( 1, 1 );
    public Comparison? Comparison
    {
        get; private set;
    }
    public Book? ComparedOriginal=>_original?.Book;
    public List<PageMarker> OriginalPages
    {
        get; private set;
    } = [ ];
    public ValidationCheck Validation
    {
        get; private set;
    } = new( );
    public int ComparisonRuns
    {
        get; private set;
    }
    public int ValidationRuns
    {
        get; private set;
    }
    public bool IsComparisonCurrent( ReviewProject project )=>Comparison != null && project.Options == _options && BookStamp.Capture( project.Before ).Matches( _original ) && BookStamp.Capture( project.After ).Matches( _revision );
    public void Clear( )
    {
        _generation ++;
        Comparison = null;
        Validation = new( );
        OriginalPages = [ ];
        _original = _revision = null;
        _originalAssets.Clear( );
        _revisionAssets.Clear( );
        _options = null;
        _profile = null;
    }
    public async Task<bool> PrepareAsync( ReviewProject project, long version, bool forceValidation = false, CancellationToken ct = default )
    {
        var generation = ++ _generation;
        var before = BookStamp.Capture( project.Before );
        var after = BookStamp.Capture( project.After );
        var profile = project.Profile.ToJson( );
        var options = project.Options;
        var booksChanged = ! before.Matches( _original ) || ! after.Matches( _revision );
        var compare = booksChanged || options != _options;
        var validate = booksChanged || profile != _profile || forceValidation;
        if ( ! compare && ! validate )
            return true;
        var original = project.Before is { } left ? BookSnapshot.Capture( left, _originalAssets, ct ):null;
        var revision = project.After is { } right ? BookSnapshot.Capture( right, _revisionAssets, ct ):null;
        if ( original == null && revision == null )
        {
            Comparison = null;
            Validation = new( );
            OriginalPages = [ ];
            _original = before;
            _revision = after;
            _profile = profile;
            _options = options;
            return true;
        }
        var prior = Comparison;
        var pages = OriginalPages;
        var validation = Validation;
        await _worker.WaitAsync( ct );
        ( Comparison? comparison, ValidationCheck validation, List<PageMarker> pages ) computed;
        try
        {
            if ( generation != _generation )
                return false;
            computed = await Task.Run( async ( )=>
            {
                var left = original == null ? null:await original.RestoreAsync( ct ).ConfigureAwait( false );
                var right = revision == null ? null:await revision.RestoreAsync( ct ).ConfigureAwait( false );
                var frozen = new ReviewProject
                {
                    Before = left,
                    After = right,
                    Profile = ValidationProfile.FromJson( profile ),
                    Options = options
                };
                var comparison = compare ? ( left == null || right == null ? null:prior == null ? ComparisonEngine.Compare( left, right, options, ct ):ComparisonEngine.Update( prior, left, right, options, ct ) ):prior;
                if ( booksChanged )
                {
                    pages = left == null ? [ ]:TextProjection.Build( left, new( ) ).Pages;
                }

                if ( validate )
                {
                    validation = new( );
                    if ( right != null )
                    {
                        InspectionRow[ ] issues = [ ];
                        string? failure = null;
                        var time = DateTimeOffset.UtcNow;
                        try
                        {
                            issues = ( inspect ?? Inspect )( frozen ).ToArray( );
                        }
                        catch ( Exception error )
                        {
                            failure = error.Message;
                        }
                        validation = new( after.Book,
before.Book,
profile,
failure == null ? version:- 1,
issues,
failure,
                            ValidationReportSnapshot.Capture( right, left, frozen.Profile, version, issues, failure, time ) );
                    }
                }
                return ( comparison, validation, pages );
            },
ct );
        }
        finally
        {
            _worker.Release( );
        }
        ct.ThrowIfCancellationRequested( );
        if ( generation != _generation || ! before.Matches( BookStamp.Capture( project.Before ) ) || ! after.Matches( BookStamp.Capture( project.After ) ) || profile != project.Profile.ToJson( ) || options != project.Options )
            return false;
        Comparison = computed.comparison;
        Validation = computed.validation;
        OriginalPages = computed.pages;
        _original = before;
        _revision = after;
        _profile = profile;
        _options = options;
        if ( compare && Comparison != null )
        {
            ComparisonRuns ++;
        }

        if ( validate && after.Book != null )
        {
            ValidationRuns ++;
        }

        return true;
    }
    public static IEnumerable<InspectionRow> Inspect( ReviewProject project )
    {
        var findings = Inspector.Inspect( project.After !, project.Profile ).Where( row=>row.Category == "Issues" );
        return project.Before == null ? findings:findings.Concat( Inspector.CompareSemantics( project.Before, project.After ! ).Where( row=>row.Severity != "Info" ) );
    }
}
