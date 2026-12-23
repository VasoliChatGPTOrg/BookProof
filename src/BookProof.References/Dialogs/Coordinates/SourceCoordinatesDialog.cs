using Avalonia.Controls;
using Avalonia.Layout;

namespace Vipl.BookProof.References;

/// <summary>
/// Captures and verifies the coordinates of a reference scheme against the loaded scan (#607). The reader chooses or defines a scheme,
/// imports its markers from the scan's text layer, and verifies, corrects or adds labels one by one; each action is one Undo step through
/// the workbench and the list shows at once what it changed, with observed, inferred and verified labels, other readings, the PDF and
/// printed page, misread evidence and the place in the text. When the scan has pages without a text layer and OCR can run (#686), the
/// reader states the Tesseract languages those pages are read in. A label can also be added at the place the editor caret had when the
/// dialog opened, and the page markers the revision or the original already carries can be captured as coordinates (#686). The dialog
/// closes with the coordinate to show, or with nothing.
/// </summary>
public sealed class SourceCoordinatesDialog : DialogView
{
    private readonly SourceCoordinateWorkbench _workbench;
    private readonly ComboBox _schemes;
    private readonly ListBox _coordinates;
    private readonly TextBox _label, _name, _prefix;

    /// <summary>The Tesseract languages of the pages OCR reads (#686); null when the scan has no such page or OCR cannot run.</summary>
    private readonly TextBox? _ocrLanguages;
    private readonly TextBlock _summary, _status;
    private readonly Button _import, _verify, _correct, _assign, _assignAtCaret, _show;

    /// <summary>The page-marker imports, one for each side whose text is loaded.</summary>
    private readonly Button[] _pageMarkerImports;

    /// <summary>Set while the list is refreshed on the same coordinate, whose label field then keeps what the reader typed.</summary>
    private bool _keepingLabel;

    public SourceCoordinatesDialog( string title, SourceCoordinateWorkbench workbench )
    {
        _workbench = workbench;
        Title = title;
        Classes.Add( StudioClasses.SourceCoordinatesDialog );
        _schemes = Forms.Register( "SourceCoordinatesScheme", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, ReferenceUiText.SourceCoordinatesScheme );
        _coordinates = Forms.WrappedList( "SourceCoordinatesList", ReferenceUiText.SourceCoordinatesList );
        _label = Forms.TextField( "SourceCoordinatesLabel", "", ReferenceUiText.SourceCoordinatesLabel );
        _name = Forms.TextField( "SourceCoordinatesSchemeName", "", ReferenceUiText.SourceCoordinatesSchemeName );
        _prefix = Forms.TextField( "SourceCoordinatesSchemePrefix", "", ReferenceUiText.SourceCoordinatesSchemePrefix );
        _ocrLanguages = _workbench.ReadsByOcr
            ? Forms.TextField( "SourceCoordinatesOcrLanguages", _workbench.OcrLanguages, ReferenceUiText.SourceCoordinatesOcrLanguages )
            : null;
        _summary = Forms.Register( "SourceCoordinatesSummary", WrappedText( "" ) );
        _status = Forms.Register( "SourceCoordinatesStatus", WrappedText( "" ) );
        _import = Forms.ActionButton( "SourceCoordinatesImport", ReferenceUiText.SourceCoordinatesImport, () => Events.Start( () => Importing = ImportAsync() ) );
        _verify = Forms.ActionButton( "SourceCoordinatesVerify", ReferenceUiText.SourceCoordinatesVerify, () => Act( coordinate => _workbench.Verify( coordinate ) ) );
        _correct = Forms.ActionButton( "SourceCoordinatesCorrect", ReferenceUiText.SourceCoordinatesCorrect, () => Act( coordinate => _workbench.Correct( coordinate, _label.Text ?? "" ) ) );
        _assign = Forms.ActionButton( "SourceCoordinatesAssign", ReferenceUiText.SourceCoordinatesAssign, () => Report( Scheme is { } scheme ? _workbench.Assign( scheme, _label.Text ?? "" ) : "" ) );
        _assignAtCaret = Forms.ActionButton( "SourceCoordinatesAssignAtCaret", ReferenceUiText.SourceCoordinatesAssignAtCaret,
            () => Report( Scheme is { } scheme ? _workbench.AssignAtCaret( scheme, _label.Text ?? "" ) : "" ) );
        _pageMarkerImports = [ .. _workbench.TextSides.Select( PageMarkerImport ) ];
        _show = Forms.ActionButton( "SourceCoordinatesShow", ReferenceUiText.SourceCoordinatesShow, () => Close( Chosen?.State.Coordinate.Id ) );
        var define = Forms.ActionButton( "SourceCoordinatesDefine", ReferenceUiText.SourceCoordinatesDefine, Define );
        var close = Forms.ActionButton( "SourceCoordinatesClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;

        var selected = FormFields( new TextBlock
        {
            Text = ReferenceUiText.SourceCoordinatesLabel
        }, _label, WrappingRow( _verify, _correct, _assign ), _assignAtCaret, _show );
        Control[] ocr = _ocrLanguages is null
            ? []
            : [ new TextBlock
            {
                Text = ReferenceUiText.SourceCoordinatesOcrLanguages
            }, _ocrLanguages ];
        var body = HeadedPanes( "SourceCoordinates.Columns", StudioClasses.SourceCoordinates, ( ReferenceUiText.SourceCoordinatesList, _coordinates ),
            ( ReferenceUiText.SourceCoordinatesSelected, selected ) );
        Content = ChoiceForm(
            [
                DialogTitle( title ),
                WrappedText( ReferenceUiText.SourceCoordinatesHelp ),
                new TextBlock
                {
                    Text = ReferenceUiText.SourceCoordinatesScheme
                },
                _schemes,
                Pair( ReferenceUiText.SourceCoordinatesSchemeName, _name, ReferenceUiText.SourceCoordinatesSchemePrefix, _prefix ),
                define,
                .. ocr,
                _summary,
                _status
            ],
            body,
            [ _import, .. _pageMarkerImports, close ] );
        _schemes.SelectionChanged += ( _, _ ) => ShowCoordinates( null );
        _coordinates.SelectionChanged += ( _, _ ) => ShowChosen();
        ShowSchemes( null );
    }

    /// <summary>The import an import button started last, which checks and captures wait for.</summary>
    public Task Importing { get; private set; } = Task.CompletedTask;

    private string? Scheme => ( _schemes.SelectedItem as DialogOption<string> )?.Value;

    private SourceCoordinateRow? Chosen => _coordinates.SelectedItem as SourceCoordinateRow;

    private void ShowSchemes( string? chosen )
    {
        var options = _workbench.Schemes.Select( scheme => new DialogOption<string>( scheme.Id, scheme.Name ) ).ToArray();
        _schemes.ItemsSource = options;
        _schemes.SelectedItem = options.FirstOrDefault( option => option.Value == chosen ) ?? options.FirstOrDefault();
        ShowCoordinates( null );
    }

    /// <summary>Lists the chosen scheme's coordinates, keeping the coordinate that was selected when it is still there.</summary>
    private void ShowCoordinates( Guid? keep )
    {
        var rows = Scheme is { } scheme ? _workbench.Rows( scheme ) : [];
        var kept = rows.FirstOrDefault( row => row.State.Coordinate.Id == keep );
        _keepingLabel = kept is not null;
        _coordinates.ItemsSource = rows;
        _coordinates.SelectedItem = kept ?? rows.FirstOrDefault();
        _keepingLabel = false;
        _summary.Text = Scheme is { } current ? _workbench.Summary( current ) : ReferenceUiText.SourceCoordinatesNoScheme;
        Describe( _summary, _summary.Text );
        UpdateActions();
    }

    private void UpdateActions()
    {
        var chosen = Chosen;
        _import.IsEnabled = _assign.IsEnabled = _assignAtCaret.IsEnabled = Scheme is not null;
        foreach ( var import in _pageMarkerImports )
        {
            import.IsEnabled = Scheme is not null;
        }
        _verify.IsEnabled = _correct.IsEnabled = chosen is not null;
        _show.IsEnabled = chosen is not null && ( chosen.State.Status == ReferenceCoordinateStatus.Resolved || chosen.State.Coordinate.Provenance?.PdfPage is not null );
    }

    /// <summary>Offers the chosen coordinate's label for correction; a label the reader is typing is kept while the list refreshes.</summary>
    private void ShowChosen()
    {
        if ( Chosen is { } chosen && !_keepingLabel )
        {
            _label.Text = _workbench.Format( chosen.State.Coordinate.Scheme, chosen.State.Coordinate.Label );
        }

        UpdateActions();
    }

    private void Define()
    {
        var ( status, scheme ) = _workbench.Define( _name.Text ?? "", _prefix.Text ?? "" );
        if ( scheme is not null )
        {
            _name.Text = _prefix.Text = "";
            ShowSchemes( scheme );
        }

        Report( status );
    }

    private async Task ImportAsync()
    {
        if ( Scheme is not { } scheme )
            return;

        _import.IsEnabled = false;
        // An emptied field states no languages; only a dialog without the field leaves the choice to the workbench.
        Report( await _workbench.ImportAsync( scheme, _ocrLanguages is null ? null : _ocrLanguages.Text ?? "" ) );
    }

    /// <summary>A button that captures the page markers the text on <paramref name="side"/> already carries, off the UI thread.</summary>
    private Button PageMarkerImport( BookSide side )
    {
        var ( name, label ) = side == BookSide.Original
            ? ( "SourceCoordinatesImportOriginalPageMarkers", ReferenceUiText.SourceCoordinatesImportOriginalPageMarkers )
            : ( "SourceCoordinatesImportRevisionPageMarkers", ReferenceUiText.SourceCoordinatesImportRevisionPageMarkers );
        return Forms.ActionButton( name, label, () => Events.Start( () => Importing = ImportPageMarkersAsync( side ) ) );
    }

    private async Task ImportPageMarkersAsync( BookSide side )
    {
        if ( Scheme is not { } scheme )
            return;

        Report( await _workbench.ImportPageMarkersAsync( scheme, side ) );
    }

    private void Act( Func<ReferenceCoordinate, string> action )
    {
        if ( Chosen is not { } chosen )
            return;

        Report( action( chosen.State.Coordinate ) );
    }

    private void Report( string status )
    {
        ShowCoordinates( Chosen?.State.Coordinate.Id );
        _status.Text = status;
        Describe( _status, status );
    }
}
