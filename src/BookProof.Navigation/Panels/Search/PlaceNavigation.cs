using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

public delegate IAsyncEnumerable<PlaceMatch> SearchGroups( EditingSession session, SearchRequest request, SearchCategory category, int limit, CancellationToken ct );

public interface ISearchResultHost
{
    int DelayMilliseconds { get; }
    IEnumerable<TextChange> Changes { get; }

    Task FocusChangesAsync();

    void SelectChange( TextChange change );

    Task OpenMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? books );

    /// <summary>The message for a failed operation, or null for a cancellation, which is not reported.</summary>
    string? Failure( Exception exception, string operation, string? context = null );

    void Report( string message );
}

public interface IPlaceNavigationHost : ISearchResultHost
{
    EditingSession? AvailableSession { get; }

    void ClearChangeQuery();

    Task OpenLocationAsync( DocumentLocation location, Func<bool> current );
}

/// <summary>One palette searches and opens places only in the document that supplied its groups.</summary>
public sealed class PlaceNavigation( IPlaceNavigationHost host, SearchGroups groups )
{
    private readonly EditingSession? _owner = host.AvailableSession;

    public async Task<IReadOnlyList<PlaceMatch>> SearchAsync( string query, SearchCategory category, CancellationToken ct )
    {
        await Task.Delay( host.DelayMilliseconds, ct );
        if ( _owner is null || !ReferenceEquals( host.AvailableSession, _owner ) )
            return [];
        var limit = category == SearchCategory.All ? SearchEverywhere.GroupPreviewLimit : SearchEverywhere.GroupLimit;
        SearchRequest request = new( _owner.Workspace.ActiveSide, null, false, FindScope.LoadedBooks, true, new(), query );
        List<PlaceMatch> results = [];
        try
        {
            await foreach ( var match in groups( _owner, request, category, limit, ct ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( !ReferenceEquals( host.AvailableSession, _owner ) )
                    return [];
                results.Add( match );
            }
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            ct.ThrowIfCancellationRequested();
            if ( ReferenceEquals( host.AvailableSession, _owner ) && host.Failure( error, NavigationText.SearchEverywhere, NavigationText.SearchFailed ) is { } message )
            {
                host.Report( message );
            }
        }
        return ReferenceEquals( host.AvailableSession, _owner ) ? results : [];
    }

    public async Task OpenAsync( PlaceMatch place )
    {
        if ( !Current() )
        {
            host.Report( NavigationText.SearchEverywherePlaceUnavailable );
            return;
        }

        switch ( place.Target )
        {
            case SourceSearchMatch hit:
                await host.OpenMatchAsync( hit, place.SearchedBooks );
                break;
            case DocumentLocation location when _owner!.BookFor( location.Side )?.Resources.ContainsKey( location.Path ) == true:
                await host.OpenLocationAsync( location, Current );
                break;
            case TextChange change:
                await OpenChangeAsync( host, change, Current, () => host.Report( NavigationText.SearchEverywhereChangeHidden ), host.ClearChangeQuery );
                break;
            default:
                host.Report( NavigationText.SearchEverywherePlaceUnavailable );
                break;
        }
        return;

        bool Current() => _owner is not null && ReferenceEquals( host.AvailableSession, _owner ) && place.CanOpen?.Invoke( _owner ) != false;
    }

    internal static async Task OpenChangeAsync( ISearchResultHost host, TextChange change, Func<bool> current, Action hidden, Action? clearQuery = null )
    {
        if ( clearQuery is not null && Listed() is null )
        {
            clearQuery();
        }
        if ( !current() )
            return;
        if ( Listed() is null )
        {
            hidden();
            return;
        }
        await host.FocusChangesAsync();
        if ( !current() )
            return;
        if ( Listed() is { } visible )
        {
            host.SelectChange( visible );
        }
        else
        {
            hidden();
        }
        return;

        TextChange? Listed() => host.Changes.FirstOrDefault( listed => listed.Fingerprint == change.Fingerprint );
    }
}
