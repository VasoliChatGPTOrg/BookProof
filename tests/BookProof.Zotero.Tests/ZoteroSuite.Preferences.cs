using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #659, #384 and #603: an upgrade must preserve both opt-ins, the default offline state and the key-free web preference.
    [ Fact( DisplayName = "Device and session choices keep their numeric format and separate file names" ) ]
    public void StoredChoices()
    {
        Assert.Equal( ZoteroPreferenceJson.DesktopSettingsFile, "zotero.json" );
        Assert.Equal( ZoteroPreferenceJson.WebSettingsFile, "zotero-web.json" );
        var format = ZoteroPreferenceJson.Default;
        VerifyChoice( format.ZoteroLink, ZoteroLink.Disconnected, ZoteroLink.Connected );
        VerifyChoice( format.ZoteroWebKeyStorage, ZoteroWebKeyStorage.Session, ZoteroWebKeyStorage.Device );
    }

    private static void VerifyChoice<T>( JsonTypeInfo<T> format, T fallback, T enabled )
        where T : struct, Enum
    {
        Assert.True( EqualityComparer<T>.Default.Equals( default, fallback ) );
        Assert.Equal( "0", JsonSerializer.Serialize( fallback, format ) );
        Assert.Equal( "1", JsonSerializer.Serialize( enabled, format ) );
        Assert.True( EqualityComparer<T>.Default.Equals( JsonSerializer.Deserialize( "0", format ), fallback ) );
        Assert.True( EqualityComparer<T>.Default.Equals( JsonSerializer.Deserialize( "1", format ), enabled ) );
        Assert.False( Enum.IsDefined( JsonSerializer.Deserialize( "2", format ) ) );
    }
}
