using System.Text.Json;

namespace Vipl.BookProof.Projects;

/// <summary>The owning module interprets the payload and migrates older versions explicitly.</summary>
public sealed record ProjectModuleSection( int Version, JsonElement Data );

public sealed partial class ReviewProject
{
    /// <summary>
    /// A missing section without attachments is readable and returns null. An unfamiliar envelope or newer version is read-only.
    /// Leaving the section untouched preserves it even when the module is absent from this edition.
    /// </summary>
    public bool TryReadModule( string moduleId, int supportedVersion, out ProjectModuleSection? section )
    {
        section = null;
        if ( !ValidModuleName( moduleId ) || supportedVersion < 1 )
            return false;
        var key = ModuleKey( moduleId );
        if ( _additionalSettings is null || !_additionalSettings.TryGetValue( key, out var saved ) )
        {
            // Without a version the owner cannot safely interpret or replace existing files.
            var directory = ModuleAttachment( moduleId, string.Empty );
            return _additionalSettings?.Keys.Contains( key, StringComparer.OrdinalIgnoreCase ) != true &&
                   !_additionalEntries.Keys.Any( path => path.StartsWith( directory, StringComparison.OrdinalIgnoreCase ) );
        }
        if ( saved.ValueKind != JsonValueKind.Object || saved.GetPropertyCount() != 2 ||
             !saved.TryGetProperty( nameof( ProjectModuleSection.Version ), out var number ) ||
             number.ValueKind != JsonValueKind.Number || !number.TryGetInt32( out var version ) ||
             version < 1 || version > supportedVersion ||
             !saved.TryGetProperty( nameof( ProjectModuleSection.Data ), out var data ) )
            return false;

        section = new ProjectModuleSection( version, data );
        return true;
    }

    /// <summary>
    /// Supply zero for a new section or the version read before migration. Only supplied attachments change.
    /// Validate the entire update before replacing any data, including when an older reader tries to save.
    /// </summary>
    public bool TryWriteModule( string moduleId, int expectedVersion, ProjectModuleSection section,
        ImmutableDictionary<string, ImmutableArray<byte>>? attachments = null )
    {
        ArgumentNullException.ThrowIfNull( section );
        if ( !TryReadModule( moduleId, section.Version, out var current ) ||
             ( current?.Version ?? 0 ) != expectedVersion || section.Data.ValueKind == JsonValueKind.Undefined )
            return false;
        if ( attachments is not null && attachments.Any( item => !ValidModuleName( item.Key ) || item.Value.IsDefault ) )
            return false;

        var saved = JsonSerializer.SerializeToElement( section, ProjectJson.Default.ProjectModuleSection );
        _additionalSettings ??= new Dictionary<string, JsonElement>( StringComparer.Ordinal );
        _additionalSettings[ ModuleKey( moduleId ) ] = saved;
        if ( attachments is null )
            return true;
        foreach ( var ( name, content ) in attachments )
        {
            _additionalEntries[ ModuleAttachment( moduleId, name ) ] = content;
        }

        return true;
    }

    public ImmutableArray<byte> ReadModuleAttachment( string moduleId, string name ) =>
        ValidModuleName( moduleId ) && ValidModuleName( name )
            ? _additionalEntries.GetValueOrDefault( ModuleAttachment( moduleId, name ) )
            : default;

    private static string ModuleKey( string moduleId ) => $"module.{moduleId}";

    private static string ModuleAttachment( string moduleId, string name ) => $"modules/{moduleId}/{name}";

    private static bool ValidModuleName( string name ) =>
        !string.IsNullOrEmpty( name ) && char.IsAsciiLetterOrDigit( name[ 0 ] ) &&
        name.All( character => char.IsAsciiLetterOrDigit( character ) || character is '-' or '_' or '.' );
}
