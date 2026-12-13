using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings.Navigation;

/// <summary>Previous and Next act on the rows the user can see, including the selected audit scope.</summary>
public sealed class ProblemNavigationCommands( Func<ProblemList> displayed, Func<FindingsSnapshot, bool> isCurrent, Func<string, string> text )
{
    public const string Previous = "problem-previous";
    public const string Next = "problem-next";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Previous, "PreviousValidationProblem", "previous" ),
        ( Next, "NextValidationProblem", "next" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<int, Task> step ) where T : ICommandDeclaration =>
        router.RegisterGroup( () =>
        {
            router.Register( Previous, () => step( - 1 ), Unavailable );
            router.Register( Next, () => step( 1 ), Unavailable );
        } );

    private string? Unavailable()
    {
        var rows = displayed();
        if ( !rows.HasNavigableRows )
            return text( rows.AccessibilityOnly ? "NoAccessibilityProblemsListed" : "NoValidationProblemsListed" );

        // Publication can precede a panel refresh. The new snapshot cannot vouch for the old list.
        if ( rows.NavigationSnapshot is { } snapshot && isCurrent( snapshot ) )
            return null;
        return text( rows.AccessibilityOnly ? "AccessibilityFindingsStale" : "ValidationProblemIsStaleRunValidationAndSelectThe" );
    }
}
