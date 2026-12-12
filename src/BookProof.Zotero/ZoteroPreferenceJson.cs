using System.Text.Json.Serialization;

namespace Vipl.BookProof.Zotero;

/// <summary>Whether the reader chose to read references from Zotero Desktop on this computer.</summary>
public enum ZoteroLink
{
    Disconnected = 0, Connected = 1
}

/// <summary>Where the reader chose to keep the web API key: for the session only, or on this device until disconnecting.</summary>
public enum ZoteroWebKeyStorage
{
    Session = 0, Device = 1
}

/// <summary>The existing preference files store numeric choices. Credential contents stay in the platform store.</summary>
[ JsonSerializable( typeof( ZoteroLink ) ) ]
[ JsonSerializable( typeof( ZoteroWebKeyStorage ) ) ]
public sealed partial class ZoteroPreferenceJson : JsonSerializerContext
{
    public const string DesktopSettingsFile = "zotero.json";
    public const string WebSettingsFile = "zotero-web.json";
}
