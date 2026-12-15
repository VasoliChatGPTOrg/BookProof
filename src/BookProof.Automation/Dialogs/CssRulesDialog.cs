using Vipl.BookProof.Preparation.Localization;

namespace Vipl.BookProof.Automation;

/// <summary>What the CSS rule editor starts from: the rules, the content documents a scope may list and the dry run.</summary>
/// <param name="Preview">Runs the rules over copies of the Revision and changes nothing; it is refused with the reason when the rules cannot run.</param>
/// <param name="Tabs">The Text, CSS and HTML tab strip, or null when the editor edits one kind only.</param>
/// <param name="InlineStylesRefused">The active validation profile does not permit inline styles, so applying a style change is refused.</param>
/// <param name="Files">Imports and exports rules files, or null when the editor offers neither.</param>
/// <param name="ForStage">The editor edits the rules of an automation stage: it returns them without applying any change.</param>
public sealed record CssRulesRequest( CssTransformRuleSet Rules,
    ImmutableArray<string> Documents,
    Func<CssTransformRuleSet, CancellationToken, Task<CssTransformPreview>> Preview,
    bool ForStage = false,
    RuleFiles? Files = null,
    bool InlineStylesRefused = false,
    RuleKindTabs? Tabs = null );

/// <summary>The CSS rules as the editor leaves them and the changes of their current dry run the reviewer accepted.</summary>
public sealed record CssRulesChoice( CssTransformRuleSet Rules, CssTransformSelection Changes );

/// <summary>
/// The ordered CSS transform rules (#455) in the rule editor: a selector and the style operations for the elements it
/// chooses, written as one line (<c>color: red; remove margin</c>). A change is compared in its start tag, with the
/// value the cascade gives before and after.
/// </summary>
public sealed class CssRulesDialog : OrderedRulesDialog<CssTransformRule, CssTransformSelection>
{
    /// <summary>Whether the active validation profile refuses the style attributes the rules would write (#585).</summary>
    private readonly bool _inlineStylesRefused;

    private readonly TextBox _selector, _operations;

    /// <summary>The piece of each rule's operation text that cannot be read, by rule id; such a rule holds no operation and cannot run.</summary>
    private readonly Dictionary<string, string> _unreadable = new( StringComparer.Ordinal );

    public CssRulesDialog( CssRulesRequest request )
        : base( request.Rules.Rules,
            request.Documents,
            async ( rules, ct ) => CssTransformSelection.All( await request.Preview( new( rules ), ct ) ),
            request.ForStage,
            request.Files,
            request.Tabs )
    {
        _inlineStylesRefused = request.InlineStylesRefused;
        _selector = SourceField( "CssRuleSelector", AutomationText.CssRuleSelector );
        _operations = SourceField( "CssRuleOperations", AutomationText.CssRuleOperations );
        _operations.PlaceholderText = AutomationText.CssRuleOperationsExample;
        OnText( _selector, text => rule => rule with
        {
            Selector = text
        } );
        OnText( _operations, text => rule => rule with
        {
            Operations = Read( rule.Id, text )
        } );
        Compose( AutomationText.PrintCommandCssRules,
            AutomationText.CssRulesHelp,
            request.Rules.Rules.IsEmpty,
            Labeled( AutomationText.TransformRuleName, NameField ),
            Labeled( AutomationText.CssRuleSelector, _selector ),
            Labeled( AutomationText.CssRuleOperations, _operations ) );
    }

    private CssTransformPreview Preview => Selection!.Preview;

    protected override Control FirstField => _selector;

    protected override bool PreviewCurrent => Preview.Rules.Rules.SequenceEqual( PreviewedRules );

    protected override string Summary => ElementSummary( AutomationText.CssRulesDryRunSummary, Preview, finding => finding.Overridden );

    /// <summary>
    /// Says before Apply that the active validation profile will refuse the style attributes a dry run with changes would write
    /// (#585, the edit conformance of #455); the refusal on Apply stays the authority.
    /// </summary>
    protected override string? SummaryNote => _inlineStylesRefused && Preview.Findings.Length > 0
        ? base.SummaryNote is { } note ? ControlsText.Format( AutomationText.TransformDryRunNote, note, AutomationText.CssRulesInlineStylesRefused ) : AutomationText.CssRulesInlineStylesRefused
        : base.SummaryNote;

    /// <summary>The operations a line states; an unreadable line leaves the rule without operations and is remembered as its problem.</summary>
    private ImmutableArray<CssStyleOperation> Read( string ruleId, string text )
    {
        var operations = CssStyleOperations.Parse( text, out var unreadable );
        if ( unreadable is null )
        {
            _unreadable.Remove( ruleId );
        }
        else
        {
            _unreadable[ ruleId ] = unreadable;
        }

        return operations ?? [];
    }

    protected override RuleHead Head( CssTransformRule rule ) => new( rule.Id, rule.Name, rule.Enabled, rule.Scope );

    protected override CssTransformRule WithHead( CssTransformRule rule, RuleHead head ) => rule with
    {
        Name = head.Name,
        Enabled = head.Enabled,
        Scope = head.Scope
    };

    protected override CssTransformRule Create( string name ) => CssTransformRule.Create( name, "" );

    protected override void Require( ImmutableArray<CssTransformRule> rules ) => _ = new CssTransformRuleSet( rules );

    protected override string Serialize( ImmutableArray<CssTransformRule> rules ) => CssTransformRuleFile.Serialize( new CssTransformRuleSet( rules ) );

    protected override ImmutableArray<CssTransformRule> Parse( string text ) => CssTransformRuleFile.Parse( text ).Rules;

    protected override IEnumerable<TransformRuleProblem> Problems() => new CssTransformRuleSet( Rules ).Validate()
        .Select( problem => _unreadable.TryGetValue( problem.RuleId, out var piece )
            ? problem with
            {
                Message = ErrorText.Format( PreparationText.CssRuleOperationNotValid, Rules.First( rule => rule.Id == problem.RuleId ).Name, piece )
            }
            : problem );

    protected override void Fill( CssTransformRule rule )
    {
        _selector.Text = rule.Selector;
        if ( !_unreadable.ContainsKey( rule.Id ) )
        {
            _operations.Text = CssStyleOperations.Format( rule.Operations );
        }
    }

    protected override string ChangeCaption( int number )
    {
        var finding = Preview.Findings[ number - 1 ];
        return ControlsText.Format( Selection!.IsAccepted( number ) ? AutomationText.CssChangeAccepted : AutomationText.CssChangeRejected,
            number,
            Preview.Rules.Find( finding.RuleId )!.Name,
            finding.Path,
            finding.Element,
            finding.ResultProperty,
            finding.Before ?? AutomationText.CssValueNone,
            finding.After ?? AutomationText.CssValueNone );
    }

    protected override TextTransformComparison Comparison( int number ) => Selection!.Compare( number );

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var finding = Preview.Findings[ number - 1 ];
        return ControlsText.Format( finding.Overridden ? AutomationText.CssCompareOverridden : AutomationText.CssCompareChange,
            number,
            Preview.Rules.Find( finding.RuleId )!.Name,
            finding.Path,
            comparison.Accepted ? AutomationText.TransformChangeStateAccepted : AutomationText.TransformChangeStateRejected,
            finding.ResultProperty,
            Effective( finding.EffectiveBefore ),
            Effective( finding.EffectiveAfter ) );
    }

    /// <summary>A value the cascade gives with where it comes from, or the words for no declared value.</summary>
    private static string Effective( CssEffectiveValue? value ) => value is null ? AutomationText.CssValueNone
        : ControlsText.Format( AutomationText.CssEffectiveValue, value.Value + ( value.Important ? " !important" : "" ), value.FromStyleAttribute ? AutomationText.CssSourceStyleAttribute : value.Source );

    protected override object Choice() => new CssRulesChoice( new( Rules ), Selection! );
}
