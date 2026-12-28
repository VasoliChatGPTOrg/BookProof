using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>What Search Everywhere asks of the workspace that opens it.</summary>
public interface ISearchEverywhereHost : IPlaceNavigationHost
{
    bool Closed { get; }

    bool CommandExecuting { get; }

    IReadOnlyList<CommandMatch> SearchCommands( string query );

    Task<T> ShowAsync<T>( DialogView view );

    /// <summary>Whether the command cannot run now; the host has then shown its reason.</summary>
    bool CommandRefused( string id );

    Task ExecuteAsync( string id );

    void FocusSource();
}

/// <summary>
/// Opens Search Everywhere on a category: the command-search shortcuts open Actions, double Shift and the top search open
/// All. A chosen command runs; a chosen place opens where it was found.
/// </summary>
public sealed class SearchEverywhereWorkflow( ISearchEverywhereHost host, SearchGroups? places, ImmutableArray<SearchCategory> categories )
{
    public string? CategoryKeyPrefix { get; init; }

    /// <summary>The palette while it is open.</summary>
    public SearchPalette? Palette { get; private set; }

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        router.Register( SearchShortcuts.Commands, () => ShowAsync( SearchCategory.Actions ), CommandExecutionMode.Picker );
        router.Register( SearchShortcuts.Everywhere, () => ShowAsync( SearchCategory.All ), CommandExecutionMode.Picker );
    }

    public async Task ShowAsync( SearchCategory category )
    {
        if ( host.CommandExecuting || Palette is not null )
            return;
        var navigation = places is null ? null : new PlaceNavigation( host, places );
        object? choice;
        try
        {
            Palette = new( host.SearchCommands, navigation is null ? null : navigation.SearchAsync, category, categories );
            if ( CategoryKeyPrefix is not null )
            {
                Palette.DescribeCategoryKeys( CategoryKeyPrefix );
            }
            choice = await host.ShowAsync<object?>( Palette );
        }
        finally
        {
            Palette = null;
        }

        if ( host.Closed )
            return;
        switch ( choice )
        {
            case PlaceMatch place when navigation is not null:
                await navigation.OpenAsync( place );
                break;
            case string command when !host.CommandRefused( command ):
                await host.ExecuteAsync( command );
                if ( command is "view-code" or "view-split" )
                {
                    host.FocusSource();
                }
                break;
        }
    }
}
