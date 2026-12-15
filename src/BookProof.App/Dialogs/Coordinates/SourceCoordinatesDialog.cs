using Avalonia.Layout;

namespace Vipl.BookProof.App.Dialogs.Coordinates;

/// <summary>
/// Captures and verifies the coordinates of a reference scheme against the loaded scan (#607). The reader chooses or defines a scheme,
/// imports its markers from the scan's text layer, and verifies, corrects or adds labels one by one; each action is one Undo step through
/// the workbench and the list shows at once what it changed, with observed, inferred and verified labels, other readings, the PDF and
/// printed page, misread evidence and the place in the text. The dialog closes with the coordinate to show, or with nothing.
/// </summary>
internal sealed class SourceCoordinatesDialog : StudioDialog
{
    private readonly SourceCoordinateWorkbench _workbench;
    private readonly ComboBox _schemes;
    private readonly ListBox _coordinates;
    private readonly TextBox _label, _name, _prefix;
    private readonly TextBlock _summary, _status;
    private readonly Button _import, _verify, _correct, _assign, _show;

    /// <summary>Set while the list is refreshed on the same coordinate, whose label field then keeps what the reader typed.</summary>
    private bool _keepingLabel;

    internal SourceCoordinatesDialog( SourceCoordinateWorkbench workbench )
    {
        _workbench = workbench;
        Title = UiText.SourceCoordinatesTitle;
        Classes.Add( StudioClasses.SourceCoordinatesDialog );
        _schemes = Register( "SourceCoordinatesScheme", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, ReferenceUiText.SourceCoordinatesScheme );
        _coordinates = WrappedList( "SourceCoordinatesList", ReferenceUiText.SourceCoordinatesList );
        _label = TextField( "SourceCoordinatesLabel", "", ReferenceUiText.SourceCoordinatesLabel );
        _name = TextField( "SourceCoordinatesSchemeName", "", ReferenceUiText.SourceCoordinatesSchemeName );
        _prefix = TextField( "SourceCoordinatesSchemePrefix", "", ReferenceUiText.SourceCoordinatesSchemePrefix );
        _summary = Register( "SourceCoordinatesSummary", WrappedText( "" ) );
        _status = Register( "SourceCoordinatesStatus", WrappedText( "" ) );
        _import = ActionButton( "SourceCoordinatesImport", ReferenceUiText.SourceCoordinatesImport, () => Events.Start( () => Importing = ImportAsync() ) );
        _verify = ActionButton( "SourceCoordinatesVerify", ReferenceUiText.SourceCoordinatesVerify, () => Act( coordinate => _workbench.Verify( coordinate ) ) );
        _correct = ActionButton( "SourceCoordinatesCorrect", ReferenceUiText.SourceCoordinatesCorrect, () => Act( coordinate => _workbench.Correct( coordinate, _label.Text ?? "" ) ) );
        _assign = ActionButton( "SourceCoordinatesAssign", ReferenceUiText.SourceCoordinatesAssign, () => Report( Scheme is { } scheme ? _workbench.Assign( scheme, _label.Text ?? "" ) : "" ) );
        _show = ActionButton( "SourceCoordinatesShow", ReferenceUiText.SourceCoordinatesShow, () => Close( Chosen?.State.Coordinate.Id ) );
        var define = ActionButton( "SourceCoordinatesDefine", ReferenceUiText.SourceCoordinatesDefine, Define );
        var close = ActionButton( "SourceCoordinatesClose", ControlsText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;

        var selected = FormFields( new TextBlock
        {
            Text = ReferenceUiText.SourceCoordinatesLabel
        }, _label, Row( _verify, _correct, _assign ), _show );
        var body = HeadedPanes( "SourceCoordinates.Columns", StudioClasses.SourceCoordinates, ( ReferenceUiText.SourceCoordinatesList, _coordinates ),
            ( ReferenceUiText.SourceCoordinatesSelected, selected ) );
        Content = ChoiceForm(
            [
                DialogTitle( UiText.SourceCoordinatesTitle ),
                WrappedText( ReferenceUiText.SourceCoordinatesHelp ),
                new TextBlock
                {
                    Text = ReferenceUiText.SourceCoordinatesScheme
                },
                _schemes,
                Pair( ReferenceUiText.SourceCoordinatesSchemeName, _name, ReferenceUiText.SourceCoordinatesSchemePrefix, _prefix ),
                define,
                _summary,
                _status
            ],
            body,
            _import,
            close );
        _schemes.SelectionChanged += ( _, _ ) => ShowCoordinates( null );
        _coordinates.SelectionChanged += ( _, _ ) => ShowChosen();
        ShowSchemes( null );
    }

    /// <summary>The import the Import button started last, which checks and captures wait for.</summary>
    internal Task Importing { get; private set; } = Task.CompletedTask;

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
        _import.IsEnabled = _assign.IsEnabled = Scheme is not null;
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
        Report( await _workbench.ImportAsync( scheme ) );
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
