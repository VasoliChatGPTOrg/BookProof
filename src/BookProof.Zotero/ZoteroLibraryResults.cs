using System.Globalization;

namespace Vipl.BookProof.Zotero;

/// <summary>The current Zotero result pages and the records chosen across searches, in selection order (#387).</summary>
public sealed class ZoteroLibraryResults
{
    private readonly OrderedDictionary<BibliographicKey, BibliographicItem> _shown = [];
    private readonly List<BibliographicItem> _chosen = [];
    private readonly HashSet<BibliographicKey> _chosenKeys = [];

    public IReadOnlyList<BibliographicItem> Shown => _shown.Values;

    public IReadOnlyList<BibliographicItem> Chosen => _chosen;

    public int? NextStart { get; private set; }
    public string Status { get; private set; } = "";

    /// <summary>Where the page that could not be read from Zotero starts. A refused key is not sent again, so its page is not offered.</summary>
    public int? RetryStart { get; private set; }

    public bool IsChosen( BibliographicKey key ) => _chosenKeys.Contains( key );

    /// <summary>Offsets count every row consumed from the provider, including skipped and duplicate records.</summary>
    public void Show( ReferenceReading reading )
    {
        var page = reading.Page;
        if ( page.Start == 0 )
        {
            _shown.Clear();
        }
        foreach ( var item in page.Items )
        {
            _shown.TryAdd( item.Key, item );
        }

        var next = ( long ) page.Start + page.Items.Length + page.Skipped;
        NextStart = next > page.Start && next < page.Total ? ( int ) next : null;
        RetryStart = reading.Offline && reading.Status != ReferenceProviderStatus.Unauthorized ? page.Start : null;
        Status = Describe( reading, _shown.Count, Math.Max( _shown.Count, page.Total ) );
    }

    /// <summary>Only visible records can be deselected. A later search leaves other choices intact.</summary>
    public void Choose( IReadOnlyList<BibliographicItem> selected )
    {
        var keys = selected.Select( item => item.Key ).ToHashSet();
        _chosen.RemoveAll( item => _shown.ContainsKey( item.Key ) && !keys.Contains( item.Key ) );
        _chosenKeys.Clear();
        _chosenKeys.UnionWith( _chosen.Select( item => item.Key ) );
        foreach ( var item in selected )
        {
            if ( _shown.ContainsKey( item.Key ) && _chosenKeys.Add( item.Key ) )
            {
                _chosen.Add( item );
            }
        }
    }

    private string Describe( ReferenceReading reading, int shown, int total )
    {
        var empty = shown == 0 && NextStart is null;
        if ( !reading.Offline )
            return empty ? ZoteroUiText.ZoteroLibraryEmpty : Format( ZoteroUiText.ZoteroLibraryShowing );
        if ( reading.Status is not ( ReferenceProviderStatus.Unauthorized or ReferenceProviderStatus.Throttled ) )
            return empty ? ZoteroUiText.ZoteroLibraryOfflineEmpty : Format( ZoteroUiText.ZoteroLibraryOffline );
        return empty
            ? ZoteroUiText.ZoteroLibraryNoRememberedMatch
            : Format( reading.Status == ReferenceProviderStatus.Throttled ? ZoteroUiText.ZoteroLibraryThrottled : ZoteroUiText.ZoteroLibraryRefused );

        string Format( string template ) => string.Format( CultureInfo.CurrentCulture, template, shown, total );
    }
}
