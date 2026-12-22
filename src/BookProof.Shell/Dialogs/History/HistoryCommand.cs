using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>A history choice belongs to the session, revision and active draft that produced the overview.</summary>
public sealed class HistoryCommand( Func<EditingSession?> current, Func<SourceBuffer?> active,
    Func<HistoryOverview, Task<HistoryDirection?>> prompt, Func<bool, Task> step, Action<string> report )
{
    private const string Command = "history";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [ ( Command, "History", "history" ) ];

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration => router.Register( Command, ShowAsync, Unavailable );

    private string? Unavailable() => current()?.Project.After is null ? ControlsText.OpenARevisionEPUBFirst : null;

    private async Task ShowAsync()
    {
        if ( current() is not { } session )
            return;
        var version = session.ChangeVersion;
        var buffer = active();
        var choice = await prompt( session.CaptureHistory( buffer ) );
        if ( choice is null )
            return;
        if ( !ReferenceEquals( current(), session ) || session.ChangeVersion != version || !ReferenceEquals( active(), buffer ) )
        {
            report( ShellText.HistoryContextChanged );
            return;
        }
        await step( choice == HistoryDirection.Redo );
    }
}
