using Vipl.BookProof.Ribbon.Localization;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Ribbon;

public sealed record CustomWorkspaceDocument( string Format, int Version, CustomWorkspace Workspace );

/// <summary>A workspace read from a file: the valid definition, the commands it places that are unknown here, and whether an older file was migrated.</summary>
public sealed record CustomWorkspaceImport( CustomWorkspace Workspace, ImmutableArray<string> Unresolved, bool Migrated );

/// <summary>
/// Writes and reads portable workspace files. A file names its format and version, so a reader refuses a newer or foreign
/// file instead of guessing, and a saved layout from before workspace files is migrated into a workspace over the
/// built-in one it arranged.
/// </summary>
public static partial class CustomWorkspaceFile
{
    public const string FormatName = "bookproof-workspace";
    private const int CurrentVersion = 1;
    public const string FileExtension = ".bpworkspace";

    /// <summary>The largest file read; a definition is a few kilobytes, so anything larger is not one.</summary>
    public const int MaximumCharacters = 256 * 1024;

    public static string Serialize( CustomWorkspace workspace ) =>
        JsonSerializer.Serialize( new CustomWorkspaceDocument( FormatName, CurrentVersion, CustomWorkspaces.Validate( workspace, _ => true ).Workspace ), WorkspaceFileJson.Default.CustomWorkspaceDocument );

    /// <summary>Reads a workspace file as a whole: any malformed, oversized, foreign or contradictory file is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable workspace definition.</exception>
    public static CustomWorkspaceImport Parse( string json, Func<string, bool> knownCommand )
    {
        if ( json.Length > MaximumCharacters )
        {
            throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.TheWorkspaceFileIsTooLarge, MaximumCharacters ) );
        }

        try
        {
            using var parsed = JsonDocument.Parse( json );
            var root = parsed.RootElement;
            if ( root.ValueKind != JsonValueKind.Object )
            {
                throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead );
            }

            if ( !Has( root, nameof( CustomWorkspaceDocument.Format ) ) )
                return Migrated( root, knownCommand );
            var document = root.Deserialize( WorkspaceFileJson.Default.CustomWorkspaceDocument );
            if ( document is null || document.Format != FormatName )
            {
                throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead );
            }

            if ( document.Version != CurrentVersion )
            {
                throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.UnsupportedWorkspaceVersion, document.Version ) );
            }

            var check = CustomWorkspaces.Validate( document.Workspace, knownCommand );
            return new( check.Workspace, check.Unresolved, false );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead, error );
        }
    }

    public static Task WriteAsync( CustomWorkspace workspace, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( workspace ), protectedPaths,
            RibbonContractsErrors.ChooseWorkspaceDestination, RibbonContractsErrors.TheWorkspaceFileMustUseADifferentPath, ct );

    private static bool Has( JsonElement element, string property ) =>
        element.EnumerateObject().Any( member => string.Equals( member.Name, property, StringComparison.OrdinalIgnoreCase ) );

    /// <summary>
    /// A saved layout written before workspace files had a format: its name, kind and arrangement become a workspace over
    /// the built-in workspace of that kind, showing that workspace's own tabs.
    /// </summary>
    private static CustomWorkspaceImport Migrated( JsonElement root, Func<string, bool> knownCommand )
    {
        var layout = root.Deserialize( WorkspaceFileJson.Default.NamedWorkspaceLayout );
        if ( layout is null || !Has( root, nameof( NamedWorkspaceLayout.Kind ) ) || !Enum.IsDefined( layout.Kind ) )
        {
            throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead );
        }

        var descriptor = WorkspaceCatalog.LegacyLayout( layout.Kind == WorkspaceLayoutKind.Edit ? WorkMode.Edit : WorkMode.Compare );
        var check = CustomWorkspaces.Validate( new( CustomWorkspaces.NewId(),
            layout.Name,
            descriptor.Kind,
            descriptor.Tabs,
            descriptor.Optional,
            descriptor.First.ToString(),
            [],
            descriptor.Arrangement,
            layout.Kind,
            layout.Preset ),
            knownCommand );
        return new( check.Workspace, check.Unresolved, true );
    }

    [ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UseStringEnumConverter = true ) ]
    [ JsonSerializable( typeof( CustomWorkspaceDocument ) ) ]
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    private sealed partial class WorkspaceFileJson : JsonSerializerContext;
}
