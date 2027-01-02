using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Routing;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #709, "Keep unsupported actions visibly unavailable. Prototype AI … simulations must never report native success."
    [ Fact( DisplayName = "Assistant commands respect a host without a transport or an open book" ) ]
    public async Task ExplainsTheMissingAssistant()
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var registered = AssistantCommands.Register( router, _ => throw new InvalidOperationException(), _ => ShellText.AssistantNotAvailable );
        Assert.Equal( [ "assistant-connect", "assistant-permissions", "assistant-activity" ], registered );
        foreach ( var id in registered )
        {
            Assert.Equal( ShellText.AssistantNotAvailable, await router.ExecuteAsync( id ) );
        }
    }
}
