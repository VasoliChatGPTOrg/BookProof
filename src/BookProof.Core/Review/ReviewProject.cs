using System.Text.Json;

namespace Vipl.BookProof.Core;

public sealed partial class ReviewProject
{
    public const string FileExtension = ".bookproof";

    private Dictionary<string, JsonElement>? _additionalSettings;
    private readonly Dictionary<string, ImmutableArray<byte>> _additionalEntries = new( StringComparer.Ordinal );
    private ImmutableArray<PdfVerification> _pdfVerifications = [];
    private ImmutableArray<PdfReferenceRegion> _pdfRegions = [];
    private ImmutableArray<byte> _pdfContent;
    private string? _pdfName;
    private int _pdfPage = 1;
    private PageMapping _pageMapping = new();
    private CompareOptions _options = new();
    private ImmutableHashSet<string> _reviewed = [];
    private Book? _before, _after;
    private ValidationProfile _profile = new();
    private WorkspaceState _workspace = new();

    public string? CompatibilitySourcePath { get; private set; }

    public bool RequiresCompatibilityCopy => CompatibilitySourcePath is not null;

    public CitationLibrary Citations { get; private set; } = new();

    /// <summary>Works, sources, reference schemes and their coordinates in the revision (#606); empty until a scheme is defined.</summary>
    public ReferenceSystemLibrary References { get; private set; } = new();

    public string ValidateSaveDestination( string path )
    {
        var full = Path.GetFullPath( path );
        if ( CompatibilitySourcePath is not null )
        {
            OutputFile.ProtectInputs( full, [ CompatibilitySourcePath ],
                ErrorText.WorkspaceSettingsCouldNotBeFullyRestoredSaveA );
        }

        return full;
    }

    /// <summary>The original book. EditingSession owns replacing it after construction.</summary>
    public Book? Before
    {
        get => _before;
        init => _before = value;
    }

    /// <summary>The revision book. EditingSession owns replacing it through loading, applying and history.</summary>
    public Book? After
    {
        get => _after;
        init => _after = value;
    }

    /// <summary>Scan bytes. EditingSession owns replacing the scan together with its alignment.</summary>
    public ImmutableArray<byte> PdfContent
    {
        get => _pdfContent;
        init => _pdfContent = value;
    }


    /// <summary>Manual PDF verifications. EditingSession owns later changes so each one advances the project version.</summary>
    public IReadOnlyList<PdfVerification> PdfVerifications
    {
        get => _pdfVerifications;
        init => _pdfVerifications = [ .. value ];
    }

    /// <summary>Manual PDF reference rectangles, at most one per scan page. EditingSession owns later changes.</summary>
    public IReadOnlyList<PdfReferenceRegion> PdfRegions
    {
        get => _pdfRegions;
        init => _pdfRegions = [ .. value ];
    }

    public string? PdfName
    {
        get => _pdfName;
        init => _pdfName = value;
    }

    /// <summary>Saved scan page. EditingSession moves it as view state without advancing the version.</summary>
    public int PdfPage
    {
        get => _pdfPage;
        init => _pdfPage = value;
    }

    /// <summary>PDF page calibration. EditingSession owns replacing it and changing its offset and anchors.</summary>
    public PageMapping PageMapping
    {
        get => _pageMapping;
        init => _pageMapping = value;
    }

    /// <summary>Comparison normalization. EditingSession owns changes because analysis currency depends on it.</summary>
    public CompareOptions Options
    {
        get => _options;
        init => _options = value;
    }

    /// <summary>The validation profile. EditingSession owns replacing it because validation currency depends on it.</summary>
    public ValidationProfile Profile
    {
        get => _profile;
        init => _profile = value;
    }

    /// <summary>Stable baseline/content fingerprints. EditingSession retains only decisions matching the committed comparison.</summary>
    public ImmutableHashSet<string> Reviewed
    {
        get => _reviewed;
        init => _reviewed = value;
    }

    /// <summary>Saved workspace state, replaced only when a session adopts its own state or a project restores saved settings.</summary>
    public WorkspaceState Workspace
    {
        get => _workspace;
        init => _workspace = value;
    }

    public List<string> LoadWarnings { get; } = [];

    internal bool RemovePdfRegion( string sourceHash, int page ) => Replace( ref _pdfRegions, _pdfRegions.RemoveAll( region => region.SourceHash == sourceHash && region.Page == page ) );

    internal void SetPdfRegion( PdfReferenceRegion region )
    {
        RemovePdfRegion( region.SourceHash, region.Page );
        _pdfRegions = _pdfRegions.Add( region );
    }

    internal bool RemovePdfVerification( string fingerprint ) => Replace( ref _pdfVerifications, _pdfVerifications.RemoveAll( verification => verification.Fingerprint == fingerprint ) );

    internal void RecordPdfVerification( PdfVerification verification ) => _pdfVerifications = _pdfVerifications
        .RemoveAll( existing => existing.SharesTarget( verification ) )
        .Add( verification );

    /// <summary>A replaced scan invalidates its calibration, rectangles and verifications together.</summary>
    internal void ResetPdfAlignment()
    {
        ResetPageMapping();
        _pdfRegions = [];
        _pdfVerifications = [];
    }

    internal void ResetPageMapping() => _pageMapping = new();

    internal void ReplaceBook( BookSide side, Book? book )
    {
        if ( side == BookSide.Original )
        {
            _before = book;
        }
        else
        {
            _after = book;
        }
    }

    internal void ReplaceProfile( ValidationProfile profile ) => _profile = profile;

    internal void ReplaceCitations( CitationLibrary citations )
    {
        if ( citations is null )
        {
            throw new InvalidDataException( ErrorText.InvalidCitationLibrary );
        }
        citations.Validate();
        Citations = citations;
    }

    internal void ReplaceReferences( ReferenceSystemLibrary references )
    {
        if ( references is null )
        {
            throw new InvalidDataException( ErrorText.InvalidReferenceSystems );
        }
        references.Validate();
        References = references;
    }

    internal void ReplaceWorkspace( WorkspaceState workspace ) => _workspace = workspace;

    internal void ReplacePdf( ImmutableArray<byte> content, string? name, int page )
    {
        _pdfContent = content;
        _pdfName = name;
        _pdfPage = page;
    }

    internal void ShowPdfPage( int page ) => _pdfPage = page;

    internal void SetReviewed( string fingerprint, bool reviewed ) => _reviewed = reviewed ? _reviewed.Add( fingerprint ) : _reviewed.Remove( fingerprint );

    internal void ReplaceReviewed( IEnumerable<string> fingerprints ) => _reviewed = [ .. fingerprints ];

    internal bool ChangeOptions( CompareOptions options )
    {
        if ( options == _options )
            return false;
        _options = options;
        return true;
    }

    private static bool Replace<T>( ref ImmutableArray<T> current, ImmutableArray<T> next )
    {
        var changed = next.Length != current.Length;
        current = next;
        return changed;
    }
}
