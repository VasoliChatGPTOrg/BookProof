using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>What the HTML rule editor starts from: the rules, the content documents a scope may list and the dry run.</summary>
/// <param name="Preview">Runs the rules over copies of the Revision and changes nothing; it is refused with the reason when the rules cannot run.</param>
/// <param name="Tabs">The Text, CSS and HTML tab strip, or null when the editor edits one kind only.</param>
/// <param name="Files">Imports and exports rules files, or null when the editor offers neither.</param>
/// <param name="ForStage">The editor edits the rules of an automation stage: it returns them without applying any change.</param>
internal sealed record HtmlRulesRequest( HtmlTransformRuleSet Rules, ImmutableArray<string> Documents, Func<HtmlTransformRuleSet, CancellationToken, Task<HtmlTransformPreview>> Preview,
    bool ForStage = false,
    RuleFiles? Files = null,
    RuleKindTabs? Tabs = null );

/// <summary>The HTML rules as the editor leaves them and the changes of their current dry run the reviewer accepted.</summary>
internal sealed record HtmlRulesChoice( HtmlTransformRuleSet Rules, HtmlTransformSelection Changes );

/// <summary>
/// The ordered HTML transform rules (#456) in the rule editor: a CSS selector or an XPath expression and one structural
/// operation for the elements it chooses, written as one line (<c>h2</c>, <c>wrap in div</c>, <c>unwrap</c>,
/// <c>remove</c>, <c>set class=note</c>, <c>unset class</c>). A change is compared at its start tag, and a change that
/// would break a link is listed as one that cannot be accepted.
/// </summary>
internal sealed class HtmlRulesDialog : OrderedRulesDialog<HtmlTransformRule, HtmlTransformSelection>
{
    private readonly TextBox _selector, _operation;

    internal HtmlRulesDialog( HtmlRulesRequest request )
        : base( request.Rules.Rules,
            request.Documents,
            async ( rules, ct ) => HtmlTransformSelection.All( await request.Preview( new( rules ), ct ) ),
            request.ForStage,
            request.Files,
            request.Tabs )
    {
        _selector = SourceField( "HtmlRuleSelector", UiText.HtmlRuleSelector );
        _operation = SourceField( "HtmlRuleOperation", UiText.HtmlRuleOperation );
        _operation.PlaceholderText = UiText.HtmlRuleOperationExample;
        OnText( _selector, text => rule => rule with
        {
            Selector = text
        } );
        OnText( _operation, text => rule => rule with
        {
            Operation = HtmlElementOperations.Parse( text )
        } );
        Compose( UiText.PrintCommandHtmlRules,
            UiText.HtmlRulesHelp,
            request.Rules.Rules.IsEmpty,
            Labeled( UiText.TransformRuleName, NameField ),
            Labeled( UiText.HtmlRuleSelector, _selector ),
            Labeled( UiText.HtmlRuleOperation, _operation ) );
    }

    private HtmlTransformPreview Preview => Selection!.Preview;

    protected override bool PreviewCurrent => Preview.Rules.Rules.SequenceEqual( PreviewedRules );

    protected override string Summary => ElementSummary( UiText.HtmlRulesDryRunSummary, Preview, finding => finding.Blocked );

    protected override Control FirstField => _selector;

    protected override RuleHead Head( HtmlTransformRule rule ) => new( rule.Id, rule.Name, rule.Enabled, rule.Scope );

    protected override HtmlTransformRule WithHead( HtmlTransformRule rule, RuleHead head ) => rule with
    {
        Name = head.Name,
        Enabled = head.Enabled,
        Scope = head.Scope
    };

    protected override HtmlTransformRule Create( string name ) => HtmlTransformRule.Create( name, "", null );

    protected override void Require( ImmutableArray<HtmlTransformRule> rules ) => _ = new HtmlTransformRuleSet( rules );

    protected override string Serialize( ImmutableArray<HtmlTransformRule> rules ) => HtmlTransformRuleFile.Serialize( new HtmlTransformRuleSet( rules ) );

    protected override ImmutableArray<HtmlTransformRule> Parse( string text ) => HtmlTransformRuleFile.Parse( text ).Rules;

    protected override IEnumerable<TransformRuleProblem> Problems() => new HtmlTransformRuleSet( Rules ).Validate();

    protected override void Fill( HtmlTransformRule rule )
    {
        _selector.Text = rule.Selector;
        _operation.Text = rule.Operation is { } operation ? HtmlElementOperations.Format( operation ) : "";
    }

    protected override string ChangeCaption( int number )
    {
        var finding = Preview.Findings[ number - 1 ];
        var rule = Preview.Rules.Find( finding.RuleId )!.Name;
        return finding.Blocked
            ? UiText.Format( UiText.HtmlChangeBlocked, number, rule, finding.Path, finding.Element, finding.BrokenTarget, finding.LinkedFrom )
            : UiText.Format( Selection!.IsAccepted( number ) ? UiText.HtmlChangeAccepted : UiText.HtmlChangeRejected,
                number,
                rule,
                finding.Path,
                finding.Element,
                Visible( finding.Before ),
                finding.After.Length == 0 ? UiText.HtmlTagsRemoved : Visible( finding.After ) );
    }

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var finding = Preview.Findings[ number - 1 ];
        return finding.Blocked
            ? ErrorText.Format( ErrorText.HtmlRuleChangeBreaksLink, number, finding.BrokenTarget, finding.LinkedFrom )
            : UiText.Format( UiText.TransformCompareChange, number, Preview.Rules.Find( finding.RuleId )!.Name, finding.Path,
                comparison.Accepted ? UiText.TransformChangeStateAccepted : UiText.TransformChangeStateRejected );
    }

    protected override TextTransformComparison Comparison( int number ) => Selection!.Compare( number );

    protected override object Choice() => new HtmlRulesChoice( new( Rules ), Selection! );
}
