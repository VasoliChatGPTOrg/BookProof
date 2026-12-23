using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// Chooses the project's citation style and locale from the bundled CSL styles or a local CSL file, with a preview of the book's
/// citations and bibliography in that style. Previews run off the UI thread, a newer one replaces an older one, and nothing in the
/// project or the book changes until the dialog is confirmed; confirming returns only the choice.
/// </summary>
public sealed class CitationStyleDialog : DialogView
{
    private readonly CitationStyleOptions _options;
    private readonly Func<Visual, CancellationToken, Task<ImmutableArray<byte>?>> _readStyleFile;
    // Session: kept, the dialog is modal and cancels it when it closes.
    private readonly LatestOperation _previews = new();
    // Session: kept, the dialog is modal and cancels it when it closes.
    private readonly LatestOperation _imports = new();
    private readonly TextBox _search;
    private readonly ListBox _list;
    private readonly ComboBox _locale;
    private readonly TextBlock _details = WrappedText( "" );
    private readonly TextBlock _problem = WrappedText( "" );
    private readonly TextBlock _citationsHeading = WrappedText( "" );
    private readonly TextBlock _citationText = WrappedText( "" );
    private readonly TextBlock _bibliographyText = WrappedText( "" );
    private readonly TextBlock _findings = WrappedText( "" );
    private readonly Button _use;
    private bool _showing;
    private bool _disposed;

    /// <summary>The preview that is rendering or last rendered.</summary>
    public Task Previewing { get; private set; } = Task.CompletedTask;

    /// <summary>The style file import that is running or last ran.</summary>
    public Task Importing { get; private set; } = Task.CompletedTask;

    public CitationStyleDialog( string title, CitationStyleOptions options, Func<Visual, CancellationToken, Task<ImmutableArray<byte>?>> readStyleFile )
    {
        _options = options;
        _readStyleFile = readStyleFile;

        Title = title;
        Classes.Add( StudioClasses.CitationStyleDialog );
        _search = Forms.TextField( "CitationStyleSearch", "", ReferenceUiText.CitationStyleSearch );
        _search.PlaceholderText = ReferenceUiText.CitationStyleSearch;
        _list = Forms.Register( "CitationStyleList",
            new ListBox
            {
                Classes = { StudioClasses.CitationStyleList },
                ItemTemplate = new FuncDataTemplate<ViewChoice<CitationStyleOption>?>( ( row, _ ) => WrappedText( row?.Caption ?? "" ) )
            },
            ReferenceUiText.CitationStyleList );
        var import = Forms.ActionButton( "CitationStyleImport", ReferenceUiText.CitationStyleImport, () => Importing = ImportAsync() );
        _locale = Forms.ChoiceField( "CitationStyleLocale", LocaleOptions(), options.Locale, ReferenceUiText.CitationStyleLocale );
        Forms.Register( "CitationStyleDetails", _details );
        Forms.Register( "CitationStyleProblem", _problem );
        Forms.Register( "CitationStylePreviewCitations", _citationText );
        Forms.Register( "CitationStylePreviewBibliography", _bibliographyText );
        Forms.Register( "CitationStyleFindings", _findings );
        _use = Forms.Register( "CitationStyleUse", Forms.PrimaryButton( ReferenceUiText.CitationStyleUse, Choice ) );

        var choices = FormFields( _search, _list, import, new TextBlock
        {
            Text = ReferenceUiText.CitationStyleLocale
        }, _locale, _details, _problem );
        var preview = new ScrollViewer
        {
            Classes = { StudioClasses.DialogScroll },
            Content = FormFields( DialogTitle( ControlsText.Preview ), _citationsHeading, _citationText,
                new TextBlock
                {
                    Text = ReferenceUiText.BibliographyLabel,
                    Classes = { StudioClasses.DialogTitle }
                },
                _bibliographyText,
                _findings )
        };
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.CitationStyleColumns }
        };
        columns.Children.Add( choices );
        Place( columns, preview, 0, 1 );
        Content = Forms.PreviewForm( [ DialogTitle( Title ) ], _use, columns );

        _search.TextChanged += ( _, _ ) => ShowStyles();
        _list.SelectionChanged += ( _, _ ) => Changed();
        _locale.SelectionChanged += ( _, _ ) => Changed();
        _problem.Text = options.Saved.Problem ?? "";
        ShowStyles();
    }

    /// <summary>Closing cancels the preview and the import in progress.</summary>
    protected override void Dispose( bool disposing )
    {
        if ( !_disposed )
        {
            _disposed = true;
            _previews.Dispose();
            _imports.Dispose();
        }

        base.Dispose( disposing );
    }

    private CitationStyleOption? Selected => ( _list.SelectedItem as ViewChoice<CitationStyleOption> )?.Value;

    private string? Locale => ( _locale.SelectedItem as DialogOption<string?> )?.Value;

    private CitationStyleChoice? Choice() => Selected is { } style ? new( style, Locale ) : null;

    private DialogOption<string?>[] LocaleOptions() =>
        [ new( null, ReferenceUiText.CitationStyleLocaleDefault ),
            .. _options.Locales.Select( locale => new DialogOption<string?>( locale, CitationStyleText.LocaleName( locale ) ) ) ];

    /// <summary>Lists the styles whose title or ID contains the search text, keeping the selection while it is listed.</summary>
    private void ShowStyles( CitationStyleOption? select = null )
    {
        if ( _disposed )
            return;
        var selected = select ?? Selected ?? _options.Saved.Option;
        var rows = _options.Search( _search.Text ).Select( style => new ViewChoice<CitationStyleOption>( style, _options.Caption( style ) ) ).ToArray();
        _showing = true;
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault( row => row.Value == selected );
        _showing = false;
        Changed();
    }

    private void Changed()
    {
        if ( _disposed || _showing )
            return;
        var choice = Choice();
        _use.IsEnabled = _options.CanChoose( choice );
        if ( choice is null )
        {
            _details.Text = _list.ItemCount == 0 ? ReferenceUiText.CitationStyleNoMatch : "";
            _citationsHeading.Text = ReferenceUiText.CitationStylePreviewChoose;
            ( _citationText.Text, _bibliographyText.Text, _findings.Text ) = ( "", "", "" );
            Previewing = Task.CompletedTask;
            return;
        }

        _details.Text = CitationStyleText.Details( choice.Option, _options.Saved );
        Previewing = _previews.RunAsync( ticket => PreviewAsync( choice, ticket ) );
    }

    private async Task PreviewAsync( CitationStyleChoice choice, LatestOperation.Ticket ticket )
    {
        CslRendering rendering;
        try
        {
            rendering = await Task.Run( () => _options.Preview.Render( choice, ticket.Token ), ticket.Token );
        }
        catch ( InvalidDataException error )
        {
            if ( ticket.IsCurrent )
            {
                ShowPreviewFailure( error.Message );
            }
            return;
        }
        if ( ticket.IsCurrent )
        {
            ShowPreview( rendering, choice.Option.Style.HasBibliography );
        }
    }

    private void ShowPreview( CslRendering rendering, bool hasBibliography )
    {
        var heading = _options.Preview.CitationCount > 0 ? ReferenceUiText.Format( ReferenceUiText.CitationStylePreviewCitations, rendering.Citations.Length, _options.Preview.CitationCount )
            : rendering.Bibliography.IsEmpty ? ReferenceUiText.CitationStylePreviewEmpty : ReferenceUiText.CitationStylePreviewLibrary;
        _citationsHeading.Text = _options.Preview.Unresolved > 0 ? heading + Environment.NewLine + ReferenceUiText.Format( ReferenceUiText.CitationsLeftOut, _options.Preview.Unresolved ) : heading;
        _citationText.Text = string.Join( Environment.NewLine, rendering.Citations.Select( citation => citation.Text ) );
        // An entry the style leaves empty, such as a kind of record its bibliography omits, is named among the findings instead.
        _bibliographyText.Text = hasBibliography
            ? string.Join( Environment.NewLine, rendering.Bibliography.Where( entry => entry.Text.Length > 0 ).Select( entry => entry.Text ) )
            : ReferenceUiText.CitationStylePreviewNoBibliography;
        _findings.Text = CitationStyleText.Findings( rendering.Findings );
    }

    private void ShowPreviewFailure( string message )
    {
        _citationsHeading.Text = ReferenceUiText.Format( ReferenceUiText.CitationStylePreviewFailed, message );
        ( _citationText.Text, _bibliographyText.Text, _findings.Text ) = ( "", "", "" );
    }

    /// <summary>
    /// Reads a CSL file the reader picks and adds it as an imported style when the processor accepts it; a dependent, malformed,
    /// oversized or unreadable file is reported with its reason and leaves the choices as they were.
    /// </summary>
    private Task ImportAsync() => _imports.RunAsync( async ticket =>
    {
        CitationStyleOption? imported;
        try
        {
            imported = await _readStyleFile( this, ticket.Token ) is { } bytes
                ? await Task.Run( () => CitationStyleCatalog.Import( bytes.AsMemory(), ticket.Token ), ticket.Token )
                : null;
        }
        catch ( Exception error ) when ( error is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            if ( ticket.IsCurrent )
            {
                _problem.Text = ReferenceUiText.Format( ReferenceUiText.CitationStyleImportFailed, FailureReason.Of( error ) );
            }
            return;
        }
        if ( imported is null || !ticket.IsCurrent )
            return;

        var selected = _options.Offer( imported );
        _problem.Text = "";
        _search.Text = "";
        ShowStyles( selected );
    } );
}
