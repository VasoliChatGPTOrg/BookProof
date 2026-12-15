namespace Vipl.BookProof.Automation;

/// <summary>What the transform rule editor starts from: the rules, whether to add one, the content documents a scope may list and the dry run.</summary>
/// <param name="Preview">Runs the rules over copies of the Revision and changes nothing; it is refused with the reason when the rules cannot run.</param>
/// <param name="Tabs">The Text, CSS and HTML tab strip, or null when the editor edits one kind only.</param>
/// <param name="Files">Imports and exports rules files, or null when the editor offers neither.</param>
/// <param name="ForStage">The editor edits the rules of an automation stage: it returns them without applying any change.</param>
public sealed record TransformRulesRequest( TransformRuleSet Rules,
    bool AddRule,
    ImmutableArray<string> Documents,
    Func<TransformRuleSet, CancellationToken, Task<TextTransformPreview>> Preview,
    bool ForStage = false,
    RuleFiles? Files = null,
    RuleKindTabs? Tabs = null );

/// <summary>The rules as the editor leaves them and the changes of their current dry run the reviewer accepted.</summary>
public sealed record TransformRulesChoice( TransformRuleSet Rules, TextTransformSelection Changes );

/// <summary>The ordered text transform rules (#454) in the rule editor: literal or regular-expression search and replace over document text.</summary>
public sealed class TransformRulesDialog : OrderedRulesDialog<TextTransformRule, TextTransformSelection>
{
    /// <summary>The characters of source shown on each side of a compared change.</summary>
    private const int CompareContextCharacters = 160;

    private readonly CheckBox _matchCase, _wholeWord;
    private readonly TextBox _pattern, _replacement;
    private readonly ComboBox _kind;

    public TransformRulesDialog( TransformRulesRequest request )
        : base( request.Rules.Rules,
            request.Documents,
            async ( rules, ct ) => TextTransformSelection.All( await request.Preview( new( rules ), ct ) ),
            request.ForStage,
            request.Files,
            request.Tabs )
    {
        _matchCase = Toggle( "TransformRuleMatchCase", AutomationText.TransformRuleMatchCase );
        _wholeWord = Toggle( "TransformRuleWholeWord", AutomationText.TransformRuleWholeWord );
        _pattern = SourceField( "TransformRulePattern", AutomationText.TransformRulePattern );
        _replacement = SourceField( "TransformRuleReplacement", AutomationText.TransformRuleReplacement );
        _kind = Forms.ChoiceField( "TransformRuleKind", [ new( TextMatchKind.Literal, AutomationText.TransformRuleLiteral ), new( TextMatchKind.Regex, AutomationText.TransformRuleRegex ) ],
            TextMatchKind.Literal, AutomationText.TransformRuleKind );
        _matchCase.IsCheckedChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            MatchCase = _matchCase.IsChecked == true
        } );
        _wholeWord.IsCheckedChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            WholeWord = _wholeWord.IsChecked == true
        } );
        OnText( _pattern, text => rule => rule with
        {
            Pattern = text
        } );
        OnText( _replacement, text => rule => rule with
        {
            Replacement = text
        } );
        _kind.SelectionChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            Kind = Chosen<TextMatchKind>( _kind )
        } );
        Compose( AutomationText.PrintCommandTextRules,
            AutomationText.TransformRulesHelp,
            request.AddRule,
            Pair( AutomationText.TransformRuleName, NameField, AutomationText.TransformRuleKind, _kind ),
            Labeled( AutomationText.TransformRulePattern, _pattern ),
            Labeled( AutomationText.TransformRuleReplacement, _replacement ),
            Row( _matchCase, _wholeWord ) );
    }

    private TextTransformPreview Preview => Selection!.Preview;

    protected override Control FirstField => _pattern;

    protected override bool PreviewCurrent => Preview.Rules.Rules.SequenceEqual( PreviewedRules );

    protected override string Summary => ControlsText.Format( AutomationText.TransformDryRunSummary, Preview.Findings.Length, Preview.TotalMatches, Preview.Resources.Length, Preview.EmptyMatches );

    protected override RuleHead Head( TextTransformRule rule ) => new( rule.Id, rule.Name, rule.Enabled, rule.Scope );

    protected override TextTransformRule WithHead( TextTransformRule rule, RuleHead head ) => rule with
    {
        Name = head.Name,
        Enabled = head.Enabled,
        Scope = head.Scope
    };

    protected override TextTransformRule Create( string name ) => TextTransformRule.Create( name, TextMatchKind.Literal, "", "" );

    protected override void Require( ImmutableArray<TextTransformRule> rules ) => _ = new TransformRuleSet( rules );

    protected override string Serialize( ImmutableArray<TextTransformRule> rules ) => TransformRuleFile.Serialize( new TransformRuleSet( rules ) );

    protected override ImmutableArray<TextTransformRule> Parse( string text ) => TransformRuleFile.Parse( text ).Rules;

    protected override IEnumerable<TransformRuleProblem> Problems() => new TransformRuleSet( Rules ).Validate();

    protected override void Fill( TextTransformRule rule )
    {
        _pattern.Text = rule.Pattern;
        _replacement.Text = rule.Replacement;
        _matchCase.IsChecked = rule.MatchCase;
        _wholeWord.IsChecked = rule.WholeWord;
        Select( _kind, rule.Kind );
    }

    protected override string ChangeCaption( int number )
    {
        var finding = Preview.Findings[ number - 1 ];
        return ControlsText.Format( Selection!.IsAccepted( number ) ? AutomationText.TransformChangeAccepted : AutomationText.TransformChangeRejected,
            number,
            Preview.Rules.Find( finding.RuleId )!.Name,
            finding.Path,
            Visible( finding.Before ),
            Visible( finding.After ) );
    }

    protected override TextTransformComparison Comparison( int number ) => Selection!.Compare( number, CompareContextCharacters );

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var finding = Preview.Findings[ number - 1 ];
        var rule = Preview.Rules.Find( finding.RuleId )!.Name;
        var state = comparison.Accepted ? AutomationText.TransformChangeStateAccepted : AutomationText.TransformChangeStateRejected;
        return finding.DerivedOnly
            ? ControlsText.Format( AutomationText.TransformCompareDerived, number, rule, finding.Path, state, string.Join( ", ", finding.DependsOn ) )
            : ControlsText.Format( AutomationText.TransformCompareChange, number, rule, finding.Path, state );
    }

    protected override object Choice() => new TransformRulesChoice( new( Rules ), Selection! );
}
