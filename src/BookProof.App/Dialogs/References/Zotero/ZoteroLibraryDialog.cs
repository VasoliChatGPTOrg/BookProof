namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Searches and browses the libraries of the connected sources and returns the records the reader explicitly chose. Typing
/// starts one search after a pause, a newer request replaces an older one, and nothing in the project changes until
/// the dialog is confirmed. Records come only from the provider or from what it returned earlier, marked offline.
/// </summary>
internal sealed class ZoteroLibraryDialog : StudioDialog, IDisposable
{
    /// <summary>How long typing must pause before the library is searched.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds( 250 );

    private readonly IReadOnlyList<ReferenceSourceLibrary> _libraries;
    private readonly IReadOnlySet<BibliographicKey> _inProject;
    private readonly ComboBox _library;
    private readonly ComboBox _collection;
    private readonly TextBox _search;
    private readonly ListBox _records;
    private readonly TextBlock _status = WrappedText( "" );
    private readonly Button _more;
    private readonly Button _add;
    private readonly List<BibliographicItem> _shown = [];
    private readonly List<BibliographicItem> _chosen = [];
    private readonly LatestOperation _requests = new();
    private bool _showing;
    private int _total;

    /// <summary>The read that is running or last ran; the list shows its records when it ends unless a newer one replaced it.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// A dialog over <paramref name="libraries"/>, which name their source when more than one source is connected, so
    /// the reader's own library read from Zotero Desktop and from the web API stay two choices.
    /// </summary>
    internal ZoteroLibraryDialog( IReadOnlyList<ReferenceSourceLibrary> libraries, IReadOnlySet<BibliographicKey> inProject )
    {
        _libraries = libraries;
        _inProject = inProject;
        Title = UiText.RibbonZoteroLibrary;
        Classes.Add( StudioClasses.PresentationDialog );
        var named = libraries.Select( library => library.Source ).Distinct().Count() > 1;
        DialogOption<int>[] scopes = [ .. libraries.Select( ( library, index ) =>
            new DialogOption<int>( index, named ? UiText.Format( ZoteroUiText.ZoteroLibrarySourceName, library.Library.Name, SourceName( library.Source ) ) : library.Library.Name ) ) ];
        _library = ChoiceField( "ZoteroLibraryScope", scopes, 0, ZoteroUiText.ZoteroLibraryScope );
        _collection = ChoiceField( "ZoteroLibraryCollection", [ new DialogOption<string?>( null, ZoteroUiText.ZoteroAllItems ) ], null, ZoteroUiText.ZoteroLibraryCollection );
        _search = TextField( "ZoteroLibrarySearch", "", ZoteroUiText.ZoteroLibrarySearch );
        _search.PlaceholderText = ZoteroUiText.ZoteroLibrarySearch;
        _records = Register( "ZoteroLibraryRecords", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        }, ReferenceUiText.CitationLinkRecords );
        Register( "ZoteroLibraryStatus", _status );
        _more = ActionButton( "ZoteroLibraryMore", ZoteroUiText.ZoteroLoadMore, () => Load( false, true ) );
        _add = Register( "ZoteroLibraryAdd", PrimaryButton( ZoteroUiText.ZoteroAddToProject, () => _chosen.ToArray() ) );
        Content = PreviewForm( [ DialogTitle( Title ), Pair( ZoteroUiText.ZoteroLibraryScope, _library, ZoteroUiText.ZoteroLibraryCollection, _collection ), _search, _status ], _add, _records, _more );

        _library.SelectionChanged += ( _, _ ) => Loading = ChangeLibraryAsync();
        _collection.SelectionChanged += ( _, _ ) => Load( false, false );
        _search.TextChanged += ( _, _ ) => Load( true, false );
        _records.SelectionChanged += ( _, _ ) => Choose();
        Opened += ( _, _ ) => Loading = ChangeLibraryAsync();
        Update();
    }

    /// <summary>Closing cancels the request in progress.</summary>
    public void Dispose() => _requests.Dispose();

    private static string SourceName( ZoteroSource source ) => source == ZoteroSource.Desktop ? ZoteroUiText.ZoteroDesktopSource : ZoteroUiText.ZoteroWebSource;

    private ReferenceSourceLibrary Source => _libraries[ ( ( DialogOption<int> ) _library.SelectedItem! ).Value ];

    /// <summary>Reads the collections of the chosen library, then its records; a library that cannot be read keeps only All items.</summary>
    private async Task ChangeLibraryAsync()
    {
        var token = Replace();
        var source = Source;
        ImmutableArray<ReferenceCollection> collections = [];
        try
        {
            collections = await Task.Run( () => source.Reader.Provider.CollectionsAsync( source.Library.Id, token ), token );
        }
        catch ( Exception error ) when ( error is ReferenceProviderException or OperationCanceledException )
        {
            if ( token.IsCancellationRequested )
                return;
        }

        _showing = true;
        DialogOption<string?>[] choices = [ new( null, ZoteroUiText.ZoteroAllItems ), .. collections.Select( collection => new DialogOption<string?>( collection.Key, collection.Name ) ) ];
        _collection.ItemsSource = choices;
        _collection.SelectedIndex = 0;
        _showing = false;
        await LoadAsync( false, false, token );
    }

    private void Load( bool typed, bool append )
    {
        if ( !_showing )
        {
            Loading = LoadAsync( typed, append, Replace() );
        }
    }

    /// <summary>Cancels the request in progress and returns the token of the one that replaces it.</summary>
    private CancellationToken Replace() => _requests.Begin().Token;

    private async Task LoadAsync( bool typed, bool append, CancellationToken token )
    {
        try
        {
            if ( typed )
            {
                await Task.Delay( SearchDelay, token );
            }

            var source = Source;
            var query = new ReferenceQuery( source.Library.Id, ( _collection.SelectedItem as DialogOption<string?> )?.Value, _search.Text, append ? _shown.Count : 0 );
            var reading = await Task.Run( () => source.Reader.ReadAsync( query, token ), token );
            if ( token.IsCancellationRequested )
                return;
            Show( reading, append );
        }
        catch ( OperationCanceledException )
        {
        }
    }

    private void Show( ReferenceReading reading, bool append )
    {
        if ( !append )
        {
            _shown.Clear();
        }

        _shown.AddRange( reading.Page.Items.Where( item => _shown.All( shown => shown.Key != item.Key ) ) );
        _total = Math.Max( reading.Page.Total, _shown.Count );
        _showing = true;
        var rows = _shown.Select( item => new ViewChoice<BibliographicItem>( item, Describe( item ) ) ).ToArray();
        _records.ItemsSource = rows;
        foreach ( var row in rows.Where( row => _chosen.Any( chosen => chosen.Key == row.Value.Key ) ) )
        {
            _records.SelectedItems!.Add( row );
        }

        _showing = false;
        _status.Text = Describe( reading, _shown.Count, _total );
        Update();
    }

    /// <summary>How many records are shown and, when the source could not be read, why only records read earlier are.</summary>
    private static string Describe( ReferenceReading reading, int shown, int total )
    {
        if ( !reading.Offline )
            return shown == 0 ? ZoteroUiText.ZoteroLibraryEmpty : UiText.Format( ZoteroUiText.ZoteroLibraryShowing, shown, total );
        if ( reading.Status is not ( ReferenceProviderStatus.Unauthorized or ReferenceProviderStatus.Throttled ) )
            return shown == 0 ? ZoteroUiText.ZoteroLibraryOfflineEmpty : UiText.Format( ZoteroUiText.ZoteroLibraryOffline, shown, total );
        return shown == 0
            ? ZoteroUiText.ZoteroLibraryNoRememberedMatch
            : UiText.Format( reading.Status == ReferenceProviderStatus.Throttled ? ZoteroUiText.ZoteroLibraryThrottled : ZoteroUiText.ZoteroLibraryRefused, shown, total );
    }

    /// <summary>Type, creators, date, title and edition, then whether the record is already in the project.</summary>
    private string Describe( BibliographicItem item )
    {
        var text = UiText.Format( UiText.TwoPartDetail, CitationRecordText.Describe( item ), item.Metadata.Type ?? "" );
        return _inProject.Contains( item.Key ) ? UiText.Format( ZoteroUiText.ZoteroRecordInProject, text ) : text;
    }

    /// <summary>Keeps the chosen records in the order they were chosen, across searches that no longer show them.</summary>
    private void Choose()
    {
        if ( _showing )
            return;
        var selected = _records.SelectedItems?.OfType<ViewChoice<BibliographicItem>>().Select( row => row.Value ).ToArray() ?? [];
        _chosen.RemoveAll( chosen => _shown.Any( shown => shown.Key == chosen.Key ) && selected.All( item => item.Key != chosen.Key ) );
        _chosen.AddRange( selected.Where( item => _chosen.All( chosen => chosen.Key != item.Key ) ) );
        Update();
    }

    private void Update()
    {
        _add.IsEnabled = _chosen.Count > 0;
        _add.Content = _chosen.Count > 0 ? UiText.Format( ZoteroUiText.ZoteroAddCountToProject, _chosen.Count ) : ZoteroUiText.ZoteroAddToProject;
        _more.IsEnabled = _shown.Count < _total;
    }
}
