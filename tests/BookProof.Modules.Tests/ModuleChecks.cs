using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Vipl.BookProof.Modules.Tests;

public sealed partial class ModuleChecks
{
    private sealed class TestModule( ModuleDescriptor descriptor, Action<IServiceCollection>? register = null ) : IBookProofModule
    {
        public ModuleDescriptor Descriptor
        {
            get
            {
                DescriptorReads ++;
                return descriptor;
            }
        }

        internal int DescriptorReads { get; private set; }

        public void Register( IServiceCollection services ) => register?.Invoke( services );
    }

    private sealed class TestStartup( string id, List<string> events, bool fail = false, bool failDisposal = false ) : IModuleStartup
    {
        public void Start()
        {
            events.Add( "start " + id );
            if ( fail )
            {
                throw new InvalidOperationException( id );
            }
        }

        public void Dispose()
        {
            events.Add( "dispose " + id );
            if ( failDisposal )
            {
                throw new InvalidOperationException( "dispose " + id );
            }
        }
    }

    // #645: optional modules participate in ordering when present, and the input list is never the load order.
    [ Fact( DisplayName = "Module composition deterministically orders required and enabled optional dependencies" ) ]
    public void OrdersDependencies()
    {
        ModuleId dictionary = new( "dictionary" ), workspace = new( "workspace" ), shell = new( "shell" );
        TestModule[] modules = [ new( new( workspace, [ shell ], [ dictionary ] ) ),
            new( new( shell, Optional: [ new( "pdf" ) ] ) ),
            new( new( dictionary, [ shell ], Capabilities: [ new( "dictionary-lookup" ) ] ) ) ];
        ModuleId[] all = [ shell, dictionary, workspace ];
        var ordered = ModuleComposition.Order( modules );
        // #645: one captured descriptor determines identity and dependencies throughout a composition.
        Assert.True( modules.All( module => module.DescriptorReads == 1 ), "A module descriptor was read again during dependency traversal" );
        Assert.True( ordered.Select( module => module.Descriptor.Id ).SequenceEqual( all ) );
        Assert.True( ModuleComposition.Order( modules.Reverse() ).Select( module => module.Descriptor.Id ).SequenceEqual( all ) );
        Assert.True( ModuleComposition.Order( modules, new HashSet<ModuleId> { dictionary } ).Select( module => module.Descriptor.Id ).SequenceEqual( [ shell, workspace ] ) );
    }

    // #645 (3aa35204), #667: the English diagnostics must be exact even on a Serbian test runner.
    [ Fact( DisplayName = "Module composition refuses duplicate IDs disabled dependencies and cycles before registration" ) ]
    public void RefusesInvalidGraphs()
    {
        InLanguage( "en", () => CheckDependencyFailures( "Module 'reader' requires missing module 'shell'.", "Module 'reader' requires disabled module 'shell'.", "Module dependency cycle: reader -> shell -> reader." ) );
    }

    // #645 (5384bbf8) and #646: verify both package satellites, including command conflicts after changing languages.
    [ Fact( DisplayName = "Module startup diagnostics use the Serbian Latin and Cyrillic satellite catalogs" ) ]
    public void LocalizesStartupDiagnostics()
    {
        CommandRegistry<Declaration> commands = new( () => null, () => [] );
        commands.RegisterPrefix( "x:", _ => Task.CompletedTask );
        ( string Culture, string Conflict, string Missing, string Disabled, string Cycle )[] cases = [ ( "sr-Latn", "Prefiksi komandi „x:y:“ i „x:“ se preklapaju.", "Modul „reader“ zahteva modul „shell“, koji nedostaje.", "Modul „reader“ zahteva isključeni modul „shell“.", "Ciklus zavisnosti modula: reader -> shell -> reader." ), ( "sr-Cyrl", "Префикси команди „x:y:“ и „x:“ се преклапају.", "Модул „reader“ захтева модул „shell“, који недостаје.", "Модул „reader“ захтева искључени модул „shell“.", "Циклус зависности модула: reader -> shell -> reader." ) ];
        foreach ( var ( culture, conflict, missing, disabled, cycle ) in cases )
        {
            InLanguage( culture,
                () =>
            {
                Assert.True( Throws<InvalidOperationException>( () => commands.RegisterPrefix( "x:y:", _ => Task.CompletedTask ), conflict ) );
                CheckDependencyFailures( missing, disabled, cycle );
            } );
        }
    }

    // #645: declarations must be unambiguous before the workspace receives any module registrations.
    [ Fact( DisplayName = "Enabled module descriptors reject empty or repeated dependency and capability IDs" ) ]
    public void ValidatesDescriptors()
    {
        ModuleId shell = new( "shell" ), reader = new( "reader" );
        ModuleCapability lookup = new( "lookup" );
        var registrations = 0;
        var host = new TestModule( new( shell ), _ => registrations ++ );
        ModuleDescriptor[] invalid = [ new( reader, [ shell ], [ shell ] ),
            new( reader, Optional: [ new( "" ) ] ),
            new( reader, Capabilities: [ default ] ),
            new( reader, Capabilities: [ lookup, lookup ] ) ];
        foreach ( var descriptor in invalid )
        {
            var module = new TestModule( descriptor );
            Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Build( new ServiceCollection(), [ host, module ] ) ) && registrations == 0, "An invalid enabled descriptor registered a module" );
            Assert.True( ModuleComposition.Order( [ host, module ], new HashSet<ModuleId> { reader } ).SequenceEqual( [ host ] ), "An omitted module's descriptor affected the edition" );
        }
    }

    // #645: module services start once in dependency order and are disposed on normal and failed startup.
    [ Fact( DisplayName = "Module startup and disposal are owned by each workspace container" ) ]
    public void OwnsWorkspaceLifetime()
    {
        List<string> events = [];
        var shell = Startup( "shell", null );
        var reader = Startup( "reader", shell.Descriptor.Id );
        using ( ModuleComposition.Build( new ServiceCollection(), [ reader, shell ] ) )
        {
            Assert.True( events.SequenceEqual( [ "start shell", "start reader" ] ) );
        }

        Assert.True( events.SequenceEqual( [ "start shell", "start reader", "dispose reader", "dispose shell" ] ) );
        events.Clear();
        var failingModule = Startup( "failed", shell.Descriptor.Id, fail: true );
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Build( new ServiceCollection(), [ failingModule, shell ] ) ) );
        Assert.True( events.SequenceEqual( [ "start shell", "start failed", "dispose failed", "dispose shell" ] ) );
        return;
        TestModule Startup( string id, ModuleId? dependency, bool fail = false ) => new( new( new( id ), dependency is { } required ? [ required ] : [] ),
            services => services.AddSingleton<IModuleStartup>( _ => new TestStartup( id, events, fail ) ) );
    }

    // #645: retrying one workspace must not inherit registrations from a failed or successful earlier composition.
    [ Fact( DisplayName = "Workspace composition keeps its module registrations out of the reusable base services" ) ]
    public void IsolatesBaseServices()
    {
        var services = new ServiceCollection().AddSingleton( "shell" );
        var module = new TestModule( new( new( "reader" ) ), workspace => workspace.AddSingleton( "reader" ) );
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Build( services, [ module ], workspace =>
        {
            workspace.AddSingleton( "failed override" );
            throw new InvalidOperationException( "Workspace setup failed." );
        } ) ), "The failed workspace was built" );
        using var retry = ModuleComposition.Build( services, [ module ], workspace => workspace.AddSingleton( "override" ) );
        using var omitted = ModuleComposition.Build( services, [] );
        Assert.True( retry.GetServices<string>().SequenceEqual( [ "shell", "reader", "override" ] ) && omitted.GetServices<string>().SequenceEqual( [ "shell" ] ), "One workspace's registrations leaked into another" );
    }

    // #645 (module lifecycle): a failure while rolling back the container must preserve the original startup failure.
    [ Fact( DisplayName = "Failed startup reports both the startup and rollback errors when disposal also fails" ) ]
    public void ReportsRollbackFailures()
    {
        const string id = "failing-module";
        List<string> events = [];
        var module = new TestModule( new( new( id ) ), services => services.AddSingleton<IModuleStartup>( _ => new TestStartup( id, events, fail: true, failDisposal: true ) ) );
        try
        {
            using var provider = ModuleComposition.Build( new ServiceCollection(), [ module ] );
        }
        catch ( AggregateException error )
        {
            Assert.True( error.InnerExceptions.Select( exception => exception.Message ).SequenceEqual( [ id, "dispose " + id ] ) && events.SequenceEqual( [ "start " + id, "dispose " + id ] ), "Rollback lost the startup error or failed to attempt disposal" );
            return;
        }

        Assert.Fail( "A failed module returned a workspace container" );
    }

    private static void InLanguage( string culture, Action verify )
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
            verify();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private static void CheckDependencyFailures( string missing, string disabled, string cycle )
    {
        ModuleId reader = new( "reader" ), shell = new( "shell" );
        var registrations = 0;
        var module = new TestModule( new( reader, [ shell ] ), _ => registrations ++ );
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Order( [ module, module ] ) ), "A duplicate ID was accepted" );
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Order( [ module ] ), missing ), "A missing dependency was accepted or attributed to a disabled module" );
        var dependency = new TestModule( new( shell, Optional: [ reader ] ) );
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Order( [ module, dependency ], new HashSet<ModuleId> { shell } ), disabled ), "A disabled required dependency was accepted or reported as absent" );
        // #645: report only the cycle, in traversal order, even if a third module leads into it.
        var upstream = new TestModule( new( new( "application" ), [ reader ] ) );
        var declared = new[] { module, dependency, upstream };
        Assert.True( Throws<InvalidOperationException>( () => ModuleComposition.Build( new ServiceCollection(), declared ), cycle ) && Throws<InvalidOperationException>( () => ModuleComposition.Order( declared.Reverse() ), cycle ),
            "The required and optional edges did not report the same complete cycle for both declaration orders" );
        Assert.True( registrations == 0 );
    }

    private static bool Throws<TException>( Action action, string? expectedMessage = null )
        where TException : Exception
    {
        return Record.Exception( action ) is TException error && ( expectedMessage is null || error.Message == expectedMessage );
    }
}
