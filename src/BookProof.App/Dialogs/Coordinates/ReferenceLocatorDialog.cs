namespace Vipl.BookProof.App.Dialogs.Coordinates;

/// <summary>
/// Finds canonical references such as A51, B75, 514a or A51–53 (#608) in one or every scheme of the project, lists found, ambiguous,
/// incomplete, unresolved and missing results, shows the references at the selection, copies the selected quotation with its locator,
/// offers to show the references at the caret in the status bar, and starts an EPUB export that writes one scheme's markers. It closes
/// with the place to show, the export to run, or with nothing; nothing here changes the book or the project.
/// </summary>
internal sealed class ReferenceLocatorDialog : StudioDialog
{
    private readonly ReferenceLocatorWorkbench _workbench;
    private readonly ComboBox _schemes;
    private readonly TextBox _locator;
    private readonly ListBox _results;
    private readonly TextBlock _summary, _quotation, _status;
    private readonly CheckBox _pageList;
    private readonly Button _show, _copy, _export;

    /// <summary>Whether the quotation shown for the chosen scheme can be copied.</summary>
    private bool _quotable;

    internal ReferenceLocatorDialog( ReferenceLocatorWorkbench workbench )
    {
        _workbench = workbench;
        Title = UiText.ReferenceLocatorsTitle;
        Classes.Add( StudioClasses.ReferenceLocatorsDialog );
        DialogOption<string?>[] options = [ new( null, UiText.ReferenceLocatorAllSchemes ), .. workbench.Schemes.Select( scheme => new DialogOption<string?>( scheme.Id, scheme.Name ) ) ];
        _schemes = ChoiceField( "ReferenceLocatorScheme", options, null, UiText.ReferenceLocatorScheme );
        _locator = TextField( "ReferenceLocatorText", "", UiText.ReferenceLocatorText );
        _results = WrappedList( "ReferenceLocatorResults", UiText.ReferenceLocatorResults );
        _summary = Register( "ReferenceLocatorSummary", WrappedText( workbench.AtSelection() ) );
        _quotation = Register( "ReferenceLocatorQuotation", WrappedText( "" ) );
        _status = Register( "ReferenceLocatorStatus", WrappedText( "" ) );
        var find = ActionButton( "ReferenceLocatorFind", UiText.ReferenceLocatorFind, () => Events.Start( () => Searching = SearchAsync() ) );
        find.IsDefault = true;
        _show = ActionButton( "ReferenceLocatorShow",
            UiText.ReferenceLocatorShow,
            () => Close( Chosen is { Start: { } start } row ? new ReferenceLocatorChoice( start, row.End, row.Lookup.Scheme.Format( row.Lookup.Locator ) ) : null ) );
        _copy = ActionButton( "ReferenceLocatorCopy", UiText.ReferenceLocatorCopy, () => Events.Start( () => Copying = CopyAsync() ) );
        _pageList = Register( "ReferenceLocatorPageList", new CheckBox
        {
            Content = UiText.ReferenceLocatorPageList
        }, UiText.ReferenceLocatorPageList );
        var statusOption = Register( "ReferenceLocatorStatusOption", new CheckBox
        {
            Content = UiText.ReferenceLocatorStatusOption,
            IsChecked = workbench.ShowStatus
        }, UiText.ReferenceLocatorStatusOption );
        statusOption.IsCheckedChanged += ( _, _ ) => workbench.ShowStatus = statusOption.IsChecked == true;
        _export = ActionButton( "ReferenceLocatorExport", UiText.ReferenceLocatorExport, () => Close( Scheme is { } scheme ? new ReferenceLocatorChoice( ExportScheme: scheme, PageList: _pageList.IsChecked == true ) : null ) );
        var close = ActionButton( "ReferenceLocatorClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;

        var quotation = FormFields( _quotation, _copy, statusOption, _pageList, _export );
        var body = HeadedPanes( "ReferenceLocators.Columns", StudioClasses.ReferenceLocators, ( UiText.ReferenceLocatorResults, _results ),
            ( UiText.ReferenceLocatorQuotation, quotation ) );
        Content = ChoiceForm(
            [
                DialogTitle( UiText.ReferenceLocatorsTitle ),
                WrappedText( UiText.ReferenceLocatorsHelp ),
                Pair( UiText.ReferenceLocatorScheme, _schemes, UiText.ReferenceLocatorText, _locator ),
                find,
                _summary,
                _status
            ],
            body,
            _show,
            close );
        _schemes.SelectionChanged += ( _, _ ) => ShowQuotation();
        _results.SelectionChanged += ( _, _ ) => UpdateActions();
        ShowQuotation();
    }

    /// <summary>The search the Find button started last, which checks and captures wait for.</summary>
    internal Task Searching { get; private set; } = Task.CompletedTask;

    /// <summary>The copy the Copy button started last.</summary>
    internal Task Copying { get; private set; } = Task.CompletedTask;

    private string? Scheme => ( _schemes.SelectedItem as DialogOption<string?> )?.Value;

    private ReferenceLocatorRow? Chosen => _results.SelectedItem as ReferenceLocatorRow;

    private async Task SearchAsync()
    {
        var ( rows, summary ) = await _workbench.SearchAsync( _locator.Text ?? "", Scheme );
        _results.ItemsSource = rows;
        _results.SelectedItem = rows.FirstOrDefault( row => row.Start is not null );
        Report( _summary, summary );
        UpdateActions();
    }

    private async Task CopyAsync() => Report( _status, await _workbench.CopyQuotationAsync( Scheme ) );

    /// <summary>Previews the quotation in the chosen scheme, or in every scheme, with what keeps a locator from being certain.</summary>
    private void ShowQuotation()
    {
        var ( text, status ) = _workbench.Quotation( Scheme );
        _quotable = text is not null;
        Report( _quotation, text ?? status );
        Report( _status, text is null ? "" : status );
        UpdateActions();
    }

    private void UpdateActions()
    {
        _show.IsEnabled = Chosen?.Start is not null;
        _copy.IsEnabled = _quotable;
        _export.IsEnabled = _pageList.IsEnabled = Scheme is not null;
    }

    private static void Report( TextBlock target, string text )
    {
        target.Text = text;
        Describe( target, text );
    }
}
