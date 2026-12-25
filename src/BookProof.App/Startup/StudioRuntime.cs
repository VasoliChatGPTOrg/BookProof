using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Startup;

/// <summary>Composition root and lifetime owner for one independent workspace.</summary>
internal sealed class StudioRuntime : IDisposable
{
    internal const string SettingsFileName = "appsettings.json";
    internal const string EmbeddedSettingsName = "BookProof.Configuration.appsettings.json";
    private const string LanguagesName = "BookProof.Languages.zip";
    private readonly WorkspaceLifetime _lifetime;
    private readonly IServiceScopeFactory _scopeFactory;

    internal ToolPanelLayout Panels { get; }
    internal StatusContributions StatusItems { get; }
    internal ApplicationMenuLayout ApplicationMenu { get; }
    internal RibbonContributions Ribbons { get; }
    internal StudioWorkspaces Workspaces { get; }
    internal ImmutableArray<CustomWorkspace> WorkspaceTemplates { get; }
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
    internal IPrinters Printers { get; }
    internal StudioAppearance Appearance { get; }
    internal InterfaceLanguageSetting UiLanguage { get; }
    internal IReadOnlyList<IPresentationCommands> PresentationCommands { get; }
    internal ReadingPreferenceStore Reading { get; }
    internal InkBrushStore InkBrushes { get; }
    internal RecentWorkspaceFiles RecentFiles { get; }
    internal NamedLayoutStore NamedLayouts { get; }
    internal CustomWorkspaceStore CustomWorkspaces { get; }
    internal PrintProfileStore PrintProfiles { get; }

    /// <summary>The person's transform rules for projects that have none of their own (#585).</summary>
    internal RuleLibraryStore RuleLibrary { get; }
    internal PaperFavorites PaperFavorites { get; }

    /// <summary>The paper sizes the person chose last, which the paper menus offer (#415).</summary>
    internal PaperRecents PaperRecents { get; }
#if BOOKPROOF_REFERENCES
    internal LocalReferenceLibrary LocalReferences { get; }
    internal IReferenceDialogs<Window> ReferenceDialogs { get; }

    /// <summary>The OCR engine that reads scan pages without a text layer (#686).</summary>
    internal IScanOcr ScanOcr { get; }
#endif
#if BOOKPROOF_ZOTERO
    internal IZoteroDialogs<Window> ZoteroDialogs { get; }
    internal ReferenceProviders ReferenceProviders { get; }
#endif
    internal PersonalProofingDictionary PersonalDictionary { get; }
    internal InstalledSpellingDictionaries SpellingDictionaries { get; }
    internal ContentCommandRegistry<IStudioContentCommand> ContentCommands { get; }
    internal ImmutableArray<IStudioChoiceCommand> ChoiceCommands { get; }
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
        WorkspaceTemplates = WorkspaceLibrary.Templates( provider.GetServices<CustomWorkspace>(), Workspaces.Contains );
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
        Printers = provider.GetRequiredService<IPrinters>();
        Appearance = provider.GetRequiredService<StudioAppearance>();
        PresentationCommands = [ .. provider.GetServices<IPresentationCommands>() ];
        Reading = provider.GetRequiredService<ReadingPreferenceStore>();
        InkBrushes = provider.GetRequiredService<InkBrushStore>();
        RecentFiles = provider.GetRequiredService<RecentWorkspaceFiles>();
        NamedLayouts = provider.GetRequiredService<NamedLayoutStore>();
        CustomWorkspaces = provider.GetRequiredService<CustomWorkspaceStore>();
        PrintProfiles = provider.GetRequiredService<PrintProfileStore>();
        RuleLibrary = provider.GetRequiredService<RuleLibraryStore>();
        PaperFavorites = provider.GetRequiredService<PaperFavorites>();
        PaperRecents = provider.GetRequiredService<PaperRecents>();
#if BOOKPROOF_REFERENCES
        LocalReferences = provider.GetRequiredService<LocalReferenceLibrary>();
        ReferenceDialogs = provider.GetRequiredService<IReferenceDialogs<Window>>();
        ScanOcr = provider.GetRequiredService<IScanOcr>();
#endif
#if BOOKPROOF_ZOTERO
        ZoteroDialogs = provider.GetRequiredService<IZoteroDialogs<Window>>();
        ReferenceProviders = provider.GetRequiredService<ReferenceProviders>();
#endif
        PersonalDictionary = provider.GetRequiredService<PersonalProofingDictionary>();
        SpellingDictionaries = provider.GetRequiredService<InstalledSpellingDictionaries>();
        var commandDefinitions = StudioCommandCatalog.Definitions;
        StudioCommandCatalog.VerifyModuleCatalog( commandDefinitions );
        ContentCommands = new( provider.GetServices<IStudioContentCommand>(), commandDefinitions );
        ChoiceCommands = [ .. provider.GetServices<IStudioChoiceCommand>() ];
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

    /// <summary>
    /// Offers the languages this edition carries to every catalog (#521). It runs before the first workspace, and a host that reads
    /// the available languages earlier, as a check does, calls it at its start: that list is read once.
    /// </summary>
    internal static void InstallLanguages() =>
        InterfaceLanguageFiles.Install( static () => typeof( StudioRuntime ).Assembly.GetManifestResourceStream( LanguagesName ) ?? throw new InvalidDataException( LanguagesName ) );

    /// <summary>Composes one workspace; <paramref name="configure"/> runs after the defaults so a test can substitute a service.</summary>
    internal static StudioRuntime Create( ReviewAnalysis? analysis = null, string? configurationDirectory = null, Action<IServiceCollection>? configure = null )
    {
        InstallLanguages();
        using var defaults = typeof( StudioRuntime ).Assembly.GetManifestResourceStream( EmbeddedSettingsName )
            ?? throw new InvalidDataException( EmbeddedSettingsName );
        var configuration = new ConfigurationBuilder().AddJsonStream( defaults )
            .AddJsonFile( Path.Combine( configurationDirectory ?? AppContext.BaseDirectory, SettingsFileName ), optional: true, reloadOnChange: false ).Build();
        return WorkspaceLifetime.Create( ( IDisposable ) configuration, () => Compose( configuration, analysis, configure ),
            static ( provider, lifetime ) => new StudioRuntime( provider, lifetime ) );
    }

    private static ServiceProvider Compose( IConfiguration configuration, ReviewAnalysis? analysis, Action<IServiceCollection>? configure )
    {
        ManagedStyles.Register();
        ReviewEdits.Register();
        var services = new ServiceCollection();
        services.AddSingleton( configuration );
        services.AddOptions<StudioOptions>().Bind( configuration.GetSection( StudioOptions.SectionName ) )
            .Validate( options => options.IsValid, UiText.InvalidConfiguration );
        if ( analysis is not null )
        {
            services.AddSingleton( _ => analysis );
        }
        services.AddSingleton<DocumentSearch>();
        DocumentPlaceSearch.Register( services );
        services.AddSingleton<ICrashReports>( CrashReporting.Reports );
        services.AddSingleton<CommandFailurePolicy>();
        services.AddSingleton<IDraftStyleScheduler, StudioDraftStyleScheduler>();
        services.AddSingleton( provider => new PdfPageCache( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton( provider => new WorkspaceFiles( provider.GetRequiredService<IOptions<StudioOptions>>().Value.Pdf ) );
        services.AddSingleton<IWorkspaceStorage, WorkspaceStorage>();
        services.AddSingleton<IStudioChoices, StudioChoices>();
        services.AddSingleton<IStudioDialogs, StudioDialogs>();
        services.AddSingleton<IWorkspaceClipboard, WorkspaceClipboard>();
        services.AddSingleton<IExternalLinks, ExternalLinks>();
        services.AddSingleton( _ => PlatformPrinters.Create() );
        FullStudioModules.Manifest.RegisterPreferences( services, UserData.Folder );
        services.AddSingleton( _ => new RecoveryLocation( RecoveryLocation.DefaultRoot ) );
        foreach ( var register in FullStudioModules.HostRegistrations )
        {
            register( services );
        }
        return ModuleComposition.Build( services, FullStudioModules.Modules, configure );
    }

    public void Dispose() => _lifetime.Dispose();
}
