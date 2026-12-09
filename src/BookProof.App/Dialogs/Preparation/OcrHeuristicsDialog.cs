namespace Vipl.BookProof.App.Dialogs.Preparation;

/// <summary>What the OCR heuristics review starts from: the heuristics the print profile enables, and the preview.</summary>
/// <param name="Preview">Runs the heuristics over copies of the Revision and changes nothing; it is refused with the reason when it cannot run.</param>
/// <param name="InlineStylesRefused">The active validation profile does not permit inline styles, so applying an entity indent is refused.</param>
internal sealed record OcrHeuristicsRequest( OcrHeuristicOptions Options,
    Func<OcrHeuristicOptions, CancellationToken, Task<PreparationPreview<OcrHeuristicOptions, HeuristicProposal>>> Preview,
    bool InlineStylesRefused = false );

/// <summary>
/// Reviews the opt-in OCR heuristics over the whole Revision (#452): each rule is switched on and tuned on its own, every
/// proposal shows its rule, confidence, evidence and exact source before and after, the number each rule found is stated,
/// and only the accepted proposals are applied.
/// </summary>
internal sealed class OcrHeuristicsDialog : PreparationReviewDialog<OcrHeuristicOptions, HeuristicProposal>
{
    /// <summary>The step of the unwrap factor, as the print profile's setting offers it.</summary>
    private const decimal UnwrapFactorStep = 0.05m;

    private readonly OcrHeuristicOptions _start;
    private readonly bool _inlineStylesRefused;
    private readonly Dictionary<HeuristicRule, CheckBox> _rules = [];
    private readonly NumericUpDown _unwrapFactor;
    private readonly TextBox _sceneReplacement;
    private readonly TextBlock _findings = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.Muted }
    };

    internal OcrHeuristicsDialog( OcrHeuristicsRequest request )
        : base( request.Preview )
    {
        _start = request.Options;
        _inlineStylesRefused = request.InlineStylesRefused;
        foreach ( var rule in Enum.GetValues<HeuristicRule>() )
        {
            var box = Register( "Heuristic" + rule, new CheckBox
            {
                Content = RuleCaption( rule ),
                IsChecked = _start.Enables( rule )
            }, RuleCaption( rule ) );
            box.IsCheckedChanged += ( _, _ ) => RulesChanged();
            _rules.Add( rule, box );
        }

        _unwrapFactor = Register( "HeuristicUnwrapFactor", new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1,
            Increment = UnwrapFactorStep,
            FormatString = "0.00",
            Value = ( decimal ) _start.UnwrapFactor
        }, UiText.PrintSettingUnwrapFactor );
        _sceneReplacement = TextField( "HeuristicSceneReplacement", _start.SceneReplacement, UiText.PrintSettingSceneReplacement );
        Register( "HeuristicFindings", _findings );
        _unwrapFactor.ValueChanged += ( _, _ ) => OptionsChanged();
        _sceneReplacement.TextChanged += ( _, _ ) => OptionsChanged();
        Compose( UiText.PrintCommandHeuristics,
            UiText.HeuristicsHelp,
            _rules[ HeuristicRule.Unwrap ],
            Labeled( UiText.PrintSettingUnwrapFactor, _unwrapFactor ),
            _rules[ HeuristicRule.Dehyphenate ],
            _rules[ HeuristicRule.BlankParagraphs ],
            _rules[ HeuristicRule.SceneBreaks ],
            Labeled( UiText.PrintSettingSceneReplacement, _sceneReplacement ),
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

    /// <summary>
    /// Says before Apply that the active validation profile will refuse the inline <c>text-indent</c> an entity indent writes
    /// (#690), as the CSS rule editor does for its style changes; the refusal on Apply stays the authority.
    /// </summary>
    protected override string? SummaryNote => _inlineStylesRefused && CurrentPreview is { } preview && preview.Changes.Any( change => change.Finding.Rule == HeuristicRule.EntityIndent )
        ? base.SummaryNote is { } note ? UiText.Format( UiText.TransformDryRunNote, note, UiText.CssRulesInlineStylesRefused ) : UiText.CssRulesInlineStylesRefused
        : base.SummaryNote;

    protected override string ChangeKind( PreparationChange<HeuristicProposal> change ) =>
        UiText.Format( UiText.HeuristicChangeKind, RuleCaption( change.Finding.Rule ), ConfidenceCaption( change.Finding.Confidence ) );

    /// <summary>What the proposal does, then each observation behind it, marked as supporting or opposing it.</summary>
    protected override string ChangeDetail( PreparationChange<HeuristicProposal> change )
    {
        var evidence = change.Finding.Evidence.Select( item => UiText.Format( item.Supports ? UiText.HeuristicEvidenceFor : UiText.HeuristicEvidenceAgainst, item.Description ) );
        return UiText.Format( UiText.HeuristicChangeDetail, change.Finding.Description, string.Join( UiText.HeuristicEvidenceSeparator, evidence ) );
    }

    /// <summary>Lists the places left as written, then how many proposals each enabled rule made.</summary>
    protected override void ShowPreviewDetails()
    {
        base.ShowPreviewDetails();
        _findings.Text = CurrentPreview is { } preview
            ? string.Join( UiText.HeuristicFindingSeparator, OcrHeuristicReview.FindingsByRule( preview )
                .Select( found => UiText.Format( UiText.HeuristicRuleFound, RuleCaption( found.Rule ), found.Proposals ) ) )
            : "";
    }

    /// <summary>A rule's tuning is offered only while the rule runs.</summary>
    private void RulesChanged()
    {
        _unwrapFactor.IsEnabled = Enabled( HeuristicRule.Unwrap );
        _sceneReplacement.IsEnabled = Enabled( HeuristicRule.SceneBreaks );
        OptionsChanged();
    }

    private static string RuleCaption( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => UiText.PrintSettingUnwrap,
        HeuristicRule.Dehyphenate => UiText.PrintSettingDehyphenate,
        HeuristicRule.BlankParagraphs => UiText.PrintSettingBlankParas,
        HeuristicRule.SceneBreaks => UiText.PrintSettingSceneBreaks,
        HeuristicRule.EntityIndent => UiText.PrintSettingEntityIndent,
        HeuristicRule.RenumberHeadings => UiText.PrintSettingRenumberHeadings,
        HeuristicRule.Italicize => UiText.PrintSettingItalicize,
        _ => UiText.PrintSettingDetectHeadings
    };

    private static string ConfidenceCaption( HeuristicConfidence confidence ) => confidence switch
    {
        HeuristicConfidence.High => UiText.HeuristicConfidenceHigh,
        HeuristicConfidence.Medium => UiText.HeuristicConfidenceMedium,
        _ => UiText.HeuristicConfidenceLow
    };
}
