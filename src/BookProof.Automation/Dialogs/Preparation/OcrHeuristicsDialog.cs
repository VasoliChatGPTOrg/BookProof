namespace Vipl.BookProof.Automation;

/// <summary>The captions shared with the active print profile.</summary>
public sealed record OcrHeuristicsLabels( string Title, string UnwrapFactor, string SceneReplacement, Func<HeuristicRule, string> RuleCaption );

/// <summary>What the OCR heuristics review starts from: the heuristics the print profile enables, and the preview.</summary>
/// <param name="Preview">Runs the heuristics over copies of the Revision and changes nothing; it is refused with the reason when it cannot run.</param>
public sealed record OcrHeuristicsRequest( OcrHeuristicOptions Options,
    Func<OcrHeuristicOptions, CancellationToken, Task<PreparationPreview<OcrHeuristicOptions, HeuristicProposal>>> Preview );

/// <summary>
/// Reviews the opt-in OCR heuristics over the whole Revision (#452): each rule is switched on and tuned on its own, every
/// proposal shows its rule, confidence, evidence and exact source before and after, the number each rule found is stated,
/// and only the accepted proposals are applied.
/// </summary>
public sealed class OcrHeuristicsDialog : PreparationReviewDialog<OcrHeuristicOptions, HeuristicProposal>
{
    /// <summary>The step of the unwrap factor, as the print profile's setting offers it.</summary>
    private const decimal UnwrapFactorStep = 0.05m;

    private readonly Func<HeuristicRule, string> _ruleCaption;
    private readonly OcrHeuristicOptions _start;
    private readonly Dictionary<HeuristicRule, CheckBox> _rules = [];
    private readonly NumericUpDown _unwrapFactor;
    private readonly TextBox _sceneReplacement;
    private readonly TextBlock _findings = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.Muted }
    };

    public OcrHeuristicsDialog( OcrHeuristicsRequest request, OcrHeuristicsLabels labels )
        : base( request.Preview )
    {
        _ruleCaption = labels.RuleCaption;
        _start = request.Options;
        foreach ( var rule in Enum.GetValues<HeuristicRule>() )
        {
            var box = Forms.Register( "Heuristic" + rule, new CheckBox
            {
                Content = _ruleCaption( rule ),
                IsChecked = _start.Enables( rule )
            }, _ruleCaption( rule ) );
            box.IsCheckedChanged += ( _, _ ) => RulesChanged();
            _rules.Add( rule, box );
        }

        _unwrapFactor = Forms.Register( "HeuristicUnwrapFactor", new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1,
            Increment = UnwrapFactorStep,
            FormatString = "0.00",
            Value = ( decimal ) _start.UnwrapFactor
        }, labels.UnwrapFactor );
        _sceneReplacement = Forms.TextField( "HeuristicSceneReplacement", _start.SceneReplacement, labels.SceneReplacement );
        Forms.Register( "HeuristicFindings", _findings );
        _unwrapFactor.ValueChanged += ( _, _ ) => OptionsChanged();
        _sceneReplacement.TextChanged += ( _, _ ) => OptionsChanged();
        Compose( labels.Title,
            AutomationText.HeuristicsHelp,
            _rules[ HeuristicRule.Unwrap ],
            Labeled( labels.UnwrapFactor, _unwrapFactor ),
            _rules[ HeuristicRule.Dehyphenate ],
            _rules[ HeuristicRule.BlankParagraphs ],
            _rules[ HeuristicRule.SceneBreaks ],
            Labeled( labels.SceneReplacement, _sceneReplacement ),
            _rules[ HeuristicRule.Headings ],
            _rules[ HeuristicRule.RenumberHeadings ],
            _rules[ HeuristicRule.EntityIndent ],
            _rules[ HeuristicRule.Italicize ],
            _findings );
        RulesChanged();
    }

    private bool Enabled( HeuristicRule rule ) => _rules[ rule ].IsChecked == true;

    /// <summary>The rules and tuning as the fields state them; the thematic break class stays the profile's.</summary>
    protected override OcrHeuristicOptions Options => new( Enabled( HeuristicRule.Unwrap ),
        ( double ) ( _unwrapFactor.Value ?? ( decimal ) OcrHeuristicOptions.DefaultUnwrapFactor ),
        Enabled( HeuristicRule.Dehyphenate ),
        Enabled( HeuristicRule.BlankParagraphs ),
        Enabled( HeuristicRule.SceneBreaks ),
        _sceneReplacement.Text?.Trim() ?? "",
        _start.SceneBreakClass,
        Enabled( HeuristicRule.Headings ),
        Enabled( HeuristicRule.EntityIndent ),
        Enabled( HeuristicRule.RenumberHeadings ),
        Enabled( HeuristicRule.Italicize ) );

    protected override string ChangeKind( PreparationChange<HeuristicProposal> change ) =>
        ControlsText.Format( AutomationText.HeuristicChangeKind, _ruleCaption( change.Finding.Rule ), ConfidenceCaption( change.Finding.Confidence ) );

    /// <summary>What the proposal does, then each observation behind it, marked as supporting or opposing it.</summary>
    protected override string ChangeDetail( PreparationChange<HeuristicProposal> change )
    {
        var evidence = change.Finding.Evidence.Select( item => ControlsText.Format( item.Supports ? AutomationText.HeuristicEvidenceFor : AutomationText.HeuristicEvidenceAgainst, item.Description ) );
        return ControlsText.Format( AutomationText.HeuristicChangeDetail, change.Finding.Description, string.Join( AutomationText.HeuristicEvidenceSeparator, evidence ) );
    }

    /// <summary>Lists the places left as written, then how many proposals each enabled rule made.</summary>
    protected override void ShowPreviewDetails()
    {
        base.ShowPreviewDetails();
        _findings.Text = CurrentPreview is { } preview
            ? string.Join( AutomationText.HeuristicFindingSeparator, OcrHeuristicReview.FindingsByRule( preview )
                .Select( found => ControlsText.Format( AutomationText.HeuristicRuleFound, _ruleCaption( found.Rule ), found.Proposals ) ) )
            : "";
    }

    /// <summary>A rule's tuning is offered only while the rule runs.</summary>
    private void RulesChanged()
    {
        _unwrapFactor.IsEnabled = Enabled( HeuristicRule.Unwrap );
        _sceneReplacement.IsEnabled = Enabled( HeuristicRule.SceneBreaks );
        OptionsChanged();
    }

    private static string ConfidenceCaption( HeuristicConfidence confidence ) => confidence switch
    {
        HeuristicConfidence.High => AutomationText.HeuristicConfidenceHigh,
        HeuristicConfidence.Medium => AutomationText.HeuristicConfidenceMedium,
        _ => AutomationText.HeuristicConfidenceLow
    };
}
