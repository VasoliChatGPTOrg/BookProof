using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Startup;

/// <summary>Composition root and lifetime owner for one independent workspace.</summary>
internal sealed class StudioRuntime : IDisposable
{
    internal const string SettingsFileName = "appsettings.json";
    internal const string EmbeddedSettingsName = "BookProof.Configuration.appsettings.json";
    private readonly ServiceProvider _provider;
    private readonly IDisposable _configuration;

    internal StudioOptions Options { get; }
    internal ReviewAnalysis Analysis { get; }
    internal DocumentSearch Search { get; }
    internal PdfPageCache Pdf { get; }
    internal WorkspaceFiles Files { get; }
    internal IWorkspaceStorage Storage { get; }
    internal IStudioChoices Choices { get; }
    internal IStudioDialogs Dialogs { get; }
    internal IWorkspaceClipboard ClipboardService { get; }
    internal IExternalLinks ExternalLinks { get; }
    internal StudioAppearance Appearance { get; }
    internal InterfaceLanguageSetting UiLanguage { get; }
    internal ReadingPreferenceStore Reading { get; }
    internal RecentWorkspaceFiles RecentFiles { get; }
    internal NamedLayoutStore NamedLayouts { get; }
    internal CustomWorkspaceStore CustomWorkspaces { get; }
    internal PrintProfileStore PrintProfiles { get; }
    internal PaperFavorites PaperFavorites { get; }
    internal LocalReferenceLibrary LocalReferences { get; }
    internal ZoteroConnection Zotero { get; }
    internal ReferenceProviders ReferenceProviders { get; }
    internal PersonalProofingDictionary PersonalDictionary { get; }
    internal InstalledSpellingDictionaries SpellingDictionaries { get; }
    internal StudioContentCommandRegistry ContentCommands { get; }
    internal RecoveryLocation Recovery { get; }
    internal CommandFailurePolicy Failures { get; }
    internal DraftStyleOptimizer StyleOptimizer { get; }

    private StudioRuntime( ServiceProvider provider, IConfigurationRoot configuration )
    {
        _provider = provider;
        _configuration = ( IDisposable ) configuration;
        Options = provider.GetRequiredService<IOptions<StudioOptions>>().Value;
        Analysis = provider.GetRequiredService<ReviewAnalysis>();
        Search = provider.GetRequiredService<DocumentSearch>();
        Pdf = provider.GetRequiredService<PdfPageCache>();
        Files = provider.GetRequiredService<WorkspaceFiles>();
        Storage = provider.GetRequiredService<IWorkspaceStorage>();
        Choices = provider.GetRequiredService<IStudioChoices>();
        Dialogs = provider.GetRequiredService<IStudioDialogs>();
        ClipboardService = provider.GetRequiredService<IWorkspaceClipboard>();
        ExternalLinks = provider.GetRequiredService<IExternalLinks>();
        Appearance = provider.GetRequiredService<StudioAppearance>();
        Reading = provider.GetRequiredService<ReadingPreferenceStore>();
        RecentFiles = provider.GetRequiredService<RecentWorkspaceFiles>();
        NamedLayouts = provider.GetRequiredService<NamedLayoutStore>();
        CustomWorkspaces = provider.GetRequiredService<CustomWorkspaceStore>();
        PrintProfiles = provider.GetRequiredService<PrintProfileStore>();
        PaperFavorites = provider.GetRequiredService<PaperFavorites>();
        LocalReferences = provider.GetRequiredService<LocalReferenceLibrary>();
        Zotero = provider.GetRequiredService<ZoteroConnection>();
        ReferenceProviders = provider.GetRequiredService<ReferenceProviders>();
        PersonalDictionary = provider.GetRequiredService<PersonalProofingDictionary>();
        SpellingDictionaries = provider.GetRequiredService<InstalledSpellingDictionaries>();
        var commandDefinitions = StudioCommandCatalog.Definitions;
        StudioCommandCatalog.VerifyModulePlacements( commandDefinitions );
        ContentCommands = new( provider.GetServices<IStudioContentCommand>(), commandDefinitions );
        UiLanguage = provider.GetRequiredService<InterfaceLanguageSetting>();
        Recovery = provider.GetRequiredService<RecoveryLocation>();
        Failures = provider.GetRequiredService<CommandFailurePolicy>();
        StyleOptimizer = provider.GetRequiredService<DraftStyleOptimizer>();
        StartLoadingPreferences();
    }

    /// <summary>
    /// Starts reading the preferences the first window shows off the UI thread, so composing a workspace touches no
    /// preference file; a window that needs one before it arrives waits for that load.
    /// </summary>
    private void StartLoadingPreferences()
    {
        _ = UiLanguage.StartLoading();
        _ = Appearance.StartLoading();
        _ = Reading.StartLoading();
        _ = PersonalDictionary.StartLoading();
    }

    /// <summary>Composes one workspace; <paramref name="configure"/> runs after the defaults so a test can substitute a service.</summary>
    internal static StudioRuntime Create( ReviewAnalysis? analysis = null, string? configurationDirectory = null, Action<IServiceCollection>? configure = null )
    {
        using var defaults = typeof( StudioRuntime ).Assembly.GetManifestResourceStream( EmbeddedSettingsName )
            ?? throw new InvalidDataException( EmbeddedSettingsName );
        var configuration = new ConfigurationBuilder().AddJsonStream( defaults )
            .AddJsonFile( Path.Combine( configurationDirectory ?? AppContext.BaseDirectory, SettingsFileName ), optional: true, reloadOnChange: false ).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>( configuration );
        services.AddOptions<StudioOptions>().Bind( configuration.GetSection( StudioOptions.SectionName ) )
            .Validate( options => options.IsValid, UiText.InvalidConfiguration );
        services.AddSingleton( _ => analysis ?? new ReviewAnalysis() );
        services.AddSingleton<DocumentSearch>();
        services.AddSingleton<ICrashReports, LocalCrashReports>();
        services.AddSingleton<CommandFailurePolicy>();
        services.AddSingleton<DraftStyleOptimizer>();
        services.AddSingleton( provider => new PdfPageCache( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton( provider => new WorkspaceFiles( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton<IWorkspaceStorage, WorkspaceStorage>();
        services.AddSingleton<IStudioChoices, StudioChoices>();
        services.AddSingleton<IStudioDialogs, StudioDialogs>();
        services.AddSingleton<IWorkspaceClipboard, WorkspaceClipboard>();
        services.AddSingleton<IExternalLinks, ExternalLinks>();
        services.AddSingleton( _ => new StudioAppearance( StudioAppearance.DefaultSettingsPath ) );
        services.AddSingleton( _ => new InterfaceLanguageSetting( InterfaceLanguageSetting.DefaultSettingsPath ) );
        services.AddSingleton( provider => new ReadingPreferenceStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "reading.json" ) ) );
        services.AddSingleton( provider => new RecentWorkspaceFiles( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "recent-files.json" ) ) );
        services.AddSingleton( provider => new NamedLayoutStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "layouts.json" ) ) );
        services.AddSingleton( provider => new CustomWorkspaceStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "workspaces.json" ) ) );
        services.AddSingleton( provider => new PrintProfileStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, PrintProfileStore.SettingsFileName ) ) );
        services.AddSingleton( provider => new PaperFavorites( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, PaperFavorites.SettingsFileName ) ) );
        services.AddSingleton( provider => new LocalReferenceLibrary( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "references.json" ) ) );
        services.AddSingleton( provider => new ZoteroConnection( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, ZoteroConnection.SettingsFileName ),
            ZoteroConnection.LoopbackTransport ) );
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton( provider => new ZoteroWebConnection( provider.GetRequiredService<ICredentialStore>(),
            Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, ZoteroWebConnection.SettingsFileName ), ZoteroWebConnection.WebTransport ) );
        services.AddSingleton<ReferenceProviders>();
        services.AddSingleton( provider => new PersonalProofingDictionary( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "proofing-dictionary.json" ) ) );
        services.AddSingleton<InstalledSpellingDictionaries>();
        services.AddSingleton( _ => new RecoveryLocation( RecoveryLocation.DefaultRoot ) );
        ServiceProvider? provider = null;
        try
        {
            provider = ModuleComposition.Build( services, FullStudioModules.Modules, configure );
            return new( provider, configuration );
        }
        catch ( Exception startupFailure )
        {
            try
            {
                DisposeResources( provider, ( IDisposable ) configuration );
            }
            catch ( Exception disposalFailure )
            {
                throw new AggregateException( startupFailure, disposalFailure );
            }
            throw;
        }
    }

    public void Dispose() => DisposeResources( _provider, _configuration );

    private static void DisposeResources( ServiceProvider? provider, IDisposable configuration )
    {
        try
        {
            provider?.Dispose();
        }
        finally
        {
            configuration.Dispose();
        }
    }
}
