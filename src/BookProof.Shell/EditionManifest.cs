using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell;

/// <summary>
/// The product compiled for one target. Package versions are exact NuGet ranges in a locked build and empty for source
/// references. The product also identifies the settings directory so switching editions never rewrites another profile.
/// </summary>
public sealed record EditionManifest( string Product, string Version, string TargetFramework, string RuntimeIdentifier,
    WorkspaceKind? StartWorkspace, ImmutableArray<( string Id, string Version )> Packages )
{
    public string SettingsPath( string directory ) => Path.Combine( directory, Product, "appearance.json" );

    /// <summary>Uses the same edition root for the theme and all feature preferences.</summary>
    public void RegisterPreferences( IServiceCollection services, string directory )
    {
        services.AddSingleton( _ => new StudioAppearance( SettingsPath( directory ) ) );
        services.AddSingleton<IWorkspacePreferences>( provider => provider.GetRequiredService<StudioAppearance>() );
    }
}
