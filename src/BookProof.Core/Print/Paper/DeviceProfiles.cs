using System.Collections.Frozen;
using System.Text.Json;

namespace Vipl.BookProof.Core;

/// <summary>A device screen: its resolution and, unless the device has no fixed screen, its size in pixels.</summary>
public sealed record DeviceScreen( decimal PixelsPerInch, int? WidthPixels, int? HeightPixels )
{
    /// <summary>The physical size of a fixed screen in whole micrometers, or null for a device without one.</summary>
    public ( long WidthMicrometers, long HeightMicrometers )? PhysicalSize => WidthPixels is { } width && HeightPixels is { } height
        ? ( Micrometers( width ), Micrometers( height ) )
        : null;

    private long Micrometers( int pixels ) => ( long ) Math.Round( pixels * PaperUnits.MicrometersPerInch / PixelsPerInch, MidpointRounding.AwayFromZero );
}

/// <summary>
/// A reading device a conversion can be aimed at or read from. It describes a screen in pixels, never a paper format:
/// it gives a page size only when a profile explicitly asks for a device-sized document.
/// </summary>
public sealed record DeviceProfile( string Id, string Name, DeviceScreen? Input, DeviceScreen? Output );

/// <summary>The bundled device profiles: the embedded, versioned <c>DeviceProfiles.json</c> with the source it was checked against.</summary>
public static class DeviceProfileCatalog
{
    /// <summary>The setting that names the device a book is read from; every other device setting names the device it is written for.</summary>
    public const string InputSettingKey = "inputProfile";

    private const string TableResource = "BookProof.DeviceProfiles.json";

    public static int Version { get; private set; }

    /// <summary>Where the screen sizes and resolutions were checked.</summary>
    public static string Source { get; private set; } = "";

    public static ImmutableArray<DeviceProfile> All { get; } = Load();

    private static readonly FrozenDictionary<string, DeviceProfile> ById = All.ToFrozenDictionary( profile => profile.Id, StringComparer.Ordinal );

    public static IEnumerable<DeviceProfile> Inputs => All.Where( profile => profile.Input is not null );

    public static IEnumerable<DeviceProfile> Outputs => All.Where( profile => profile.Output is not null );

    public static DeviceProfile? Find( string id ) => ById.GetValueOrDefault( id );

    private static ImmutableArray<DeviceProfile> Load() => EmbeddedTable.Read( TableResource,
        root =>
    {
        Version = root.GetProperty( "version" ).GetInt32();
        Source = root.GetProperty( "source" ).GetString()!;
        return root.GetProperty( "profiles" ).EnumerateArray().Select( Profile ).ToImmutableArray();
    } );

    private static DeviceProfile Profile( JsonElement row ) => new( row.GetProperty( "id" ).GetString()!, row.GetProperty( "name" ).GetString()!, Screen( row, "input" ), Screen( row, "output" ) );

    private static DeviceScreen? Screen( JsonElement row, string role ) => row.TryGetProperty( role, out var screen )
        ? new( screen.GetProperty( "dpi" ).GetDecimal(), Pixels( screen, "width" ), Pixels( screen, "height" ) )
        : null;

    private static int? Pixels( JsonElement screen, string edge ) => screen.TryGetProperty( edge, out var pixels ) ? pixels.GetInt32() : null;
}
