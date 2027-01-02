using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>
/// The assistant commands of the V18 design. This version has no assistant, so each command says so and starts nothing (#709).
/// #725 connects them; the permissions of a book are already kept by <see cref="AssistantAccess"/>.
/// </summary>
public static class AssistantCommands
{
    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( "assistant-connect", nameof( ShellText.AssistantConnect ), "sparkle" ),
        ( "assistant-permissions", nameof( ShellText.AssistantPermissions ), "lock" ),
        ( "assistant-activity", nameof( ShellText.AssistantActivity ), "history" )
    ];

    public static ImmutableArray<string> Register<T>( CommandRegistry<T> router )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        foreach ( var command in Definitions )
        {
            router.Register( command.Id, () =>
            {
            }, () => ShellText.AssistantNotAvailable );
        }
    } );
}
