using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #659, #384 and #603: an upgrade must preserve both opt-ins, the default offline state and the key-free web preference.
    private static Task StoredChoices()
    {
        Check( ZoteroPreferenceJson.DesktopSettingsFile == "zotero.json" );
        Check( ZoteroPreferenceJson.WebSettingsFile == "zotero-web.json" );
        var format = ZoteroPreferenceJson.Default;
        VerifyChoice( format.ZoteroLink, ZoteroLink.Disconnected, ZoteroLink.Connected );
        VerifyChoice( format.ZoteroWebKeyStorage, ZoteroWebKeyStorage.Session, ZoteroWebKeyStorage.Device );
        return Task.CompletedTask;
    }

    private static void VerifyChoice<T>( JsonTypeInfo<T> format, T fallback, T enabled ) where T : struct, Enum
    {
        Check( EqualityComparer<T>.Default.Equals( default, fallback ) );
        Check( JsonSerializer.Serialize( fallback, format ) == "0" );
        Check( JsonSerializer.Serialize( enabled, format ) == "1" );
        Check( EqualityComparer<T>.Default.Equals( JsonSerializer.Deserialize( "0", format ), fallback ) );
        Check( EqualityComparer<T>.Default.Equals( JsonSerializer.Deserialize( "1", format ), enabled ) );
        Check( !Enum.IsDefined( JsonSerializer.Deserialize( "2", format ) ) );
    }
}
