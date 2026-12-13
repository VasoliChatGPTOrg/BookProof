using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation;

/// <summary>Find panel commands use the shared router and always act on the current view.</summary>
public sealed class FindCommands( Func<FindSession?> current, Func<string, string> text )
{
    public const string Focus = "find";
    public const string Run = "find-run";
    public const string Next = "find-next";
    public const string Previous = "find-previous";
    public const string Selected = "find-selected";
    public const string Replace = "replace";
    public const string ReplaceAll = "replace-all";
    public const string Undo = "undo-replacement";

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router,
        Func<Task> focus,
        Func<Task> run,
        Func<int, Task> move,
        Func<Task> select,
        Func<bool, Task> preview,
        Func<Task> afterUndo ) where T : ICommandDeclaration =>
        router.RegisterGroup( () =>
        {
            router.Register( Focus, focus, Unavailable );
            router.Register( Run, run, Unavailable );
            router.Register( Next, () => move( 1 ), Unavailable );
            router.Register( Previous, () => move( - 1 ), Unavailable );
            router.Register( Selected, select, Unavailable );
            router.Register( Replace, () => preview( false ), Unavailable );
            router.Register( ReplaceAll, () => preview( true ), Unavailable );
            router.RegisterContentGroup( () => router.Register( Undo, () => UndoAsync( afterUndo ), UndoUnavailable ) );
        } );

    private string? Unavailable() => current() is null ? text( "FindNotIncluded" ) : null;

    private string? UndoUnavailable() => current() switch
    {
        null => text( "FindNotIncluded" ),
        { CanUndo: false } => text( "NoReplacementToUndo" ),
        _ => null
    };

    private async Task UndoAsync( Func<Task> afterUndo )
    {
        if ( current()?.UndoReplacement() == true )
        {
            await afterUndo();
        }
    }
}
