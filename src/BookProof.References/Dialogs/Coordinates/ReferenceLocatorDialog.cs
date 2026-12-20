using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Finds canonical references such as A51, B75, 514a or A51–53 (#608) in one or every scheme of the project, lists found, ambiguous,
/// incomplete, unresolved and missing results, shows the references at the selection, copies the selected quotation with its locator,
/// offers to show the references at the caret in the status bar, and starts an EPUB export that writes one scheme's markers. It closes
/// with the place to show, the export to run, or with nothing; nothing here changes the book or the project.
/// </summary>
public sealed class ReferenceLocatorDialog : ReferenceSchemeDialog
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

    public ReferenceLocatorDialog( string title, ReferenceLocatorWorkbench workbench )
    {
        _workbench = workbench;
        Title = title;
        Classes.Add( StudioClasses.ReferenceLocatorsDialog );
        _schemes = SchemeField( "ReferenceLocatorScheme", workbench.Schemes, true, ReferenceUiText.ReferenceLocatorScheme );
        _locator = Forms.TextField( "ReferenceLocatorText", "", ReferenceUiText.ReferenceLocatorText );
        _results = Forms.WrappedList( "ReferenceLocatorResults", ReferenceUiText.ReferenceLocatorResults );
        _summary = Forms.Register( "ReferenceLocatorSummary", WrappedText( workbench.AtSelection() ) );
        _quotation = Forms.Register( "ReferenceLocatorQuotation", WrappedText( "" ) );
        _status = Forms.Register( "ReferenceLocatorStatus", WrappedText( "" ) );
        var find = Forms.ActionButton( "ReferenceLocatorFind", ReferenceUiText.ReferenceLocatorFind, () => Events.Start( () => Searching = SearchAsync() ) );
        find.IsDefault = true;
        _show = Forms.ActionButton( "ReferenceLocatorShow",
            ReferenceUiText.ReferenceLocatorShow,
            () => Close( Chosen is { Start: { } start } row ? new ReferenceLocatorChoice( start, row.End, row.Lookup.Scheme.Format( row.Lookup.Locator ) ) : null ) );
        _copy = Forms.ActionButton( "ReferenceLocatorCopy", ReferenceUiText.ReferenceLocatorCopy, () => Events.Start( () => Copying = CopyAsync() ) );
        _pageList = Forms.Register( "ReferenceLocatorPageList", new CheckBox
        {
            Content = ReferenceUiText.ReferenceLocatorPageList
        }, ReferenceUiText.ReferenceLocatorPageList );
        var statusOption = Forms.Register( "ReferenceLocatorStatusOption", new CheckBox
        {
            Content = ReferenceUiText.ReferenceLocatorStatusOption,
            IsChecked = workbench.ShowStatus
        }, ReferenceUiText.ReferenceLocatorStatusOption );
        statusOption.IsCheckedChanged += ( _, _ ) => workbench.ShowStatus = statusOption.IsChecked == true;
        var inlineOption = Forms.Register( "ReferenceLocatorInlineOption", new CheckBox
        {
            Content = ReferenceUiText.ReferenceLocatorInlineOption,
            IsChecked = workbench.ShowInline
        }, ReferenceUiText.ReferenceLocatorInlineOption );
        inlineOption.IsCheckedChanged += ( _, _ ) => workbench.ShowInline = inlineOption.IsChecked == true;
        _export = Forms.ActionButton( "ReferenceLocatorExport", ReferenceUiText.ReferenceLocatorExport, () => Close( Scheme is { } scheme ? new ReferenceLocatorChoice( ExportScheme: scheme, PageList: _pageList.IsChecked == true ) : null ) );
        var close = Forms.ActionButton( "ReferenceLocatorClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;

        var quotation = FormFields( _quotation, _copy, statusOption, inlineOption, _pageList, _export );
        var body = HeadedPanes( "ReferenceLocators.Columns", StudioClasses.ReferenceLocators, ( ReferenceUiText.ReferenceLocatorResults, _results ),
            ( ReferenceUiText.ReferenceLocatorQuotation, quotation ) );
        Content = ChoiceForm(
            [
                DialogTitle( title ),
                WrappedText( ReferenceUiText.ReferenceLocatorsHelp ),
                Pair( ReferenceUiText.ReferenceLocatorScheme, _schemes, ReferenceUiText.ReferenceLocatorText, _locator ),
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
    public Task Searching { get; private set; } = Task.CompletedTask;

    /// <summary>The copy the Copy button started last.</summary>
    public Task Copying { get; private set; } = Task.CompletedTask;

    private string? Scheme => ChosenScheme( _schemes );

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
