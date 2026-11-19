using System.Text.Json;

namespace BookProof.Core;

public sealed partial class ReviewProject
{
    public const string FileExtension = ".bookproof";

    private Dictionary<string, JsonElement>? _additionalSettings;
    private readonly Dictionary<string, ImmutableArray<byte>> _additionalEntries = new( StringComparer.Ordinal );
    private ImmutableArray<PdfVerification> _pdfVerifications = [];
    private ImmutableArray<PdfReferenceRegion> _pdfRegions = [];
    private PageMapping _pageMapping = new();
    private CompareOptions _options = new();
    private ImmutableHashSet<string> _reviewed = [];

    public string? CompatibilitySourcePath { get; private set; }

    public bool RequiresCompatibilityCopy => CompatibilitySourcePath is not null;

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

    public Book? Before { get; set; }
    public Book? After { get; set; }
    public ImmutableArray<byte> PdfContent { get; set; }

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

    public string? PdfName { get; set; }
    public int PdfPage { get; set; } = 1;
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

    public ValidationProfile Profile { get; set; } = new();
    /// <summary>Fingerprints of reviewed changes. EditingSession owns changes because transactions clear or restore them.</summary>
    public ImmutableHashSet<string> Reviewed
    {
        get => _reviewed;
        init => _reviewed = value;
    }

    public WorkspaceState Workspace { get; set; } = new();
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
