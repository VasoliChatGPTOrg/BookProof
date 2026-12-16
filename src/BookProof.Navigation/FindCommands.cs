using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Navigation;

/// <summary>An editor can contribute preview and undo. A read-only host omits the entire group.</summary>
public sealed record FindReplacementActions( Func<bool, Task> Preview, Func<bool> CanUndo, Func<bool> Undo, Func<Task> AfterUndo );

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
        FindReplacementActions? editing = null ) where T : ICommandDeclaration =>
        router.RegisterGroup( () =>
        {
            router.Register( Focus, focus, Unavailable );
            router.Register( Run, run, Unavailable );
            router.Register( Next, () => move( 1 ), Unavailable );
            router.Register( Previous, () => move( - 1 ), Unavailable );
            router.Register( Selected, select, Unavailable );
            if ( editing is null )
                return;
            router.Register( Replace, () => editing.Preview( false ), Unavailable );
            router.Register( ReplaceAll, () => editing.Preview( true ), Unavailable );
            router.RegisterContentGroup( () => router.Register( Undo, () => UndoAsync( editing ), () => UndoUnavailable( editing ) ) );
        } );

    private string? Unavailable() => current() is null ? text( "FindNotIncluded" ) : null;

    private string? UndoUnavailable( FindReplacementActions editing ) =>
        Unavailable() ?? ( editing.CanUndo() ? null : text( "NoReplacementToUndo" ) );

    private static async Task UndoAsync( FindReplacementActions editing )
    {
        if ( editing.Undo() )
        {
            await editing.AfterUndo();
        }
    }
}
