using System.Globalization;
using Vipl.BookProof.Modules.Localization;
using Xunit;

namespace Vipl.BookProof.Modules.Tests;

public sealed partial class ModuleChecks
{
    private sealed record Declaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null, bool RefreshOnContentChange = false ) : ICommandDeclaration;

    private sealed record Provider( string Id, ContentCommandScope Scope ) : IContentCommandHandler;

    private enum Surface
    {
        Reading,
        Design
    }

    // #646 and #632: one feature refreshes just its own exact placements, never a dynamic
    // namespace, an optional declaration without a handler or a command bound by a different feature.
    [ Fact( DisplayName = "A command group reports only the exact handlers installed by that registration" ) ]
    public void ReportsExactHandlers()
    {
        CommandRegistry<Declaration> commands = new( () => null, () => [ new( "style" ), new( "optional", "Missing" ) ] );
        commands.Register( "other", () => Task.CompletedTask );
        var group = commands.RegisterGroup( () =>
        {
            commands.Register( "style", () => Task.CompletedTask );
            commands.RegisterPrefix( "style:", _ => Task.CompletedTask );
            commands.Register( [ "edit", "rename" ], _ => Task.CompletedTask );
        } );
        commands.Register( "later", () => Task.CompletedTask );
        Assert.True( group.Length == 3 && group.Contains( "style" ) && group.Contains( "edit" ) && group.Contains( "rename" ) );
        Assert.True( commands.HasHandler( "style:body" ) && !commands.HasHandler( "optional" ) );
        Assert.True( Throws<InvalidOperationException>( () => commands.RegisterGroup( () => commands.Register( "style", () => Task.CompletedTask ) ) ) );
    }

    // #646 and #632 extend 7603fbbb and c55f9b95. A duplicate at the end of a feature
    // registration must leave no runnable prefix, exact handler or content subscription from
    // the failed group. Keep previous bindings and allow a corrected retry in its original order.
    [ Fact( DisplayName = "Failed command groups roll back nested subscriptions and prefixes before a retry" ) ]
    public void RevertsFailedGroup()
    {
        CommandRegistry<Declaration> commands = new( () => null, () => [ new( "fixture-save" ) ] );
        commands.RegisterContentGroup( () => commands.Register( "fixture-save", () => Task.CompletedTask ) );
        commands.RegisterPrefix( "recent:", _ => Task.CompletedTask );
        Assert.True( Throws<InvalidOperationException>( () => commands.RegisterGroup( () =>
        {
            AddFeature();
            commands.Register( "fixture-save", () => Task.CompletedTask );
        } ) ) );
        Assert.True( commands.HasHandler( "fixture-save" ) && commands.HasHandler( "recent:book" ) );
        Assert.True( !commands.IsKnown( "insert" ) && !commands.IsKnown( "style:body" ) && !commands.IsKnown( "rename" ) );
        Assert.True( commands.ContentChangeCommands.SequenceEqual( [ "fixture-save" ] ) );
        var registered = commands.RegisterGroup( AddFeature );
        Assert.True( registered.SequenceEqual( [ "insert", "rename" ] ) && commands.HasHandler( "style:body" ) );
        Assert.True( commands.ContentChangeCommands.SequenceEqual( [ "fixture-save", "rename" ] ) );
        return;
        void AddFeature()
        {
            commands.Register( "insert", () => Task.CompletedTask );
            commands.RegisterPrefix( "style:", _ => Task.CompletedTask );
            commands.RegisterContentGroup( () => commands.Register( "rename", () => Task.CompletedTask ) );
        }
    }

    // #646: declarations and handler groups share one subscription across placements. Keep an
    // optional feature's reason live, but never subscribe other bindings or arbitrary prefix matches.
    [ Fact( DisplayName = "Content refresh combines declared and registered commands in each workspace" ) ]
    public void RefreshesWorkspaceContent()
    {
        Declaration[] catalog = [ new( "lookup", RefreshOnContentChange: true ), new( "optional", "Unavailable", RefreshOnContentChange: true ), new( "help" ) ];
        CommandRegistry<Declaration> commands = new( () => null, () => catalog );
        var declared = commands.ContentChangeCommands;
        commands.Register( "help", () => Task.CompletedTask );
        commands.RegisterContentGroup( () =>
        {
            commands.Register( [ "lookup", "edit" ], _ => Task.CompletedTask );
            commands.RegisterPrefix( "edit:", _ => Task.CompletedTask );
        } );
        commands.RegisterContentGroup( () => commands.Register( "reading", () => Task.CompletedTask ) );
        Assert.True( declared.SequenceEqual( [ "lookup", "optional" ] ) );
        Assert.True( commands.ContentChangeCommands.SequenceEqual( [ "lookup", "optional", "edit", "reading" ] ) );
        Assert.True( commands.HasHandler( "edit:body" ) && commands.Unavailable( "optional" ) == "Unavailable" );
        CommandRegistry<Declaration> other = new( () => null, () => catalog );
        Assert.True( other.ContentChangeCommands.SequenceEqual( declared ) );
    }

    // #646: an anonymous command cannot be located by a stable ID. Reject a bad group before installing its first handler.
    [ Fact( DisplayName = "Blank command identifiers never enter the catalog or leave partial bindings" ) ]
    public void RejectsBlankIds()
    {
        foreach ( var id in new[] { "", "  " }

        )
        {
            Assert.True( Throws<InvalidOperationException>( () => _ = new CommandRegistry<Declaration>( () => null, () => [ new( id ) ] ) ) );
            CommandRegistry<Declaration> commands = new( () => null, () => [] );
            Assert.True( Throws<InvalidOperationException>( () => commands.Register( [ "lookup", id ], _ => Task.CompletedTask ) ) );
            Assert.True( !commands.HasHandler( "lookup" ) && !commands.HasHandler( id ) );
        }
    }

    // #646 and #652, originally 74b69095: one command can contribute to multiple workspaces. Scope distinguishes shortcuts.
    [ Fact( DisplayName = "The package checks command identities, scoped shortcuts and unique placements per surface" ) ]
    public void ValidatesPlacements()
    {
        Declaration[] items = [ new( "lookup" ), new( "edit" ) ];
        var source = ( Key: "F8", Scope: "source" );
        var explorer = source with
        {
            Scope = "explorer"
        };
        var reading = ( Surface: Surface.Reading, Id: "lookup" );
        var design = ( Surface: Surface.Design, Id: "lookup" );
        CommandCatalog.VerifyDefinitions( items, new[] { source, explorer } );
        CommandCatalog.VerifyPlacements( items, new[] { reading, design } );
        Assert.True( Throws<InvalidOperationException>( () => CommandCatalog.VerifyDefinitions( items, new[] { source, source } ) ) );
        Assert.True( Throws<InvalidOperationException>( () => CommandCatalog.VerifyDefinitions( [ items[ 0 ], new Declaration( "lookup" ) ], new[] { source } ) ) );
        Assert.True( Throws<InvalidOperationException>( () => CommandCatalog.VerifyPlacements( items, new[] { reading, reading } ) ) );
        Assert.True( Throws<InvalidOperationException>( () => CommandCatalog.VerifyPlacements( items, new[] { ( Surface.Design, "Lookup" ) } ) ) );
        Assert.True( Throws<InvalidOperationException>( () => CommandCatalog.VerifyPlacements( items, new[] { ( ( Surface ) int.MaxValue, "edit" ) } ) ) );
    }

    // #646, #632: an imported workspace may name a dynamic namespace without an item.
    // It must stay unresolved and never reach an action that expects a target after the prefix.
    [ Fact( DisplayName = "Empty dynamic targets fail placement validation and cannot run a prefix handler" ) ]
    public async Task RejectsEmptyTargets()
    {
        CommandRegistry<Declaration> commands = new( () => null, () => [] );
        List<string> executed = [];
        commands.RegisterPrefix( "layout-named:", id =>
        {
            executed.Add( id );
            return Task.CompletedTask;
        } );
        foreach ( var id in new[] { "layout-named:", "layout-named:  ", "layout-named:\t" }

        )
        {
            Assert.True( !commands.IsKnown( id ) && !commands.HasHandler( id ), "A command without a layout was considered executable" );
            Assert.True( Throws<InvalidOperationException>( () => commands.VerifyHandlers( [ id ], [] ) ) );
            await commands.ExecuteAsync( id );
        }

        const string target = "layout-named:Reading desk";
        commands.VerifyHandlers( [ target ], [] );
        await commands.ExecuteAsync( target );
        Assert.True( executed.SequenceEqual( [ target ] ) );
    }

    // #646: a smaller edition still recognizes a declared optional command, and explicit
    // registrations keep priority even when their ID is exactly a dynamic namespace.
    [ Fact( DisplayName = "Workspace command discovery preserves optional entries and exact bindings" ) ]
    public void DiscoversOptionalCommands()
    {
        Declaration optional = new( "tool:provider", "Unavailable" );
        CommandRegistry<Declaration> commands = new( () => null, () => [ optional ] );
        commands.RegisterPrefix( "tool:", _ => Task.CompletedTask );
        Assert.True( commands.IsKnown( optional.Id ) && !commands.HasHandler( optional.Id ) );
        Assert.True( commands.IsKnown( "tool:reader" ) && !commands.IsKnown( "Tool:reader" ) );
        commands.Register( "tool:", () => Task.CompletedTask, () => "Exact" );
        Assert.True( commands.IsKnown( "tool:" ) && commands.Unavailable( "tool:" ) == "Exact" );
    }

    // #646 and #632: a dynamic namespace must have exactly one owner regardless of registration order.
    [ Fact( DisplayName = "Overlapping prefixes cannot reroute an action or shadow an exact binding" ) ]
    public void RejectsPrefixOverlap()
    {
        foreach ( var first in new[] { "style:", "style:new:" }

        )
        {
            var second = first == "style:" ? "style:new:" : "style:";
            CommandRegistry<Declaration> commands = new( () => null, () => [] );
            Assert.True( Throws<ArgumentException>( () => commands.RegisterPrefix( "", _ => Task.CompletedTask ) ) );
            commands.RegisterPrefix( first, _ => Task.CompletedTask, () => "Prefix" );
            Assert.True( Throws<InvalidOperationException>( () => commands.RegisterPrefix( second, _ => Task.CompletedTask ) ) );
            Assert.True( Throws<InvalidOperationException>( () => commands.RegisterPrefix( first, _ => Task.CompletedTask ) ) );
            Assert.True( commands.Unavailable( "style:new:1" ) == "Prefix" );
            commands.Register( "style:new:1", () => Task.CompletedTask, () => "Exact" );
            Assert.True( commands.Unavailable( "style:new:1" ) == "Exact" );
        }
    }

    // #646 and #471: a rejected contribution must leave the rest of the catalog usable.
    [ Fact( DisplayName = "Conflicting definitions and mixed registration batches fail atomically" ) ]
    public void RegistersAtomically()
    {
        Declaration required = new( "fixture-save" );
        Declaration optional = new( "fixture-save", "Unavailable" );
        Assert.True( Throws<InvalidOperationException>( () => _ = new CommandRegistry<Declaration>( () => null, () => [ required, optional ] ) ) );
        CommandRegistry<Declaration> commands = new( () => null, () => [ required ] );
        commands.Register( required.Id, () => Task.CompletedTask );
        Assert.True( Throws<InvalidOperationException>( () => commands.Register( [ "fixture-edit", "fixture-save" ], _ => Task.CompletedTask ) ) );
        Assert.True( Throws<InvalidOperationException>( () => commands.Register( [ "fixture-edit", "fixture-edit" ], _ => Task.CompletedTask ) ) );
        Assert.True( !commands.HasHandler( "fixture-edit" ) );
        commands.VerifyHandlers( [ "fixture-save", "fixture-edit" ], [ "fixture-edit" ] );
        Assert.True( Throws<InvalidOperationException>( () => commands.VerifyHandlers( [], [ "fixture-edit" ] ) ) );
        Assert.True( Throws<InvalidOperationException>( () => commands.VerifyHandlers( [ "fixture-save" ], [ "fixture-save" ] ) ) );
    }

    // #646 and #632: missing providers retain their current localized explanation across UI culture changes.
    [ Fact( DisplayName = "Catalog IDs bypass dynamic prefixes and read the current optional reason" ) ]
    public async Task PrefersCatalogBindings()
    {
        var reason = "Absent";
        string? blocked = null;
        CommandRegistry<Declaration> commands = new( () => blocked, () => [ new( "tool:edit" ), new( "tool:read", reason ) ] );
        commands.RegisterPrefix( "tool:", _ => Task.CompletedTask );
        Assert.True( commands.HasHandler( "tool:1" ) && !commands.HasHandler( "tool:edit" ) && !commands.HasHandler( "tool:read" ) );
        Assert.True( Throws<InvalidOperationException>( () => commands.VerifyHandlers( [], [] ) ) );
        commands.Register( "tool:edit", () => Task.CompletedTask );
        commands.VerifyHandlers( [ "tool:read", "tool:1" ], [] );
        Assert.True( commands.Unavailable( "tool:read" ) == reason );
        reason = "Nedostaje";
        Assert.True( await commands.ExecuteAsync( "tool:read" ) == reason );
        blocked = "Busy";
        Assert.True( commands.Unavailable( "tool:read" ) == blocked );
    }

    // #646 and #470. The palette delegates to a chosen command. Only Cancel may interrupt its active task.
    [ Fact( DisplayName = "A command picker delegates without masking the active command or its cancellation" ) ]
    public async Task DelegatesPicker()
    {
        TaskCompletionSource operation = new( TaskCreationOptions.RunContinuationsAsynchronously );
        CommandRegistry<Declaration> commands = new( () => null, () => [] );
        var prompts = 0;
        var cancellations = 0;
        commands.Register( "pick", Pick, CommandExecutionMode.Picker );
        commands.Register( "validate", () => operation.Task );
        commands.Register( "cancel", () => cancellations ++, CommandExecutionMode.Cancellation );
        commands.Register( "disabled", () => cancellations ++, CommandExecutionMode.Cancellation, () => "disabled" );
        var picker = commands.ExecuteAsync( "pick" );
        var pending = commands.LastExecution;
        Assert.True( !picker.IsCompleted && !pending.IsCompleted && commands.CurrentId == "validate" );
        await commands.ExecuteAsync( "pick" );
        Assert.True( await commands.ExecuteAsync( "disabled" ) == "disabled" );
        await commands.ExecuteAsync( "cancel" );
        Assert.True( prompts == 1 && cancellations == 1 && commands is { IsExecuting: true, CurrentId: "validate" } );
        Assert.True( ReferenceEquals( commands.LastExecution, pending ) );
        operation.SetResult();
        Assert.True( await picker is null && !commands.IsExecuting );
        return;
        Task Pick()
        {
            prompts ++;
            return commands.ExecuteAsync( "validate" );
        }
    }

    // #646: async failure must release the workspace and preserve the task observed by the host.
    [ Fact( DisplayName = "A failing asynchronous command releases the workspace for the next command" ) ]
    public async Task ReleasesFailedCommands()
    {
        TaskCompletionSource completion = new( TaskCreationOptions.RunContinuationsAsynchronously );
        CommandRegistry<Declaration> commands = new( () => null, () => [] );
        commands.Register( "fixture-open", () => completion.Task );
        var calls = 0;
        commands.Register( "fixture-next", () => calls ++ );
        var pending = commands.ExecuteAsync( "fixture-open" );
        Assert.True( commands is { IsExecuting: true, CurrentId: "fixture-open" } );
        await commands.ExecuteAsync( "fixture-next" );
        Assert.True( calls == 0 && ReferenceEquals( commands.LastExecution, pending ) );
        completion.SetException( new IOException( "Fixture" ) );
        var failure = await Assert.ThrowsAnyAsync<IOException>( () => pending );
        Assert.Equal( "Fixture", failure.Message );
        Assert.True( commands is { IsExecuting: false, CurrentId: null } );
        await commands.ExecuteAsync( "fixture-next" );
        Assert.True( calls == 1 );
    }

    // #667, moved from GuiSuite.CommandMatrix. #646/#652 (eade5619, c485287b, a5916656)
    // require exact diagnostics for overlapping scopes, invalid metadata and missing catalog IDs.
    [ Fact( DisplayName = "Module commands reject ambiguous handlers and malformed or uncatalogued providers" ) ]
    public void RejectsAmbiguousHandlers()
    {
        const string id = "test-content";
        const string limitedId = "test-limited-content";
        const string unknownId = "test-content-uncatalogued";
        Provider readable = new( id, ContentCommandScope.ReadOnly );
        Declaration[] definitions = [ new( id ), new( limitedId ) ];
        Refuses( new( id, ContentCommandScope.All ), Diagnostic( ModuleText.DuplicateCommand, id ) );
        Refuses( new( " ", ContentCommandScope.Writable ), ModuleText.ContentCommandIdRequired );
        Refuses( new( limitedId, 0 ), Diagnostic( ModuleText.ContentCommandScopeInvalid, limitedId ) );
        Refuses( new( limitedId, ContentCommandScope.Writable | ( ContentCommandScope ) 4 ), Diagnostic( ModuleText.ContentCommandScopeInvalid, limitedId ) );
        Refuses( new( unknownId, ContentCommandScope.ReadOnly ), Diagnostic( ModuleText.ContentCommandDefinitionRequired, unknownId ) );
        return;
        void Refuses( Provider invalid, string reason ) => Assert.True( Throws<InvalidOperationException>( () => _ = new ContentCommandRegistry<Provider>( [ readable, invalid ], definitions ), reason ), "An invalid content command declaration was accepted or refused for the wrong reason" );
    }

    // #667, moved from GuiSuite.CommandMatrix. #646/#652 (8ca03988) allow an optional
    // command to be absent but require complete coverage as soon as any provider is installed.
    [ Fact( DisplayName = "Module command startup diagnoses missing and partial providers and invalid required scopes" ) ]
    public void ValidatesRequiredProviders()
    {
        const string id = "test-required-content";
        Declaration required = new( id, RequiredContentScope: ContentCommandScope.All );
        var optional = required with
        {
            MissingHandlerReason = "Unavailable"
        };
        Provider readable = new( id, ContentCommandScope.ReadOnly );
        Provider writable = new( id, ContentCommandScope.Writable );
        var missing = Diagnostic( ModuleText.ContentCommandRequiredHandlerMissing, id );
        Rejects( required, [], missing );
        Rejects( required, [ writable ], missing );
        Rejects( optional, [ readable ], missing );
        Rejects( required with
        {
            RequiredContentScope = 0
        }, [ readable, writable ], Diagnostic( ModuleText.ContentCommandScopeInvalid, id ) );
        return;
        void Rejects( Declaration definition, Provider[] handlers, string expected ) => Assert.True( Throws<InvalidOperationException>( () => _ = new ContentCommandRegistry<Provider>( handlers, [ definition ] ), expected ), "An incomplete or invalid provider was accepted or failed with an unexpected diagnostic" );
    }

    // #646 and #652: supported capabilities must be unambiguous and cover the declared contract.
    [ Fact( DisplayName = "A shared command requires disjoint providers for all requested capabilities" ) ]
    public void SharesDisjointScopes()
    {
        const string id = "lookup";
        Declaration required = new( id, RequiredContentScope: ContentCommandScope.All );
        Provider read = new( id, ContentCommandScope.ReadOnly ), write = new( id, ContentCommandScope.Writable );
        ContentCommandRegistry<Provider> registry = new( [ read, write ], [ required ] );
        Assert.True( registry.Ids.SequenceEqual( [ id ] ) );
        Assert.True( ReferenceEquals( read, registry.Resolve( id, read.Scope ) ) && ReferenceEquals( write, registry.Resolve( id, write.Scope ) ) );
        Assert.True( registry.Resolve( id, ContentCommandScope.All ) is null );
        Assert.True( Throws<InvalidOperationException>( () => _ = new ContentCommandRegistry<Provider>( [ read ], [ required ] ) ) );
        Assert.True( Throws<InvalidOperationException>( () => _ = new ContentCommandRegistry<Provider>( [ read, new( id, ContentCommandScope.All ) ], [ required ] ) ) );
    }

    private static string Diagnostic( string template, string id ) => string.Format( CultureInfo.CurrentCulture, template, id );
}
