using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BookProof.Core;

public sealed class ReviewProject
{
    public const int CurrentVersion = 2;
    private static readonly JsonSerializerOptions ProjectReadOptions = new( ValidationProfile.JsonOptions )
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    private Dictionary<string, JsonElement>? _additionalSettings;
    private readonly Dictionary<string, byte[]> _additionalEntries = new( StringComparer.Ordinal );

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
    public byte[]? PdfBytes { get; set; }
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

    public async Task SaveAsync( string path )
    {
        path = ValidateSaveDestination( path );
        await OutputFile.WriteAsync( path,
            async output =>
        {
            using var zip = new ZipArchive( output, ZipArchiveMode.Create, leaveOpen: true );
            var workspace = WorkspaceState.Restore( Workspace, Before, After, PdfBytes is not null );
            var written = new HashSet<string>( StringComparer.Ordinal );
            var manifest = new ProjectManifest( CurrentVersion, Before?.Name, After?.Name, PdfName, PdfPage, Options, Profile, PageMapping, Reviewed, JsonSerializer.SerializeToElement( workspace, ValidationProfile.JsonOptions ), PdfRegions, PdfVerifications )
            {
                AdditionalSettings = _additionalSettings
            };
            await Write( "project.json", JsonSerializer.SerializeToUtf8Bytes( manifest, ValidationProfile.JsonOptions ) );
            if ( Before is not null )
            {
                await Write( "before.bin", await Before.ExportBytesAsync() );
            }

            if ( After is not null )
            {
                await Write( "after.bin", await After.ExportBytesAsync() );
            }

            if ( Before is { IsEpub: false } )
            {
                foreach ( var ( name, data ) in Before.Resources.Where( r => r.Key != Before.Documents[ 0 ].Path ) )
                {
                    await Write( "before-assets/" + name, data.AsMemory() );
                }
            }

            if ( After is { IsEpub: false } )
            {
                foreach ( var ( name, data ) in After.Resources.Where( r => r.Key != After.Documents[ 0 ].Path ) )
                {
                    await Write( "after-assets/" + name, data.AsMemory() );
                }
            }

            if ( PdfBytes is not null )
            {
                await Write( "source.pdf", PdfBytes );
            }

            foreach ( var ( name, data ) in _additionalEntries )
            {
                await Write( name, data );
            }

            async Task Write( string name, ReadOnlyMemory<byte> data )
            {
                if ( !written.Add( name ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.ARetainedProjectAttachmentConflictsWithACurrentEntry, name ) );
                }

                var entry = zip.CreateEntry( name, name == "project.json" ? CompressionLevel.Optimal : CompressionLevel.NoCompression );
                await using var stream = entry.Open();
                await stream.WriteAsync( data );
            }
        },
            () => ValidateSaveDestination( path ) );
    }

    public static async Task<ReviewProject> LoadAsync( string path )
    {
        using var zip = ZipFile.OpenRead( path );
        if ( zip.Entries.Sum( x => x.Length ) > 1536L * 1024 * 1024 )
        {
            throw new InvalidDataException( ErrorText.ProjectExceedsTheDecompressedSizeLimit );
        }

        var consumed = new HashSet<string>( StringComparer.Ordinal );
        var names = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var entry in zip.Entries )
        {
            if ( !names.Add( entry.FullName ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectContainsADuplicateArchiveEntry, entry.FullName ) );
            }

            if ( Book.NormalizePath( entry.FullName ) != entry.FullName.TrimEnd( '/' ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectContainsANoncanonicalArchivePath, entry.FullName ) );
            }
        }
        var json = await Read( "project.json" ) ?? throw new InvalidDataException( ErrorText.NotABookProofProject );
        ProjectManifest manifest;
        try
        {
            using var document = JsonDocument.Parse( json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false
            } );
            var root = document.RootElement;
            if ( root.ValueKind != JsonValueKind.Object )
            {
                throw new InvalidDataException( ErrorText.TheProjectManifestMustBeAJSONObject );
            }

            var members = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            JsonElement version = default;
            foreach ( var member in root.EnumerateObject() )
            {
                if ( !members.Add( member.Name ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectManifestContainsADuplicateField, member.Name ) );
                }

                if ( member.Name.Equals( "Version", StringComparison.OrdinalIgnoreCase ) )
                {
                    version = member.Value;
                }
            }
            if ( version.ValueKind != JsonValueKind.Number || !version.TryGetInt32( out var number ) )
            {
                throw new InvalidDataException( ErrorText.ProjectVersionIsMissingOrInvalidBookProofSupportsProject );
            }

            if ( number is not ( 1 or CurrentVersion ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectVersionIsUnsupportedThisBookProofSupportsVersions1, number ) );
            }

            manifest = JsonSerializer.Deserialize<ProjectManifest>( json, ProjectReadOptions ) ?? throw new InvalidDataException( ErrorText.InvalidProjectManifest );
        }
        catch ( JsonException ex )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectManifestIsIncompatibleOrMalformedAtTheProject, ( ex.Path ?? "$" ) ), ex );
        }
        if ( manifest.Options is null || manifest.Profile is null || manifest.Mapping?.Anchors is null || manifest.Reviewed is null || manifest.Reviewed.Any( item => item is null ) )
        {
            throw new InvalidDataException( ErrorText.ProjectReviewStateIsMissingOrInvalidOptionsProfile );
        }

        if ( !Enum.IsDefined( manifest.Options.Scope ) )
        {
            throw new InvalidDataException( ErrorText.ProjectComparisonScopeIsUnsupportedTheProjectHasNot );
        }

        if ( manifest.Mapping.Anchors.Any( anchor => anchor is null ) )
        {
            throw new InvalidDataException( ErrorText.ProjectPageMappingContainsANullCalibrationAnchorThe );
        }

        try
        {
            manifest.Profile.ValidateConfiguration();
        }
        catch ( InvalidDataException ex )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.ProjectValidationProfileIsInvalidTheProjectHasNot, ex.Message ), ex );
        }
        var project = new ReviewProject
        {
            Options = manifest.Options,
            Profile = manifest.Profile,
            PdfVerifications = manifest.PdfVerifications?.Where( v => v is not null ).ToList() ?? [],
            PdfRegions = manifest.PdfRegions?.Where( r => r is not null ).ToList() ?? [],
            PageMapping = manifest.Mapping,
            Reviewed = manifest.Reviewed,
            PdfName = manifest.PdfName,
            PdfPage = manifest.PdfPage
        };
        project._additionalSettings = manifest.AdditionalSettings;
        if ( manifest.BeforeName is not null )
        {
            project.Before = await LoadBook( manifest.BeforeName, "before.bin", "before-assets/" );
        }

        if ( manifest.AfterName is not null )
        {
            project.After = await LoadBook( manifest.AfterName, "after.bin", "after-assets/" );
        }

        foreach ( var ( prefix, book ) in new[]
        {
            ( "before-assets/", project.Before ),
            ( "after-assets/", project.After )
        } )
        {
            if ( book is { IsEpub: false } )
            {
                foreach ( var entry in zip.Entries.Where( x => x.FullName.StartsWith( prefix ) && !x.FullName.EndsWith( '/' ) ) )
                {
                    var resource = Book.NormalizePath( entry.FullName[ prefix.Length .. ] );
                    if ( resource != book.Documents[ 0 ].Path )
                    {
                        book.Resources[ resource ] = [ .. ( await Read( entry.FullName ) )! ];
                    }
                }
                book.AttachStyles();
            }
        }

        project.PdfBytes = await Read( "source.pdf" );
        WorkspaceState? saved = null;
        if ( manifest.Workspace is { ValueKind: JsonValueKind.Object } settings )
        {
            try
            {
                saved = settings.Deserialize<WorkspaceState>( ProjectReadOptions );
                if ( saved?.Version != WorkspaceState.CurrentVersion )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedWorkspaceSettings );
                }
                else if ( saved.Docking is { } docking && ( docking.Version != WorkspaceDockingState.CurrentVersion || docking.Panes?.Any( pane => !WorkspaceDockingState.KnownPane( pane.Key ) ) == true ) )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedDockingSettings );
                }
                else if ( saved.LayoutPresets?.Any( item => !Enum.IsDefined( item.Key ) || item.Value is null || item.Value.Version != WorkspaceLayoutPreset.CurrentVersion || item.Value.Docking is { } layoutDocking && layoutDocking.Version != WorkspaceDockingState.CurrentVersion ) == true )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedSavedLayout );
                }
            }
            catch ( JsonException )
            {
                project.LoadWarnings.Add( ErrorText.InvalidWorkspaceSettings );
            }
        }
        else if ( manifest.Workspace is { ValueKind: not JsonValueKind.Null } )
        {
            project.LoadWarnings.Add( ErrorText.InvalidWorkspaceSettings );
        }

        project.Workspace = WorkspaceState.Restore( saved, project.Before, project.After, project.PdfBytes is not null );
        if ( project.LoadWarnings.Count > 0 )
        {
            project.CompatibilitySourcePath = OutputFile.ResolveLinks( Path.GetFullPath( path ) );
            project.LoadWarnings.Add( ErrorText.CompatibilityCopyRequired );
        }
        foreach ( var entry in zip.Entries.Where( entry => !entry.FullName.EndsWith( '/' ) && !consumed.Contains( entry.FullName ) ) )
        {
            project._additionalEntries.Add( entry.FullName, ( await Read( entry.FullName ) )! );
        }

        return project;
        async Task<Book> LoadBook( string name, string binary, string assets )
        {
            var bytes = await Read( binary ) ?? throw new InvalidDataException( ErrorText.Format( ErrorText.MissingBook, name ) );
            if ( manifest.Version == 1 && !name.EndsWith( ".epub", StringComparison.OrdinalIgnoreCase ) &&
                await Read( assets + Book.NormalizePath( name ) ) is { } original )
            {
                try
                {
                    // Older writers re-encoded untouched HTML without updating its declaration.
                    if ( new System.Text.UTF8Encoding( false, true ).GetString( bytes ) == Book.Decode( original ) )
                    {
                        bytes = original;
                    }
                }
                catch ( Exception ex ) when ( ex is System.Text.DecoderFallbackException or ArgumentException )
                {
                }
            }
            return await Book.LoadBytesAsync( name, bytes );
        }
        async Task<byte[]?> Read( string name )
        {
            var entry = zip.GetEntry( name );
            if ( entry is null )
                return null;
            consumed.Add( name );
            await using var stream = entry.Open();
            using var memory = new MemoryStream();
            await stream.CopyToAsync( memory );
            return memory.ToArray();
        }
    }

    private sealed record ProjectManifest( int Version,
        string? BeforeName,
        string? AfterName,
        string? PdfName,
        int PdfPage,
        CompareOptions Options,
        ValidationProfile Profile,
        PageMapping Mapping,
        HashSet<string> Reviewed,
        JsonElement? Workspace = null,
        List<PdfReferenceRegion>? PdfRegions = null,
        List<PdfVerification>? PdfVerifications = null )
    {
        [ JsonExtensionData ]
        public Dictionary<string, JsonElement>? AdditionalSettings { get; set; }
    }
}
