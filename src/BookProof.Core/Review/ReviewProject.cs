using System.Text.Json;

namespace BookProof.Core;

public sealed partial class ReviewProject
{
    public const string FileExtension = ".bookproof";

    private Dictionary<string, JsonElement>? _additionalSettings;
    private readonly Dictionary<string, ImmutableArray<byte>> _additionalEntries = new( StringComparer.Ordinal );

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

    public byte[]? PdfBytes
    {
        get => PdfContent.IsDefault ? null : PdfContent.ToArray();
        set => PdfContent = value is null ? default : [ .. value ];
    }

    public List<PdfVerification> PdfVerifications { get; set; } = [];
    public List<PdfReferenceRegion> PdfRegions { get; set; } = [];
    public string? PdfName { get; set; }
    public int PdfPage { get; set; } = 1;
    public PageMapping PageMapping { get; set; } = new();
    public CompareOptions Options { get; set; } = new();
    public ValidationProfile Profile { get; set; } = new();
    public HashSet<string> Reviewed { get; set; } = [];
    public WorkspaceState Workspace { get; set; } = new();
    public List<string> LoadWarnings { get; } = [];
}
