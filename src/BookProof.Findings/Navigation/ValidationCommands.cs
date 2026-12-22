using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings.Navigation;

/// <summary>Applies profile changes to the revision for which the editor was opened.</summary>
public sealed class ValidationCommands( Func<EditingSession> current, Func<ValidationProfile, Task<ValidationProfile?>> edit, Func<Task> refresh )
{
    private const string Validate = "validation";
    private const string Profile = "validation-profile";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Checks { get; } = [ ( Validate, "ValidateCommittedRevision", "validation" ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Profiles { get; } = [ ( Profile, "EditValidationProfile", "settings" ) ];

    public void Register<T>( CommandRegistry<T> router, Func<Task> validate, Func<string?> revisionUnavailable ) where T : ICommandDeclaration
    {
        router.Register( Validate, validate );
        router.Register( [ "validation-epub2", "validation-epub3" ], SelectRulesetAsync, _ => revisionUnavailable() );
        router.Register( Profile, EditAsync, () => current().Project.After is null ? FindingsText.OpenARevisionToValidateIt : null );
    }

    private Task SelectRulesetAsync( string id )
    {
        var session = current();
        var ruleset = id == "validation-epub2" ? EpubRuleset.Epub2 : EpubRuleset.Epub3;
        return ApplyAsync( session, session.Project.Profile with
        {
            Ruleset = ruleset
        } );
    }

    private async Task EditAsync()
    {
        var session = current();
        var revision = session.Project.After;
        var profile = session.Project.Profile;
        var changed = await edit( profile with
        {
            Ruleset = EpubRuleset.Custom
        } );
        if ( changed is null || !ReferenceEquals( session, current() ) || !ReferenceEquals( revision, session.Project.After ) ||
            !ReferenceEquals( profile, session.Project.Profile ) )
            return;
        await ApplyAsync( session, changed );
    }

    private Task ApplyAsync( EditingSession session, ValidationProfile changed )
    {
        if ( changed.ToJson() == session.Project.Profile.ToJson() )
            return Task.CompletedTask;
        session.ChangeValidationProfile( changed );
        return refresh();
    }
}
