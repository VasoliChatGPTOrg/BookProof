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
    private readonly Dictionary<string, byte[ ]> _additionalEntries = new( StringComparer.Ordinal );
    public string? CompatibilitySourcePath
    {
        get; private set;
    }
    public bool RequiresCompatibilityCopy=>CompatibilitySourcePath != null;

    public string ValidateSaveDestination( string path )
    {
        var full = Path.GetFullPath( path );
        if ( CompatibilitySourcePath != null )
        {
            OutputFile.ProtectInputs( full, [ CompatibilitySourcePath ],
            "Workspace settings could not be fully restored. Save a compatibility copy with a different filename; the original project must remain unchanged." );
        }

        return full;
    }
    public Book? Before
    {
        get; set;
    }
    public Book? After
    {
        get; set;
    }
    public byte[ ]? PdfBytes
    {
        get; set;
    }
    public List<PdfVerification> PdfVerifications
    {
        get; set;
    } = [ ];
    public List<PdfReferenceRegion> PdfRegions
    {
        get; set;
    } = [ ];
    public string? PdfName
    {
        get; set;
    }
    public int PdfPage
    {
        get; set;
    } = 1;
    public PageMapping PageMapping
    {
        get; set;
    } = new( );
    public CompareOptions Options
    {
        get; set;
    } = new( );
    public ValidationProfile Profile
    {
        get; set;
    } = new( );
    public HashSet<string> Reviewed
    {
        get; set;
    } = [ ];
    public WorkspaceState Workspace
    {
        get; set;
    } = new( );
    public List<string> LoadWarnings
    {
        get;
    } = [ ];

    public async Task SaveAsync( string path )
    {
        path = ValidateSaveDestination( path );
        await OutputFile.WriteAsync( path,
async output=>
        {
            using var zip = new ZipArchive( output, ZipArchiveMode.Create, leaveOpen:true );
            var workspace = WorkspaceState.Restore( Workspace, Before, After, PdfBytes != null );
            var written = new HashSet<string>( StringComparer.Ordinal );
            var manifest = new ProjectManifest( CurrentVersion, Before?.Name, After?.Name, PdfName, PdfPage, Options, Profile, PageMapping, Reviewed, JsonSerializer.SerializeToElement( workspace, ValidationProfile.JsonOptions ), PdfRegions, PdfVerifications )
            {
                AdditionalSettings = _additionalSettings
            };
            await Write( "project.json", JsonSerializer.SerializeToUtf8Bytes( manifest, ValidationProfile.JsonOptions ) );
            if ( Before != null )
            {
                await Write( "before.bin", await Before.ExportBytesAsync( ) );
            }

            if ( After != null )
            {
                await Write( "after.bin", await After.ExportBytesAsync( ) );
            }

            if ( Before is { IsEpub:false } )
            {
                foreach ( var ( name, data ) in Before.Resources.Where( r=>r.Key != Before.Documents[ 0 ].Path ) )
                {
                    await Write( "before-assets/" + name, data );
                }
            }

            if ( After is { IsEpub:false } )
            {
                foreach ( var ( name, data ) in After.Resources.Where( r=>r.Key != After.Documents[ 0 ].Path ) )
                {
                    await Write( "after-assets/" + name, data );
                }
            }

            if ( PdfBytes != null )
            {
                await Write( "source.pdf", PdfBytes );
            }

            foreach ( var ( name, data ) in _additionalEntries )
            {
                await Write( name, data );
            }

            async Task Write( string name, byte[ ] data )
            {
                if ( ! written.Add( name ) )
                {
                    throw new InvalidDataException( "A retained project attachment conflicts with a current entry: " + name );
                }

                var entry = zip.CreateEntry( name, name == "project.json" ? CompressionLevel.Optimal:CompressionLevel.NoCompression );
                await using var stream = entry.Open( );
                await stream.WriteAsync( data );
            }
        },
( )=>ValidateSaveDestination( path ) );
    }

    public static async Task<ReviewProject> LoadAsync( string path )
    {
        using var zip = ZipFile.OpenRead( path );
        if ( zip.Entries.Sum( x=>x.Length ) > 1536L * 1024 * 1024 )
        {
            throw new InvalidDataException( "Project exceeds the decompressed size limit." );
        }

        var consumed = new HashSet<string>( StringComparer.Ordinal );
        var names = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var entry in zip.Entries )
        {
            if ( ! names.Add( entry.FullName ) )
            {
                throw new InvalidDataException( "Project contains a duplicate archive entry: " + entry.FullName );
            }

            if ( Book.NormalizePath( entry.FullName ) != entry.FullName.TrimEnd( '/' ) )
            {
                throw new InvalidDataException( "Project contains a noncanonical archive path: " + entry.FullName );
            }
        }
        var json = await Read( "project.json" ) ?? throw new InvalidDataException( "Not a BookProof project." );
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
                throw new InvalidDataException( "The project manifest must be a JSON object." );
            }

            var members = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            JsonElement version = default;
            foreach ( var member in root.EnumerateObject( ) )
            {
                if ( ! members.Add( member.Name ) )
                {
                    throw new InvalidDataException( "Project manifest contains a duplicate field: " + member.Name );
                }

                if ( member.Name.Equals( "Version", StringComparison.OrdinalIgnoreCase ) )
                {
                    version = member.Value;
                }
            }
            if ( version.ValueKind != JsonValueKind.Number || ! version.TryGetInt32( out var number ) )
            {
                throw new InvalidDataException( "Project version is missing or invalid. BookProof supports project versions 1 and 2." );
            }

            if ( number is not ( 1 or CurrentVersion ) )
            {
                throw new InvalidDataException( $"Project version {number} is unsupported. This BookProof supports versions 1 and 2. Open it with a compatible BookProof version; the file and current workspace are unchanged." );
            }

            manifest = JsonSerializer.Deserialize<ProjectManifest>( json, ProjectReadOptions ) ?? throw new InvalidDataException( "Invalid project manifest." );
        }
        catch ( JsonException ex )
        {
            throw new InvalidDataException( "Project manifest is incompatible or malformed at " + ( ex.Path ?? "$" ) + ". The project has not been opened or changed.", ex );
        }
        if ( manifest.Options == null || manifest.Profile == null || manifest.Mapping?.Anchors == null || manifest.Reviewed == null || manifest.Reviewed.Any( item=>item == null ) )
        {
            throw new InvalidDataException( "Project review state is missing or invalid (Options, Profile, Mapping or Reviewed). The project has not been opened or changed." );
        }

        if ( ! Enum.IsDefined( manifest.Options.Scope ) )
        {
            throw new InvalidDataException( "Project comparison scope is unsupported. The project has not been opened or changed." );
        }

        if ( manifest.Mapping.Anchors.Any( anchor=>anchor == null ) )
        {
            throw new InvalidDataException( "Project page mapping contains a null calibration anchor. The project has not been opened or changed." );
        }

        try
        {
            manifest.Profile.ValidateConfiguration( );
        }
        catch ( InvalidDataException ex )
        {
            throw new InvalidDataException( "Project validation profile is invalid: " + ex.Message + " The project has not been opened or changed.", ex );
        }
        var project = new ReviewProject
        {
            Options = manifest.Options,
            Profile = manifest.Profile,
            PdfVerifications = manifest.PdfVerifications?.Where( v=>v != null ).ToList( ) ?? [ ],
            PdfRegions = manifest.PdfRegions?.Where( r=>r != null ).ToList( ) ?? [ ],
            PageMapping = manifest.Mapping,
            Reviewed = manifest.Reviewed,
            PdfName = manifest.PdfName,
            PdfPage = manifest.PdfPage
        };
        project._additionalSettings = manifest.AdditionalSettings;
        if ( manifest.BeforeName != null )
        {
            project.Before = await LoadBook( manifest.BeforeName, "before.bin", "before-assets/" );
        }

        if ( manifest.AfterName != null )
        {
            project.After = await LoadBook( manifest.AfterName, "after.bin", "after-assets/" );
        }

        foreach ( var ( prefix, book ) in new[ ]
        {
            ( "before-assets/", project.Before ),
            ( "after-assets/", project.After )
        } )
        {
            if ( book is { IsEpub:false } )
            {
                foreach ( var entry in zip.Entries.Where( x=>x.FullName.StartsWith( prefix ) && ! x.FullName.EndsWith( '/' ) ) )
                {
                    var resource = Book.NormalizePath( entry.FullName[ prefix.Length .. ] );
                    if ( resource != book.Documents[ 0 ].Path )
                    {
                        book.Resources[ resource ] = ( await Read( entry.FullName ) ) !;
                    }
                }
                await book.AttachStylesAsync( );
            }
        }

        project.PdfBytes = await Read( "source.pdf" );
        WorkspaceState? saved = null;
        if ( manifest.Workspace is { ValueKind:JsonValueKind.Object } settings )
        {
            try
            {
                saved = settings.Deserialize<WorkspaceState>( ProjectReadOptions );
                if ( saved?.Version != WorkspaceState.CurrentVersion )
                {
                    project.LoadWarnings.Add( "Unsupported workspace settings version; default views were restored." );
                }
                else if ( saved.Docking is { } docking && ( docking.Version != WorkspaceDockingState.CurrentVersion || docking.Panes?.Any( pane=>! WorkspaceDockingState.KnownPane( pane.Key ) ) == true ) )
                {
                    project.LoadWarnings.Add( "Unsupported docking settings; safe tool defaults were restored. Save a compatibility copy." );
                }
                else if ( saved.LayoutPresets?.Any( item=>! Enum.IsDefined( item.Key ) || item.Value == null || item.Value.Version != WorkspaceLayoutPreset.CurrentVersion || item.Value.Docking is { } layoutDocking && layoutDocking.Version != WorkspaceDockingState.CurrentVersion ) == true )
                {
                    project.LoadWarnings.Add( "Unsupported saved workspace layout; safe defaults were restored for that layout." );
                }
            }
            catch ( JsonException )
            {
                project.LoadWarnings.Add( "Invalid workspace settings; default views were restored." );
            }
        }
        else if ( manifest.Workspace is { ValueKind:not JsonValueKind.Null } )
        {
            project.LoadWarnings.Add( "Invalid workspace settings; default views were restored." );
        }

        project.Workspace = WorkspaceState.Restore( saved, project.Before, project.After, project.PdfBytes != null );
        if ( project.LoadWarnings.Count > 0 )
        {
            project.CompatibilitySourcePath = OutputFile.ResolveLinks( Path.GetFullPath( path ) );
            project.LoadWarnings.Add( "Save a compatibility copy with a different filename. The original project is protected from overwrite." );
        }
        foreach ( var entry in zip.Entries.Where( entry=>! entry.FullName.EndsWith( '/' ) && ! consumed.Contains( entry.FullName ) ) )
        {
            project._additionalEntries.Add( entry.FullName, ( await Read( entry.FullName ) ) ! );
        }

        return project;
        async Task<Book> LoadBook( string name, string binary, string assets )
        {
            var bytes = await Read( binary ) ?? throw new InvalidDataException( "Missing book: " + name );
            if ( manifest.Version == 1 && ! name.EndsWith( ".epub", StringComparison.OrdinalIgnoreCase ) &&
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
        async Task<byte[ ]?> Read( string name )
        {
            var entry = zip.GetEntry( name );
            if ( entry == null )
                return null;
            consumed.Add( name );
            await using var stream = entry.Open( );
            using var memory = new MemoryStream( );
            await stream.CopyToAsync( memory );
            return memory.ToArray( );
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
        public Dictionary<string, JsonElement>? AdditionalSettings
        {
            get; set;
        }
    }
}
