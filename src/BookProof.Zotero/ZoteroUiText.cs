using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Zotero;

public static partial class ZoteroUiText
{
    public static ResourceManager Resources { get; } = new( typeof( ZoteroUiText ) );

    /// <summary>What a state of the web API means to the reader; <paramref name="account"/> names a connected key's owner.</summary>
    public static string DescribeWebStatus( ReferenceProviderStatus status, string? account = null ) => status switch
    {
        ReferenceProviderStatus.Connected => string.Format( CultureInfo.CurrentCulture, ZoteroWebStatusConnected, account ?? "" ),
        ReferenceProviderStatus.Unauthorized => ZoteroWebStatusRefused,
        ReferenceProviderStatus.Throttled => ZoteroWebStatusThrottled,
        ReferenceProviderStatus.NotRunning => ZoteroWebStatusUnreachable,
        _ => ZoteroWebStatusInvalid
    };

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
