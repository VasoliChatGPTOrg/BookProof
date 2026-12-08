namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>What the move editor starts from: the dry run of a move over copies of the Revision, which changes nothing.</summary>
/// <param name="Initial">The move the fields start from, or null for empty fields.</param>
/// <param name="ForStage">
/// The move belongs to an automation stage (#598): the primary button keeps it once a dry run read its selectors, even when the
/// Revision as it stands refuses it, since earlier stages may create its destination; nothing is applied.
/// </param>
internal sealed record MoveElementsRequest( Func<HtmlMoveRule, CancellationToken, Task<HtmlMovePreview>> Preview, HtmlMoveRule? Initial = null, bool ForStage = false );

/// <summary>
/// Moves elements within documents (#601): a source selector, a destination selector and a position, then a dry run that lists
/// each document's moved elements, the ids that move with them and the destination, or why it refuses. Apply is offered only
/// for the current dry run that no document refuses; it closes with that plan, which the session writes as one undoable step.
/// </summary>
internal sealed class MoveElementsDialog : StudioDialog
{
    private readonly MoveElementsRequest _request;
    private readonly TextBox _source, _destination;
    private readonly ComboBox _position;
    private readonly ListBox _findings;
    private readonly TextBlock _summary;
    private readonly SelectableTextBlock _locations = new()
    {
        FontFamily = Mono,
        TextWrapping = TextWrapping.NoWrap
    };
    private readonly Button _apply;
    private HtmlMovePreview? _preview;

    internal MoveElementsDialog( MoveElementsRequest request )
    {
        _request = request;
        Title = UiText.MoveElements;
        _source = TextField( "MoveSource", "", UiText.MoveSourceSelector );
        _destination = TextField( "MoveDestination", "", UiText.MoveDestinationSelector );
        DialogOption<HtmlMovePosition>[] positions =
        [
            new( HtmlMovePosition.Before, UiText.MovePositionBefore ),
            new( HtmlMovePosition.After, UiText.MovePositionAfter ),
            new( HtmlMovePosition.FirstChild, UiText.MovePositionFirstChild ),
            new( HtmlMovePosition.LastChild, UiText.MovePositionLastChild )
        ];
        _position = ChoiceField( "MovePosition", positions, HtmlMovePosition.LastChild, UiText.MovePosition );
        _findings = WrappedList( "MoveFindings", UiText.MovePreview );
        Register( "MoveLocations", _locations, UiText.MoveLocations );
        _findings.SelectionChanged += ( _, _ ) => ShowLocations();
        _summary = Register( "MoveSummary", WrappedText( UiText.MoveNotPreviewed ) );
        _apply = PrimaryButton( request.ForStage ? UiText.AutomationStageKeepRules : UiText.Apply, () => _preview );
        _apply.IsEnabled = false;
        if ( request.Initial is { } initial )
        {
            _source.Text = initial.Source;
            _destination.Text = initial.Destination;
            _position.SelectedItem = positions.Single( option => option.Value == initial.Position );
        }

        _source.TextChanged += ( _, _ ) => Invalidate();
        _destination.TextChanged += ( _, _ ) => Invalidate();
        _position.SelectionChanged += ( _, _ ) => Invalidate();
        var preview = ActionButton( "MovePreviewRun", UiText.MovePreviewRun, () => _ = PreviewAsync() );
        Content = PreviewForm(
            [
                DialogTitle( UiText.MoveElements ),
                WrappedText( UiText.MoveElementsHelp ),
                Labeled( UiText.MoveSourceSelector, _source ),
                Labeled( UiText.MoveDestinationSelector, _destination ),
                Labeled( UiText.MovePosition, _position ),
                _summary
            ],
            _apply,
            new Grid
            {
                RowDefinitions = new( "*,*" ),
                Children =
                {
                    _findings, At( new ScrollViewer
                    {
                        Content = _locations,
                        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                    }, 1 )
                }
            },
            preview );
    }

    /// <summary>The dry run for the fields as they read now; Apply waits for it and for every document to accept it.</summary>
    internal async Task PreviewAsync()
    {
        Invalidate();
        var rule = new HtmlMoveRule( UiText.MoveElements, _source.Text ?? "", _destination.Text ?? "", ( ( DialogOption<HtmlMovePosition> ) _position.SelectedItem! ).Value );
        try
        {
            var preview = await _request.Preview( rule, CancellationToken.None );
            if ( rule != Current() )
                return;
            _preview = preview;
            _findings.ItemsSource = preview.Findings.Select( Row ).ToArray();
            _findings.SelectedIndex = preview.Findings.IsEmpty ? - 1 : 0;
            ShowLocations();
            _summary.Text = preview.Findings.IsEmpty ? UiText.MoveNothingChosen
                : preview.CanApply ? UiText.Format( UiText.MoveReady, preview.Findings.Sum( finding => finding.Moved.Length ), preview.Changes.Length )
                : UiText.MoveRefused;
            _apply.IsEnabled = preview.CanApply || _request.ForStage;
        }
        catch ( BookOperationRefusedException refused )
        {
            _summary.Text = refused.Message;
        }
        return;

        HtmlMoveRule Current() => rule with
        {
            Source = _source.Text ?? "",
            Destination = _destination.Text ?? "",
            Position = ( ( DialogOption<HtmlMovePosition> ) _position.SelectedItem! ).Value
        };
    }

    private void Invalidate()
    {
        _preview = null;
        _apply.IsEnabled = false;
        _locations.Text = "";
    }

    /// <summary>
    /// Both places the chosen document's move touches (#601): the lines it takes the elements from and the lines it inserts them
    /// at, with their numbers before and after; a refused document changes nothing and shows none.
    /// </summary>
    private void ShowLocations()
    {
        var finding = _preview is { } preview && _findings.SelectedIndex is >= 0 and var index && index < preview.Findings.Length ? preview.Findings[ index ] : null;
        _locations.Text = finding is not null && _preview!.Changes.FirstOrDefault( change => change.Path == finding.Path ) is { } change ? ChangedLines.Of( change ) : "";
    }

    private static string Row( HtmlMoveFinding finding ) => finding.Refusal == HtmlMoveRefusal.None
        ? UiText.Format( UiText.MoveFindingRow,
            finding.Path,
            string.Join( ", ", finding.Moved ),
            finding.Destination,
            finding.MovedIds.IsEmpty ? UiText.MoveNoIds : string.Join( ", ", finding.MovedIds ) )
        : UiText.Format( UiText.MoveFindingRefused, finding.Path, string.Join( ", ", finding.Moved ), Refusal( finding.Refusal ) );

    private static string Refusal( HtmlMoveRefusal refusal ) => refusal switch
    {
        HtmlMoveRefusal.NoDestinationInDocument => UiText.MoveRefusalNoDestination,
        HtmlMoveRefusal.AmbiguousDestination => UiText.MoveRefusalAmbiguous,
        HtmlMoveRefusal.DestinationInsideMovedElement => UiText.MoveRefusalCycle,
        _ => UiText.MoveRefusalStructure
    };
}
