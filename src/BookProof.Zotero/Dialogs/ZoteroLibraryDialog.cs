using Avalonia.Controls;

namespace Vipl.BookProof.Zotero;

/// <summary>
/// Searches and browses the libraries of the connected sources and returns the records the reader explicitly chose. Typing
/// starts one search after a pause, a newer request replaces an older one, and nothing in the project changes until
/// the dialog is confirmed. Records come only from the provider or from what it returned earlier, marked offline.
/// </summary>
public sealed class ZoteroLibraryDialog : DialogView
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
    private readonly Button _again;
    private readonly Button _add;
    private readonly ZoteroLibraryResults _results = new();
    // Session: kept, the dialog is modal and cancels it when it closes.
    private readonly LatestOperation _requests = new();
    private string _searched = "";
    private bool _showing;
    private bool _pending;
    private bool _disposed;

    /// <summary>The read that is running or last ran; the list shows its records when it ends unless a newer one replaced it.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// A dialog over <paramref name="libraries"/>, which name their source when more than one source is connected, so
    /// the reader's own library read from Zotero Desktop and from the web API stay two choices.
    /// </summary>
    public ZoteroLibraryDialog( string title, IReadOnlyList<ReferenceSourceLibrary> libraries, IReadOnlySet<BibliographicKey> inProject )
    {
        _libraries = libraries;
        _inProject = inProject;
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var named = libraries.Select( library => library.Source ).Distinct().Count() > 1;
        DialogOption<int>[] scopes = [ .. libraries.Select( ( library, index ) =>
            new DialogOption<int>( index, named ? ErrorText.Format( ZoteroUiText.ZoteroLibrarySourceName, library.Library.Name, SourceName( library.Source ) ) : library.Library.Name ) ) ];
        _library = Forms.ChoiceField( "ZoteroLibraryScope", scopes, 0, ZoteroUiText.ZoteroLibraryScope );
        _collection = Forms.ChoiceField( "ZoteroLibraryCollection", [ new DialogOption<string?>( null, ZoteroUiText.ZoteroAllItems ) ], null, ZoteroUiText.ZoteroLibraryCollection );
        _search = Forms.TextField( "ZoteroLibrarySearch", "", ZoteroUiText.ZoteroLibrarySearch );
        _search.PlaceholderText = ZoteroUiText.ZoteroLibrarySearch;
        _records = Forms.Register( "ZoteroLibraryRecords", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        }, ReferenceUiText.CitationLinkRecords );
        Forms.Register( "ZoteroLibraryStatus", _status );
        _more = Forms.ActionButton( "ZoteroLibraryMore", ZoteroUiText.ZoteroLoadMore, () => Load( false, true ) );
        _again = Forms.ActionButton( "ZoteroLibraryCheck", ZoteroUiText.ZoteroCheckAgain, () => Loading = ReadAgainAsync() );
        _add = Forms.Register( "ZoteroLibraryAdd", Forms.PrimaryButton( ZoteroUiText.ZoteroAddToProject, () => _results.Chosen.ToArray() ) );
        Content = Forms.PreviewForm( [ DialogTitle( Title ), Pair( ZoteroUiText.ZoteroLibraryScope, _library, ZoteroUiText.ZoteroLibraryCollection, _collection ), _search, _status ], _add, _records, _again, _more );

        _library.SelectionChanged += ( _, _ ) => Loading = ChangeLibraryAsync();
        _collection.SelectionChanged += ( _, _ ) => Load( false, false );
        _search.TextChanged += ( _, _ ) => SearchChanged();
        _records.SelectionChanged += ( _, _ ) => Choose();
        Opened += ( _, _ ) => Loading = ChangeLibraryAsync();
        Update();
    }

    /// <summary>Avalonia can deliver queued text or selection events after the dialog closes.</summary>
    protected override void Dispose( bool disposing )
    {
        if ( !_disposed )
        {
            _disposed = true;
            _requests.Dispose();
        }

        base.Dispose( disposing );
    }

    private static string SourceName( ZoteroSource source ) => source == ZoteroSource.Desktop ? ZoteroUiText.ZoteroDesktopSource : ZoteroUiText.ZoteroWebSource;

    private ReferenceSourceLibrary Source => _libraries[ ( ( DialogOption<int> ) _library.SelectedItem! ).Value ];

    /// <summary>Reads the collections of the chosen library, then its records; a library that cannot be read keeps only All items.</summary>
    private async Task ChangeLibraryAsync()
    {
        if ( _disposed )
            return;
        var token = Replace();
        var collections = await CollectionsAsync( token );
        if ( token.IsCancellationRequested )
            return;
        ShowCollections( collections ?? [], null );
        await LoadAsync( false, 0, token );
    }

    /// <summary>Asks Zotero again for the page it did not give, and for the collections; the search, the collection and the chosen records stay.</summary>
    private async Task ReadAgainAsync()
    {
        if ( _disposed || _results.RetryStart is not { } start )
            return;
        var token = Replace();
        if ( await CollectionsAsync( token ) is { } collections && !token.IsCancellationRequested )
        {
            ShowCollections( collections, Collection );
        }
        if ( token.IsCancellationRequested )
            return;
        await LoadAsync( false, start, token );
        if ( !token.IsCancellationRequested && _results.RetryStart is null )
        {
            // The button that was pressed is gone.
            _search.Focus();
        }
    }

    private string? Collection => ( _collection.SelectedItem as DialogOption<string?> )?.Value;

    private void ShowCollections( ImmutableArray<ReferenceCollection> collections, string? chosen )
    {
        _showing = true;
        DialogOption<string?>[] choices = [ new( null, ZoteroUiText.ZoteroAllItems ), .. collections.Select( collection => new DialogOption<string?>( collection.Key, collection.Name ) ) ];
        _collection.ItemsSource = choices;
        _collection.SelectedIndex = Math.Max( 0, Array.FindIndex( choices, choice => choice.Value == chosen ) );
        _showing = false;
    }

    /// <summary>The collections of the chosen library, or null when it cannot be read or a newer request replaced this one.</summary>
    private async Task<ImmutableArray<ReferenceCollection>?> CollectionsAsync( CancellationToken token )
    {
        var source = Source;
        try
        {
            return await Task.Run( () => source.Reader.Provider.CollectionsAsync( source.Library.Id, token ), token );
        }
        catch ( Exception error ) when ( error is ReferenceProviderException or OperationCanceledException )
        {
            return null;
        }
    }

    /// <summary>A text box also reports its first, unchanged text after it opens. That report must not replace the read in progress.</summary>
    private void SearchChanged()
    {
        var text = _search.Text ?? "";
        if ( text == _searched )
            return;
        _searched = text;
        Load( true, false );
    }

    private void Load( bool typed, bool append )
    {
        if ( _disposed || _showing || append && ( _pending || _results.NextStart is null ) )
            return;
        Loading = LoadAsync( typed, append ? _results.NextStart.GetValueOrDefault() : 0, Replace() );
    }

    /// <summary>Cancels the request in progress and returns the token of the one that replaces it.</summary>
    private CancellationToken Replace()
    {
        _pending = true;
        _more.IsEnabled = false;
        return _requests.Begin().Token;
    }

    private async Task LoadAsync( bool typed, int start, CancellationToken token )
    {
        try
        {
            if ( typed )
            {
                await Task.Delay( SearchDelay, token );
            }

            var source = Source;
            var query = new ReferenceQuery( source.Library.Id, Collection, _search.Text, start );
            var reading = await Task.Run( () => source.Reader.ReadAsync( query, token ), token );
            if ( token.IsCancellationRequested )
                return;
            Show( reading );
        }
        catch ( OperationCanceledException )
        {
        }
    }

    private void Show( ReferenceReading reading )
    {
        _results.Show( reading );
        _pending = false;
        _showing = true;
        var rows = _results.Shown.Select( item => new ViewChoice<BibliographicItem>( item, Describe( item ) ) ).ToArray();
        _records.ItemsSource = rows;
        foreach ( var row in rows.Where( row => _results.IsChosen( row.Value.Key ) ) )
        {
            _records.SelectedItems!.Add( row );
        }

        _showing = false;
        _status.Text = _results.Status;
        Update();
    }

    /// <summary>Type, creators, date, title and edition, then whether the record is already in the project.</summary>
    private string Describe( BibliographicItem item )
    {
        var text = ErrorText.Format( ControlsText.TwoPartDetail, CitationRecordText.Describe( item ), item.Metadata.Type ?? "" );
        return _inProject.Contains( item.Key ) ? ErrorText.Format( ZoteroUiText.ZoteroRecordInProject, text ) : text;
    }

    /// <summary>Keeps the chosen records in the order they were chosen, across searches that no longer show them.</summary>
    private void Choose()
    {
        if ( _disposed || _showing )
            return;
        _results.Choose( _records.SelectedItems?.OfType<ViewChoice<BibliographicItem>>().Select( row => row.Value ).ToArray() ?? [] );
        Update();
    }

    private void Update()
    {
        _add.IsEnabled = _results.Chosen.Count > 0;
        _add.Content = _results.Chosen.Count > 0 ? ErrorText.Format( ZoteroUiText.ZoteroAddCountToProject, _results.Chosen.Count ) : ZoteroUiText.ZoteroAddToProject;
        _more.IsEnabled = !_pending && _results.NextStart is not null;
        _again.IsVisible = _results.RetryStart is not null;
    }
}
