using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.References;

internal static partial class ZoteroUiText
{
    internal static ResourceManager Resources { get; } = new( typeof( ZoteroUiText ) );

    /// <summary>What a state of the web API means to the reader; <paramref name="account"/> names a connected key's owner.</summary>
    internal static string DescribeWebStatus( ReferenceProviderStatus status, string? account = null ) => status switch
    {
        ReferenceProviderStatus.Connected => UiText.Format( ZoteroWebStatusConnected, account ?? "" ),
        ReferenceProviderStatus.Unauthorized => ZoteroWebStatusRefused,
        ReferenceProviderStatus.Throttled => ZoteroWebStatusThrottled,
        ReferenceProviderStatus.NotRunning => ZoteroWebStatusUnreachable,
        _ => ZoteroWebStatusInvalid
    };

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
