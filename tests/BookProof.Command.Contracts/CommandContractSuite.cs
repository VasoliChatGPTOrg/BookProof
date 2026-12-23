using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.Command.Contracts;

public sealed class CommandContractSuite
{
    private const string Lookup = "dictionary-lookup";
    // #668, #653 and #440. The compiled provider must consume Shell's invocation and Typography's XHTML language range.
    [ Fact( DisplayName = "Reading and editing route the selected word through the installed dictionary package" ) ]
    public async Task LookupAsync()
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
            Assert.True( placements.Contains( StudioCommandSurface.ProofingDictionaries ) && placements.Contains( StudioCommandSurface.DesignText ) );
            // Since the popup of #440 the module brings the whole Dictionary group of the Reading page, in place of one button on the host's surface.
            Assert.Equal( "dictionaries", Assert.Single( provider.GetServices<RibbonSection>() ).Id );
            ContentCommandRegistry<IStudioContentCommand> handlers = new( provider.GetServices<IStudioContentCommand>(), commands.Definitions.ToArray() );
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title></title></head><body><p lang='en'>A <em lang='fr'>livre</em>.</p></body></html>";
            var start = source.IndexOf( "livre", StringComparison.Ordinal );
            foreach ( var scope in new[] { ContentCommandScope.ReadOnly, ContentCommandScope.Writable } )
            {
                var handler = handlers.Resolve( Lookup, scope )!;
                var current = true;
                ContentCommandInvocation invocation = new( host, source, start + 5, start, () => current, _ => throw new InvalidOperationException(), TestContext.Current.CancellationToken );
                host.Request = null;
                await handler.ExecuteAsync( invocation );
                Assert.True( host.Request is { Word: "livre", Language: "fr" } );
                current = false;
                host.Request = null;
                await handler.ExecuteAsync( invocation );
                Assert.Null( host.Request );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #668 and #652. Omission removes both the command and its services before the host builds the catalog.
    [ Fact( DisplayName = "Disabling the provider leaves neither a placement nor a selection handler" ) ]
    public async Task OmitAsync()
    {
        var dictionary = new DictionaryModule();
        var disabled = new HashSet<ModuleId> { dictionary.Descriptor.Id };
        var modules = ModuleComposition.Order( [ dictionary ], disabled );
        await using var provider = ModuleComposition.Build( new ServiceCollection(), modules );
        Assert.Empty( modules.OfType<IStudioCommandModule>() );
        ContentCommandRegistry<IStudioContentCommand> handlers = new( provider.GetServices<IStudioContentCommand>(), [] );
        Assert.True( handlers.Ids.IsEmpty && handlers.Resolve( Lookup, ContentCommandScope.ReadOnly ) is null );
        Assert.Empty( provider.GetServices<RibbonSection>() );
    }

    private sealed class Host( string settingsPath ) : IContentCommandHost, IWorkspacePreferences, IDictionaryLookupDialogs
    {
        public string SettingsPath { get; } = settingsPath;
        internal DictionaryLookupRequest? Request { get; set; }

        public Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request )
        {
            Assert.Same( this, host );
            Request = request;
            return Task.FromResult<DictionaryLookupChoice?>( null );
        }

        public Task<T> ShowAsync<T>( DialogView view ) => throw new InvalidOperationException();

        public Task<string?> PickAsync( string title, string[] patterns ) => throw new InvalidOperationException();

        public Task<bool> OpenAsync( Uri address ) => throw new InvalidOperationException();

        public void ShowBeside( DialogView view, ( int Start, int End ) range ) => throw new InvalidOperationException();

        public bool Offers( string command ) => throw new InvalidOperationException();

        public void Start( string command, ( int Start, int End )? range ) => throw new InvalidOperationException();
    }
}
