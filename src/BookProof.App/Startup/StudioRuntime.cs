using BookProof.App.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BookProof.App.Startup;

/// <summary>Composition root and lifetime owner for one independent workspace.</summary>
internal sealed class StudioRuntime : IDisposable
{
    internal const string SettingsFileName = "appsettings.json";
    private const string EmbeddedSettingsName = "BookProof.Configuration.appsettings.json";
    private readonly ServiceProvider _provider;
    private readonly IDisposable _configuration;

    internal StudioOptions Options { get; }
    internal ReviewAnalysis Analysis { get; }
    internal DocumentSearch Search { get; }
    internal PdfPageCache Pdf { get; }
    internal WorkspaceFiles Files { get; }

    private StudioRuntime( ServiceProvider provider, IConfigurationRoot configuration )
    {
        _provider = provider;
        _configuration = ( IDisposable ) configuration;
        Options = provider.GetRequiredService<IOptions<StudioOptions>>().Value;
        Analysis = provider.GetRequiredService<ReviewAnalysis>();
        Search = provider.GetRequiredService<DocumentSearch>();
        Pdf = provider.GetRequiredService<PdfPageCache>();
        Files = provider.GetRequiredService<WorkspaceFiles>();
    }

    internal static StudioRuntime Create( ReviewAnalysis? analysis = null, string? configurationDirectory = null )
    {
        using var defaults = typeof( StudioRuntime ).Assembly.GetManifestResourceStream( EmbeddedSettingsName )
            ?? throw new InvalidDataException( EmbeddedSettingsName );
        var configuration = new ConfigurationBuilder().AddJsonStream( defaults )
            .AddJsonFile( Path.Combine( configurationDirectory ?? AppContext.BaseDirectory, SettingsFileName ), optional: true, reloadOnChange: false ).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>( configuration );
        services.AddOptions<StudioOptions>().Bind( configuration.GetSection( StudioOptions.SectionName ) )
            .Validate( options => options.IsValid, UiText.InvalidConfiguration );
        if ( analysis is null )
        {
            services.AddSingleton<ReviewAnalysis>();
        }
        else
        {
            services.AddSingleton( analysis );
        }
        services.AddSingleton( _ => new DocumentSearch() );
        services.AddSingleton( provider => new PdfPageCache( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton( provider => new WorkspaceFiles( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        ServiceProvider? provider = null;
        try
        {
            provider = services.BuildServiceProvider( new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            } );
            return new( provider, configuration );
        }
        catch
        {
            provider?.Dispose();
            ( ( IDisposable ) configuration ).Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _provider.Dispose();
        _configuration.Dispose();
    }
}
