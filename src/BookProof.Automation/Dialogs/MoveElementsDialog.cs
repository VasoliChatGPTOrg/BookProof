namespace Vipl.BookProof.Automation;

/// <summary>What the move editor starts from: the dry run of a move over copies of the Revision, which changes nothing.</summary>
/// <param name="Initial">The move the fields start from, or null for empty fields.</param>
/// <param name="ForStage">
/// The move belongs to an automation stage (#598): the primary button keeps it once a dry run read its selectors, even when the
/// Revision as it stands refuses it, since earlier stages may create its destination; nothing is applied.
/// </param>
public sealed record MoveElementsRequest( Func<HtmlMoveRule, CancellationToken, Task<HtmlMovePreview>> Preview, HtmlMoveRule? Initial = null, bool ForStage = false );

/// <summary>
/// Moves elements within documents (#601): a source selector, a destination selector and a position, then a dry run that lists
/// each document's moved elements, the ids that move with them and the destination, or why it refuses. Apply is offered only
/// for the current dry run that no document refuses; it closes with that plan, which the session writes as one undoable step.
/// </summary>
public sealed class MoveElementsDialog : DialogView
{
    private readonly MoveElementsRequest _request;
    private readonly TextBox _source, _destination;
    private readonly ComboBox _position;
    private readonly ListBox _findings;
    private readonly TextBlock _summary;
    // Lines wrap, so the moved markup reads in full even where a whole document is one line.
    private readonly SelectableTextBlock _locations = new()
    {
        FontFamily = Mono,
        FlowDirection = FlowDirection.LeftToRight,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Button _apply;
    private HtmlMovePreview? _preview;

    public MoveElementsDialog( MoveElementsRequest request )
    {
        _request = request;
        Title = ControlsText.MoveElements;
        _source = Forms.TextField( "MoveSource", "", AutomationText.MoveSourceSelector );
        _destination = Forms.TextField( "MoveDestination", "", AutomationText.MoveDestinationSelector );
        DialogOption<HtmlMovePosition>[] positions =
        [
            new( HtmlMovePosition.Before, AutomationText.MovePositionBefore ),
            new( HtmlMovePosition.After, AutomationText.MovePositionAfter ),
            new( HtmlMovePosition.FirstChild, AutomationText.MovePositionFirstChild ),
            new( HtmlMovePosition.LastChild, AutomationText.MovePositionLastChild )
        ];
        _position = Forms.ChoiceField( "MovePosition", positions, HtmlMovePosition.LastChild, AutomationText.MovePosition );
        _findings = Forms.WrappedList( "MoveFindings", AutomationText.MovePreview );
        Forms.Register( "MoveLocations", _locations, AutomationText.MoveLocations );
        _findings.SelectionChanged += ( _, _ ) => ShowLocations();
        _summary = Forms.Register( "MoveSummary", WrappedText( AutomationText.MoveNotPreviewed ) );
        _apply = Forms.PrimaryButton( request.ForStage ? AutomationText.AutomationStageKeepRules : ControlsText.Apply, () => _preview );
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
        var preview = Forms.ActionButton( "MovePreviewRun", AutomationText.MovePreviewRun, () => _ = PreviewAsync() );
        Content = Forms.PreviewForm(
            [
                DialogTitle( ControlsText.MoveElements ),
                WrappedText( AutomationText.MoveElementsHelp ),
                Labeled( AutomationText.MoveSourceSelector, _source ),
                Labeled( AutomationText.MoveDestinationSelector, _destination ),
                Labeled( AutomationText.MovePosition, _position ),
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
                        Content = _locations
                    }, 1 )
                }
            },
            preview );
    }

    /// <summary>The dry run for the fields as they read now; Apply waits for it and for every document to accept it.</summary>
    public async Task PreviewAsync()
    {
        Invalidate();
        var rule = new HtmlMoveRule( ControlsText.MoveElements, _source.Text ?? "", _destination.Text ?? "", ( ( DialogOption<HtmlMovePosition> ) _position.SelectedItem! ).Value );
        try
        {
            var preview = await _request.Preview( rule, CancellationToken.None );
            if ( rule != Current() )
                return;
            _preview = preview;
            _findings.ItemsSource = preview.Findings.Select( Row ).ToArray();
            _findings.SelectedIndex = preview.Findings.IsEmpty ? - 1 : 0;
            ShowLocations();
            _summary.Text = preview.Findings.IsEmpty ? AutomationText.MoveNothingChosen
                : preview.CanApply ? ControlsText.Format( AutomationText.MoveReady, preview.Findings.Sum( finding => finding.Moved.Length ), preview.Changes.Length )
                : AutomationText.MoveRefused;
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
        _locations.Text = finding is not null && _preview!.Changes.FirstOrDefault( candidate => candidate.Path == finding.Path ) is { } change ? ChangedLines.Of( change ) : "";
    }

    private static string Row( HtmlMoveFinding finding ) => finding.Refusal == HtmlMoveRefusal.None
        ? ControlsText.Format( AutomationText.MoveFindingRow,
            finding.Path,
            string.Join( ", ", finding.Moved ),
            finding.Destination,
            finding.MovedIds.IsEmpty ? AutomationText.MoveNoIds : string.Join( ", ", finding.MovedIds ) )
        : ControlsText.Format( AutomationText.MoveFindingRefused, finding.Path, string.Join( ", ", finding.Moved ), Refusal( finding.Refusal ) );

    private static string Refusal( HtmlMoveRefusal refusal ) => refusal switch
    {
        HtmlMoveRefusal.NoDestinationInDocument => AutomationText.MoveRefusalNoDestination,
        HtmlMoveRefusal.AmbiguousDestination => AutomationText.MoveRefusalAmbiguous,
        HtmlMoveRefusal.DestinationInsideMovedElement => AutomationText.MoveRefusalCycle,
        _ => AutomationText.MoveRefusalStructure
    };
}
