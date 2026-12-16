using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Startup;

/// <summary>Composition root and lifetime owner for one independent workspace.</summary>
internal sealed class StudioRuntime : IDisposable
{
    internal const string SettingsFileName = "appsettings.json";
    internal const string EmbeddedSettingsName = "BookProof.Configuration.appsettings.json";
    private readonly WorkspaceLifetime _lifetime;
    private readonly IServiceScopeFactory _scopeFactory;

    internal ToolPanelLayout Panels { get; }
    internal StatusContributions StatusItems { get; }
    internal ApplicationMenuLayout ApplicationMenu { get; }
    internal RibbonContributions Ribbons { get; }
    internal StudioWorkspaces Workspaces { get; }
    internal StudioOptions Options { get; }
    internal ReviewAnalysis Analysis { get; }
    internal FindingsRegistry Findings { get; }
    internal DocumentSearch Search { get; }
    internal PlaceSearchProviders PlaceSearch { get; }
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

    /// <summary>The person's transform rules for projects that have none of their own (#585).</summary>
    internal RuleLibraryStore RuleLibrary { get; }
    internal PaperFavorites PaperFavorites { get; }
#if BOOKPROOF_REFERENCES
    internal LocalReferenceLibrary LocalReferences { get; }
    internal IReferenceDialogs ReferenceDialogs { get; }
#endif
#if BOOKPROOF_ZOTERO
    internal IZoteroDialogs ZoteroDialogs { get; }
    internal ReferenceProviders ReferenceProviders { get; }
#endif
    internal PersonalProofingDictionary PersonalDictionary { get; }
    internal InstalledSpellingDictionaries SpellingDictionaries { get; }
    internal ContentCommandRegistry<IStudioContentCommand> ContentCommands { get; }
    internal RecoveryLocation Recovery { get; }
    internal CommandFailurePolicy Failures { get; }

    internal SessionScope<EditingSession> OpenSession( EditingSession session ) => new( _scopeFactory, session );

    private StudioRuntime( ServiceProvider provider, WorkspaceLifetime lifetime )
    {
        _lifetime = lifetime;
        _scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        Panels = provider.GetRequiredService<ToolPanelLayout>();
        StatusItems = provider.GetRequiredService<StatusContributions>();
        ApplicationMenu = provider.GetRequiredService<ApplicationMenuLayout>();
        Ribbons = provider.GetRequiredService<RibbonContributions>();
        Workspaces = new( provider.GetServices<WorkspaceDescriptor>() );
        Options = provider.GetRequiredService<IOptions<StudioOptions>>().Value;
        Analysis = provider.GetRequiredService<ReviewAnalysis>();
        Findings = provider.GetRequiredService<FindingsRegistry>();
        Search = provider.GetRequiredService<DocumentSearch>();
        PlaceSearch = provider.GetRequiredService<PlaceSearchProviders>();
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
        RuleLibrary = provider.GetRequiredService<RuleLibraryStore>();
        PaperFavorites = provider.GetRequiredService<PaperFavorites>();
#if BOOKPROOF_REFERENCES
        LocalReferences = provider.GetRequiredService<LocalReferenceLibrary>();
        ReferenceDialogs = provider.GetRequiredService<IReferenceDialogs>();
#endif
#if BOOKPROOF_ZOTERO
        ZoteroDialogs = provider.GetRequiredService<IZoteroDialogs>();
        ReferenceProviders = provider.GetRequiredService<ReferenceProviders>();
#endif
        PersonalDictionary = provider.GetRequiredService<PersonalProofingDictionary>();
        SpellingDictionaries = provider.GetRequiredService<InstalledSpellingDictionaries>();
        var commandDefinitions = StudioCommandCatalog.Definitions;
        StudioCommandCatalog.VerifyModuleCatalog( commandDefinitions );
        ContentCommands = new( provider.GetServices<IStudioContentCommand>(), commandDefinitions );
        UiLanguage = provider.GetRequiredService<InterfaceLanguageSetting>();
        Recovery = provider.GetRequiredService<RecoveryLocation>();
        Failures = provider.GetRequiredService<CommandFailurePolicy>();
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
        return WorkspaceLifetime.Create( ( IDisposable ) configuration, () => Compose( configuration, analysis, configure ),
            static ( provider, lifetime ) => new StudioRuntime( provider, lifetime ) );
    }

    private static ServiceProvider Compose( IConfiguration configuration, ReviewAnalysis? analysis, Action<IServiceCollection>? configure )
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>( configuration );
        services.AddOptions<StudioOptions>().Bind( configuration.GetSection( StudioOptions.SectionName ) )
            .Validate( options => options.IsValid, UiText.InvalidConfiguration );
        if ( analysis is not null )
        {
            services.AddSingleton( _ => analysis );
        }
        services.AddSingleton<DocumentSearch>();
        DocumentPlaceSearch.Register( services );
        services.AddSingleton<ICrashReports, LocalCrashReports>();
        services.AddSingleton<CommandFailurePolicy>();
        services.AddSingleton<IDraftStyleScheduler, StudioDraftStyleScheduler>();
        services.AddSingleton( provider => new PdfPageCache( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton( provider => new WorkspaceFiles( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton<IWorkspaceStorage, WorkspaceStorage>();
        services.AddSingleton<IStudioChoices, StudioChoices>();
        services.AddSingleton<IStudioDialogs, StudioDialogs>();
        services.AddSingleton<IWorkspaceClipboard, WorkspaceClipboard>();
        services.AddSingleton<IExternalLinks, ExternalLinks>();
        services.AddSingleton( _ => new StudioAppearance( StudioAppearance.DefaultSettingsPath ) );
        services.AddSingleton<IWorkspacePreferences>( provider => provider.GetRequiredService<StudioAppearance>() );
        services.AddSingleton( _ => new InterfaceLanguageSetting( InterfaceLanguageSetting.DefaultSettingsPath ) );
        services.AddSingleton( provider => new ReadingPreferenceStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "reading.json" ) ) );
        services.AddSingleton( provider => new RecentWorkspaceFiles( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "recent-files.json" ) ) );
        services.AddSingleton( provider => new NamedLayoutStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "layouts.json" ) ) );
        services.AddSingleton( provider => new CustomWorkspaceStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "workspaces.json" ) ) );
        services.AddSingleton( provider => new PrintProfileStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, PrintProfileStore.SettingsFileName ) ) );
        services.AddSingleton( provider => new RuleLibraryStore( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, RuleLibraryStore.SettingsFileName ) ) );
        services.AddSingleton( provider => new PaperFavorites( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, PaperFavorites.SettingsFileName ) ) );
        services.AddSingleton( provider => new PersonalProofingDictionary( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "proofing-dictionary.json" ) ) );
        services.AddSingleton<InstalledSpellingDictionaries>();
        services.AddSingleton( _ => new RecoveryLocation( RecoveryLocation.DefaultRoot ) );
        return ModuleComposition.Build( services, FullStudioModules.Modules, configure );
    }

    public void Dispose() => _lifetime.Dispose();
}
