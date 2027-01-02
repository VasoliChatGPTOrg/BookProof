using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Local privacy and activity remain available without a transport.</summary>
public static class AssistantCommands
{
    public const string Connect = "assistant-connect";
    public const string Activity = "assistant-activity";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Connect, nameof( ShellText.AssistantConnect ), "sparkle" ),
        ( "assistant-permissions", nameof( ShellText.AssistantPermissions ), "lock" ),
        ( Activity, nameof( ShellText.AssistantActivity ), "history" )
    ];

    public static ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<string, Task> run, Func<string, string?> unavailable )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        foreach ( var command in Definitions )
        {
            router.Register( command.Id, () => run( command.Id ), () => unavailable( command.Id ) );
        }
    } );
}
