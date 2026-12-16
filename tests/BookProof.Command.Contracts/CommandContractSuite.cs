using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.Command.Contracts;

internal sealed class CommandContractSuite : BookFixtureSuite
{
    private const string Lookup = "dictionary-lookup";

    internal async Task<int> RunAsync()
    {
        // #668, #653 and #440. The compiled provider must consume Shell's invocation and Typography's XHTML language range.
        await Test( "Reading and editing route the selected word through the installed dictionary package", LookupAsync );
        // #668 and #652. Omission removes both the command and its services before the host builds the catalog.
        await Test( "Disabling the provider leaves neither a placement nor a selection handler", OmitAsync );
        return Complete();
    }

    private static async Task LookupAsync()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-command" );
        try
        {
            Host host = new( Path.Combine( directory.FullName, "settings.json" ) );
            var services = new ServiceCollection();
            services.AddSingleton<IWorkspacePreferences>( host );
            IBookProofModule[] modules = [ new DictionaryModule() ];
            await using var provider = ModuleComposition.Build( services, modules, registry => registry.AddSingleton<IDictionaryLookupDialogs>( host ) );
            var commands = modules.OfType<IStudioCommandModule>().Single();
            var placements = commands.Placements.Where( placement => placement.Id == Lookup ).Select( placement => placement.Surface ).ToArray();
            Check( placements.Contains( StudioCommandSurface.ReadingDictionaries ) && placements.Contains( StudioCommandSurface.DesignText ) );
            ContentCommandRegistry<IStudioContentCommand> handlers = new( provider.GetServices<IStudioContentCommand>(), commands.Definitions.ToArray() );
            const string source = "<p lang='en'>A <em lang='fr'>livre</em>.</p>";
            var start = source.IndexOf( "livre", StringComparison.Ordinal );
            using var work = new LatestOperation();
            foreach ( var scope in new[] { ContentCommandScope.ReadOnly, ContentCommandScope.Writable } )
            {
                var handler = handlers.Resolve( Lookup, scope )!;
                using var ticket = work.Begin();
                var current = true;
                ContentCommandInvocation invocation = new( host, source, start + 5, start, ticket, () => current, _ => throw new InvalidOperationException() );
                host.Request = null;
                await handler.ExecuteAsync( invocation );
                Check( host.Request is { Word: "livre", Language: "fr" } );
                current = false;
                host.Request = null;
                await handler.ExecuteAsync( invocation );
                Check( host.Request is null );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    private static async Task OmitAsync()
    {
        var dictionary = new DictionaryModule();
        var disabled = new HashSet<ModuleId> { dictionary.Descriptor.Id };
        var modules = ModuleComposition.Order( [ dictionary ], disabled );
        await using var provider = ModuleComposition.Build( new ServiceCollection(), modules );
        Check( !modules.OfType<IStudioCommandModule>().Any() );
        ContentCommandRegistry<IStudioContentCommand> handlers = new( provider.GetServices<IStudioContentCommand>(), [] );
        Check( handlers.Ids.IsEmpty && handlers.Resolve( Lookup, ContentCommandScope.ReadOnly ) is null );
    }

    private sealed class Host( string settingsPath ) : IContentCommandHost, IWorkspacePreferences, IDictionaryLookupDialogs
    {
        public string SettingsPath { get; } = settingsPath;

        internal DictionaryLookupRequest? Request { get; set; }

        public Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request )
        {
            Check( ReferenceEquals( host, this ) );
            Request = request;
            return Task.FromResult<DictionaryLookupChoice?>( null );
        }

        public Task<T> ShowAsync<T>( DialogView view ) => throw new InvalidOperationException();

        public Task<string?> PickAsync( string title, string[] patterns ) => throw new InvalidOperationException();

        public Task<bool> OpenAsync( Uri address ) => throw new InvalidOperationException();
    }
}
