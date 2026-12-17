using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite
{
    // #646 and #297 (42e8bd88). Both dictionaries have a separate destination. Writes block only export.
    [ Fact( DisplayName = "The proofing palette opens each editor once and checks both word scopes at invocation" ) ]
    public async Task OpensEditors()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( factory, session );
        ProofingSession? current = null;
        var writing = false;
        string? unavailable = null;
        ProofingSettingsCommands commands = new( () => current, () => writing, () => unavailable, key => "sr " + key );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        List<string> opened = [];
        ProofingEditors editors = new( () => OpenEditor( "proof-options" ),
            () => OpenEditor( "proof-rules" ),
            () => OpenEditor( "autocorrect-list" ),
            () => OpenEditor( "autocorrect-options" ),
            () => OpenEditor( "manage-languages" ),
            () => OpenEditor( "manage-dictionaries" ),
            () => OpenEditor( "import-dictionary" ),
            () => OpenEditor( "export-dictionary" ),
            OpenEditor,
            () => OpenEditor( "manage-ignore" ) );
        var ids = commands.Register( router, editors, () => throw new InvalidOperationException() );
        Assert.True( ids is [ "proof-options", "proof-live", "proof-rules", "autocorrect-list", "autocorrect-options", "manage-languages", "manage-dictionaries", "import-dictionary", "export-dictionary", "add-project-word", "add-personal-word", "manage-ignore" ] );
        var definitions = ProofingSettingsCommands.Preferences.Concat( ProofingSettingsCommands.Files ).Concat( ProofingSettingsCommands.Terms ).Concat( ProofingSettingsCommands.Exceptions );
        Assert.True( ids.SequenceEqual( definitions.Select( command => command.Id ) ) );
        Assert.True( !router.HasHandler( "add-other-word" ) && !router.HasHandler( "proof-options-extra" ) );
        Assert.True( ids.All( id => router.Unavailable( id ) == "sr WorkspaceNotIncluded" ) );
        current = scope.Find<ProofingSession>();
        Assert.True( current!.CaptureProject() is null && ids.All( id => router.Unavailable( id ) == "sr OpenARevisionEPUBFirst" ) );
        session.SetBook( BookSide.Revision, ( await Open() ).Project.After! );
        writing = true;
        unavailable = "NoSelection";
        Assert.True( router.Unavailable( "import-dictionary" ) is null && await router.ExecuteAsync( "export-dictionary" ) == "sr WaitForTheCurrentFileWriteToFinish" );
        Assert.True( await router.ExecuteAsync( "add-personal-word" ) == unavailable && await router.ExecuteAsync( "add-project-word" ) == unavailable );
        Assert.True( opened.Count == 0 );
        writing = false;
        unavailable = null;
        var dialogs = ids.Where( id => id != "proof-live" ).ToArray();
        foreach ( var id in dialogs )
        {
            Assert.True( await router.ExecuteAsync( id ) is null );
        }

        Assert.True( opened.SequenceEqual( dialogs ) );
        return;
        Task OpenEditor( string id )
        {
            opened.Add( id );
            return Task.CompletedTask;
        }
    }

    // #284 (b491721d), #289 (99c234f5) and #648. Live toggles update the project once and invalidate older editor requests.
    [ Fact( DisplayName = "Live proofing clears the owning queue on disable and invalidates pending settings in every view" ) ]
    public async Task RetiresDisabledQueue()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await Open();
        using var first = new SessionScope<EditingSession>( factory, session );
        using var other = new SessionScope<EditingSession>( factory, session );
        var view = first.Find<ProofingSession>()!;
        var peer = other.Find<ProofingSession>()!;
        var settings = session.Workspace.Proofing;
        var stale = view.CaptureProject()!;
        var pending = peer.CaptureProject()!;
        Assert.True( stale.IsCurrent() && pending.IsCurrent() && !settings.Live );
        var clears = 0;
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ProofingSettingsCommands commands = new( () => view, () => false, () => null, key => key );
        commands.Register( router, new( Unexpected, Unexpected, Unexpected, Unexpected, Unexpected, Unexpected, Unexpected, Unexpected, _ => Unexpected(), Unexpected ), () => clears ++ );
        var version = session.ChangeVersion;
        Assert.True( await router.ExecuteAsync( "proof-live" ) is null && session.Workspace.Proofing == settings with
        {
            Live = true
        } );
        Assert.True( !stale.IsCurrent() && !pending.IsCurrent() && clears == 0 && session.ChangeVersion == version + 1 );
        Assert.True( await router.ExecuteAsync( "proof-live" ) is null && session.Workspace.Proofing == settings );
        Assert.True( session.ChangeVersion == version + 2 && clears == 1 && !session.CanUndo );
        var closing = view.CaptureProject()!;
        var open = peer.CaptureProject()!;
        first.Dispose();
        Assert.True( !closing.IsCurrent() && open.IsCurrent() && await router.ExecuteAsync( "proof-live" ) == "OpenARevisionEPUBFirst" );
        session.SetBook( BookSide.Revision, ( await Open() ).Project.After! );
        Assert.True( !open.IsCurrent() && peer.CaptureProject()!.IsCurrent() );
    }
}
