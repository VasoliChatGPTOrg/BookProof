using System.Text.Json.Serialization;

namespace Vipl.BookProof.App.References;

/// <summary>Whether the reader chose to read references from Zotero Desktop on this computer.</summary>
internal enum ZoteroLink
{
    Disconnected, Connected
}

/// <summary>Where the reader chose to keep the web API key: for the session only, or on this device until disconnecting.</summary>
internal enum ZoteroWebKeyStorage
{
    Session, Device
}

[ JsonSerializable( typeof( ZoteroLink ) ) ]
[ JsonSerializable( typeof( ZoteroWebKeyStorage ) ) ]
internal sealed partial class ZoteroPreferenceJson : JsonSerializerContext;
