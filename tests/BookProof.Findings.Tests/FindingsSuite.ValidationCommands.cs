using Vipl.BookProof.Core;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

public sealed partial class FindingsSuite
{
    // #681: the profile editor may outlive the revision or settings it was opened for.
    [ Theory ]
    [ InlineData( "session" ) ]
    [ InlineData( "revision" ) ]
    [ InlineData( "profile" ) ]
    public async Task StaleEditorCannotReplaceCurrentSettings( string change )
    {
        var session = await RegistrySession();
        var original = session;
        var other = await RegistrySession();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        TaskCompletionSource<ValidationProfile?> result = new( TaskCreationOptions.RunContinuationsAsynchronously );
        ValidationCommands commands = new( () => session, _ => result.Task, UnexpectedCall );
        commands.Register( router, UnexpectedCall, () => null );
        var pending = router.ExecuteAsync( "validation-profile" );
        Assert.False( pending.IsCompleted );
        switch ( change )
        {
            case "session":
                session = other;
                break;
            case "revision":
                session.SetBook( BookSide.Revision, other.Project.After! );
                break;
            case "profile":
                session.ChangeValidationProfile( session.Project.Profile with
                {
                    Ruleset = EpubRuleset.Epub2
                } );
                break;
        }
        var version = original.ChangeVersion;
        var profile = session.Project.Profile;
        result.SetResult( profile with
        {
            Ruleset = EpubRuleset.Custom
        } );
        Assert.Null( await pending );
        Assert.Same( profile, session.Project.Profile );
        Assert.Equal( version, original.ChangeVersion );
        return;

        static Task UnexpectedCall() => throw new InvalidOperationException();
    }

    // #681: selecting the same ruleset twice must not invalidate an already refreshed report.
    [ Fact ]
    public async Task RulesetChangesRefreshOnlyOnce()
    {
        var session = await RegistrySession();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var refreshes = 0;
        ValidationCommands commands = new( () => session, _ => throw new InvalidOperationException(), () =>
        {
            refreshes ++;
            return Task.CompletedTask;
        } );
        commands.Register( router, () => Task.CompletedTask, () => null );
        var epub2 = session.Project.Profile.Ruleset != EpubRuleset.Epub2;
        var command = epub2 ? "validation-epub2" : "validation-epub3";
        Assert.Null( await router.ExecuteAsync( command ) );
        var version = session.ChangeVersion;
        Assert.Null( await router.ExecuteAsync( command ) );
        Assert.Equal( epub2 ? EpubRuleset.Epub2 : EpubRuleset.Epub3, session.Project.Profile.Ruleset );
        Assert.Equal( version, session.ChangeVersion );
        Assert.Equal( 1, refreshes );
    }
}
