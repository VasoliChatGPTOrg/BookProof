using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>What the reader searched for and how. It runs again on the book as it is then, so its results are never out of date.</summary>
public sealed record KeptSearch( FindScope Scope, bool Rendered, SourceSearchOptions Settings, string Query );

/// <summary>Saves the search that the Find panel shows and returns to a saved one (#709).</summary>
public sealed class KeptSearchCommands( Func<FindSession?> current, Func<KeptSearch?> shown )
{
    public const string Keep = "find-keep";
    public const string Kept = "find-kept";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Keep, nameof( NavigationText.FindSaveSearch ), "pin" ),
        ( Kept, nameof( NavigationText.FindSavedSearches ), "search" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Action keep, Func<Task> choose )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Keep, keep, KeepUnavailable );
        router.Register( Kept, choose, CommandExecutionMode.Picker, KeptUnavailable );
    } );

    private string? KeepUnavailable()
    {
        if ( current() is not { } find )
            return NavigationText.FindNotIncluded;
        if ( shown() is not { } search )
            return NavigationText.SelectASearchTargetAndEnterText;
        return find.Kept.Contains( search ) ? NavigationText.FindSearchAlreadySaved : null;
    }

    private string? KeptUnavailable()
    {
        if ( current() is not { } find )
            return NavigationText.FindNotIncluded;
        return find.Kept.IsEmpty ? NavigationText.FindNoSavedSearches : null;
    }
}
