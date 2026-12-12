using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Chooses the project's citation style and locale from the bundled CSL styles or a local CSL file, with a preview of the book's
/// citations and bibliography in that style. Previews run off the UI thread, a newer one replaces an older one, and nothing in the
/// project or the book changes until the dialog is confirmed; confirming returns only the choice.
/// </summary>
internal sealed class CitationStyleDialog : StudioDialog, IDisposable
{
    /// <summary>The most processor findings the dialog lists; the count names the rest.</summary>
    private const int ShownFindings = 5;

    /// <summary>The length of an ISO 8601 date at the start of a style's info/updated value.</summary>
    private const int UpdatedDateLength = 10;

    private readonly List<CitationStyleOption> _styles;
    private readonly CitationStyleResolution _saved;
    private readonly string? _savedLocale;
    private readonly int _citations;
    private readonly int _unresolved;
    private readonly Func<CitationStyleChoice, CancellationToken, CslRendering> _render;
    private readonly Func<Window, CancellationToken, Task<ImmutableArray<byte>?>> _readStyleFile;
    private readonly LatestOperation _previews = new();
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

    /// <summary>The preview that is rendering or last rendered.</summary>
    internal Task Previewing { get; private set; } = Task.CompletedTask;

    /// <summary>The style file import that is running or last ran.</summary>
    internal Task Importing { get; private set; } = Task.CompletedTask;

    internal CitationStyleDialog( IReadOnlyList<CitationStyleOption> bundled,
        CitationStyleResolution saved,
        string? savedLocale,
        int citations,
        int unresolved,
        Func<CitationStyleChoice, CancellationToken, CslRendering> render,
        Func<Window, CancellationToken, Task<ImmutableArray<byte>?>> readStyleFile )
    {
        _saved = saved;
        _savedLocale = savedLocale;
        _citations = citations;
        _unresolved = unresolved;
        _render = render;
        _readStyleFile = readStyleFile;
        _styles = [ .. bundled ];
        if ( saved.Option is { Origin: CitationStyleOrigin.Imported } imported )
        {
            _styles.Add( imported );
        }

        Title = UiText.RibbonCitationStyle;
        Classes.Add( StudioClasses.CitationStyleDialog );
        _search = TextField( "CitationStyleSearch", "", ReferenceUiText.CitationStyleSearch );
        _search.PlaceholderText = ReferenceUiText.CitationStyleSearch;
        _list = Register( "CitationStyleList",
            new ListBox
            {
                Classes = { StudioClasses.CitationStyleList },
                ItemTemplate = new FuncDataTemplate<ViewChoice<CitationStyleOption>?>( ( row, _ ) => WrappedText( row?.Caption ?? "" ) )
            },
            ReferenceUiText.CitationStyleList );
        var import = ActionButton( "CitationStyleImport", ReferenceUiText.CitationStyleImport, () => Importing = ImportAsync() );
        _locale = ChoiceField( "CitationStyleLocale", LocaleOptions( savedLocale ), savedLocale, ReferenceUiText.CitationStyleLocale );
        Register( "CitationStyleDetails", _details );
        Register( "CitationStyleProblem", _problem );
        Register( "CitationStylePreviewCitations", _citationText );
        Register( "CitationStylePreviewBibliography", _bibliographyText );
        Register( "CitationStyleFindings", _findings );
        _use = Register( "CitationStyleUse", PrimaryButton( ReferenceUiText.CitationStyleUse, Choice ) );

        var choices = FormFields( _search, _list, import, new TextBlock
        {
            Text = ReferenceUiText.CitationStyleLocale
        }, _locale, _details, _problem );
        var preview = new ScrollViewer
        {
            Classes = { StudioClasses.DialogScroll },
            Content = FormFields( DialogTitle( ReferenceUiText.CitationStylePreview ), _citationsHeading, _citationText,
                new TextBlock
                {
                    Text = ReferenceUiText.CitationStylePreviewBibliography,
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
        Content = PreviewForm( [ DialogTitle( Title ) ], _use, columns );

        _search.TextChanged += ( _, _ ) => ShowStyles();
        _list.SelectionChanged += ( _, _ ) => Changed();
        _locale.SelectionChanged += ( _, _ ) => Changed();
        _problem.Text = saved.Problem ?? "";
        ShowStyles();
    }

    /// <summary>Closing cancels the preview and the import in progress.</summary>
    public void Dispose()
    {
        _previews.Dispose();
        _imports.Dispose();
    }

    private CitationStyleOption? Selected => ( _list.SelectedItem as ViewChoice<CitationStyleOption> )?.Value;

    private string? Locale => ( _locale.SelectedItem as DialogOption<string?> )?.Value;

    private CitationStyleChoice? Choice() => Selected is { } style ? new( style, Locale ) : null;

    private static DialogOption<string?>[] LocaleOptions( string? saved )
    {
        List<DialogOption<string?>> options = [ new( null, ReferenceUiText.CitationStyleLocaleDefault ), .. CitationStyleCatalog.Locales.Select( locale => new DialogOption<string?>( locale, LocaleName( locale ) ) ) ];
        if ( saved is not null && options.All( option => option.Value != saved ) )
        {
            options.Add( new( saved, saved ) );
        }
        return [ .. options ];
    }

    private static string LocaleName( string locale ) => locale switch
    {
        "en-US" => ReferenceUiText.CitationLocaleEnglishUnitedStates,
        "sr-Latn-RS" => ReferenceUiText.CitationLocaleSerbianLatin,
        "sr-Cyrl-RS" => ReferenceUiText.CitationLocaleSerbianCyrillic,
        _ => locale
    };

    /// <summary>Lists the styles whose title or ID contains the search text, keeping the selection while it is listed.</summary>
    private void ShowStyles( CitationStyleOption? select = null )
    {
        var selected = select ?? Selected ?? _saved.Option;
        var query = _search.Text?.Trim() ?? "";
        var rows = _styles
            .Where( style => query.Length == 0 || style.Title.Contains( query, StringComparison.CurrentCultureIgnoreCase ) || style.Id.Contains( query, StringComparison.OrdinalIgnoreCase ) )
            .Select( style => new ViewChoice<CitationStyleOption>( style, Caption( style ) ) )
            .ToArray();
        _showing = true;
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault( row => row.Value == selected );
        _showing = false;
        Changed();
    }

    private string Caption( CitationStyleOption style )
    {
        var title = style.Origin == CitationStyleOrigin.Imported ? UiText.Format( ReferenceUiText.CitationStyleImported, style.Title ) : style.Title;
        return style == _saved.Option ? UiText.Format( ReferenceUiText.CitationStyleProjectMarker, title ) : title;
    }

    private void Changed()
    {
        if ( _showing )
            return;
        var choice = Choice();
        _use.IsEnabled = choice is not null && ( choice.Option != _saved.Option || choice.Locale != _savedLocale || _saved.VersionChanged );
        if ( choice is null )
        {
            _details.Text = _list.ItemCount == 0 ? ReferenceUiText.CitationStyleNoMatch : "";
            _citationsHeading.Text = ReferenceUiText.CitationStylePreviewChoose;
            ( _citationText.Text, _bibliographyText.Text, _findings.Text ) = ( "", "", "" );
            Previewing = Task.CompletedTask;
            return;
        }

        var style = choice.Option.Style;
        _details.Text = UiText.Format( ReferenceUiText.CitationStyleDetails,
            choice.Option.Origin == CitationStyleOrigin.Bundled ? ReferenceUiText.CitationStyleOriginBundled : ReferenceUiText.CitationStyleOriginImported,
            FormatName( style.CitationFormat ),
            style.Updated is { Length: >= UpdatedDateLength } updated ? updated[ .. UpdatedDateLength ] : style.Updated ?? "" );
        if ( choice.Option == _saved.Option && _saved.VersionChanged )
        {
            _details.Text += Environment.NewLine + UiText.Format( ReferenceUiText.CitationStyleVersionChanged, _saved.Option.Style.Updated ?? "" );
        }
        Previewing = _previews.RunAsync( ticket => PreviewAsync( choice, ticket ) );
    }

    internal static string FormatName( string? format ) => format switch
    {
        "author-date" => ReferenceUiText.CitationFormatAuthorDate,
        "author" => ReferenceUiText.CitationFormatAuthor,
        "numeric" => ReferenceUiText.CitationFormatNumeric,
        "label" => ReferenceUiText.CitationFormatLabel,
        "note" => ReferenceUiText.CitationFormatNote,
        _ => ReferenceUiText.CitationFormatUnknown
    };

    private async Task PreviewAsync( CitationStyleChoice choice, LatestOperation.Ticket ticket )
    {
        CslRendering rendering;
        try
        {
            rendering = await Task.Run( () => _render( choice, ticket.Token ), ticket.Token );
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
        var heading = _citations > 0 ? UiText.Format( ReferenceUiText.CitationStylePreviewCitations, rendering.Citations.Length, _citations )
            : rendering.Bibliography.IsEmpty ? ReferenceUiText.CitationStylePreviewEmpty : ReferenceUiText.CitationStylePreviewLibrary;
        _citationsHeading.Text = _unresolved > 0 ? heading + Environment.NewLine + UiText.Format( ReferenceUiText.CitationsLeftOut, _unresolved ) : heading;
        _citationText.Text = string.Join( Environment.NewLine, rendering.Citations.Select( citation => citation.Text ) );
        // An entry the style leaves empty, such as a kind of record its bibliography omits, is named among the findings instead.
        _bibliographyText.Text = hasBibliography
            ? string.Join( Environment.NewLine, rendering.Bibliography.Where( entry => entry.Text.Length > 0 ).Select( entry => entry.Text ) )
            : ReferenceUiText.CitationStylePreviewNoBibliography;
        _findings.Text = FindingsText( rendering.Findings );
    }

    /// <summary>What a preview leaves unrendered: the count and the first findings, or that it renders everything it uses.</summary>
    internal static string FindingsText( ImmutableArray<CslFinding> findings ) => findings.IsEmpty ? ReferenceUiText.CitationStyleAllRendered : string.Join( Environment.NewLine,
        [ UiText.Format( ReferenceUiText.CitationStyleFindings, findings.Length ), .. findings.Take( ShownFindings ).Select( finding => "• " + finding.Message ) ] );

    private void ShowPreviewFailure( string message )
    {
        _citationsHeading.Text = UiText.Format( ReferenceUiText.CitationStylePreviewFailed, message );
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
                _problem.Text = UiText.Format( ReferenceUiText.CitationStyleImportFailed, error.Message );
            }
            return;
        }
        if ( imported is null || !ticket.IsCurrent )
            return;

        // The saved imported style read again from the same file stays the one entry for it; another file with its ID replaces it.
        if ( _saved.Option is { Origin: CitationStyleOrigin.Imported } saved && saved.Id == imported.Id && saved.Source == imported.Source )
        {
            imported = saved;
        }
        _styles.RemoveAll( style => style.Origin == CitationStyleOrigin.Imported && style.Id == imported.Id && style != _saved.Option );
        if ( !_styles.Contains( imported ) )
        {
            _styles.Add( imported );
        }
        _problem.Text = "";
        _search.Text = "";
        ShowStyles( imported );
    } );
}
