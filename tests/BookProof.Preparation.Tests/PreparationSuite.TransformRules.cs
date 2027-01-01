using System.Text.RegularExpressions;
using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Preparation.Tests;

// The shared engine for ordered text transform rules (#454): the rule set, the dry run over XHTML text, the replay of
// accepted changes, the rules file and the explicit apply through the editing session.
public sealed partial class PreparationSuite
{
    private const string TransformChapter = "a.xhtml";
    // Issue #454 (ordered unlimited enable/reorder/add/remove rules): every edit returns a new set and leaves the one it
    // started from as it was, so an editor can keep its own history; a set has no rule limit but refuses a rule it could not save.
    [ Fact( DisplayName = "An ordered rule set adds, inserts, moves, enables, replaces and removes rules as new sets, holds any number of rules and refuses one it could not save" ) ]
    public void OrdersRules()
    {
        var first = LiteralRule( "a", "b" );
        var second = RegexRule( "b+", "c" );
        var set = TransformRuleSet.Empty.Add( first ).Add( second );
        var moved = set.Move( second.Id, 0 );
        var disabled = moved.SetEnabled( first.Id, false );
        var named = disabled.Replace( second with
        {
            Name = "Second"
        } );
        var inserted = named.Insert( 1, LiteralRule( "x", "y" ) );
        Assert.True( set.Rules.Select( rule => rule.Id ).SequenceEqual( [ first.Id, second.Id ] ) && moved.Rules.Select( rule => rule.Id ).SequenceEqual( [ second.Id, first.Id ] ),
            "Moving a rule changed the set it started from or did not reorder it" );
        Assert.True( moved.Find( first.Id )!.Enabled && !disabled.Find( first.Id )!.Enabled && named.Rules[ 0 ].Name == "Second" && disabled.Rules[ 0 ].Name == "b+",
            "Enabling or replacing a rule changed another set or another rule" );
        Assert.True( inserted.Rules.Select( rule => rule.Pattern ).SequenceEqual( [ "b+", "x", "a" ] ) && inserted.Remove( first.Id ).Rules.Select( rule => rule.Pattern ).SequenceEqual( [ "b+", "x" ] ),
            "Inserting or removing a rule did not keep the order of the others" );
        var many = new TransformRuleSet( Enumerable.Range( 0, 500 ).Select( index => LiteralRule( "w" + index, "v" ) ) );
        Assert.True( many.Rules.Length == 500 && many.Validate().IsEmpty, "A large rule set was limited or refused" );
        var unusableId = ErrorText.Format( PreparationText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength );
        Assert.True( Refusal( () => set.Add( first with
        {
            Name = "Copy"
        } ) ) == unusableId && Refusal( () => set.Add( first with
        {
            Id = "two words"
        } ) ) == unusableId,
            "A repeated or unusable id was accepted" );
        Assert.True( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
        {
            Name = "\t"
        } ) ) == ErrorText.Format( PreparationText.TransformRuleNameNotValid, TransformRuleSet.MaximumNameLength ), "A blank name was accepted" );
        Assert.True( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
        {
            Pattern = new string( 'p', TransformRuleSet.MaximumTextLength + 1 )
        } ) ) == ErrorText.Format( PreparationText.TransformRuleTextTooLong, "a", TransformRuleSet.MaximumTextLength ),
            "An overlong pattern was accepted" );
        Assert.True( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
        {
            Scope = TransformScope.Listed( [ TransformChapter, TransformChapter ] )
        } ) ) == ErrorText.Format( PreparationText.TransformRuleScopeNotValid, "a" ),
            "A scope that lists a path twice was accepted" );
    }

    // Issue #454 (validation): each rule that cannot run is named with its reason, enabled or not, so an editor can mark
    // every unfinished rule, while only an enabled one stops a preview.
    [ Fact( DisplayName = "Validation names each rule that cannot run with its reason, a regular expression writes its groups, and only an enabled invalid rule stops a preview" ) ]
    public async Task IdentifiesInvalidRules()
    {
        TextTransformRule[] rules = [ TextTransformRule.Create( "Empty", TextMatchKind.Literal, "", "x" ),
            TextTransformRule.Create( "Broken", TextMatchKind.Regex, "(ab", "x" ),
            TextTransformRule.Create( "Dollar", TextMatchKind.Regex, "(a)", "$2" ),
            TextTransformRule.Create( "Named", TextMatchKind.Regex, "(?<word>a)", "${word}$$ ${other}" ),
            TextTransformRule.Create( "Control", TextMatchKind.Literal, "a", "\u0001" ),
            TextTransformRule.Create( "Nowhere", TextMatchKind.Literal, "a", "b" )with
        {
            Scope = TransformScope.Listed( [] )
        },
            TextTransformRule.Create( "Groups", TextMatchKind.Regex, "(?<word>a)(b)", "${word}$1$2$0$&$$" ) ];
        var problems = new TransformRuleSet( rules ).Validate();
        Assert.True( problems.Select( problem => problem.RuleId ).SequenceEqual( rules.Take( 6 ).Select( rule => rule.Id ) ) && problems.Select( problem => problem.Message ).SequenceEqual( [ ErrorText.Format( PreparationText.TransformRuleNeedsPattern, "Empty" ),
            ErrorText.Format( PreparationText.TransformRuleInvalidRegex, "Broken", 3 ),
            ErrorText.Format( PreparationText.TransformRuleUnsupportedSubstitution, "Dollar", "$2" ),
            ErrorText.Format( PreparationText.TransformRuleUnsupportedSubstitution, "Named", "${other}" ),
            ErrorText.Format( PreparationText.TransformRuleReplacementNotText, "Control" ),
            ErrorText.Format( PreparationText.TransformRuleListsNoResources, "Nowhere" ) ] ),
            "A rule that cannot run was not named with its reason, or a rule that can was" );
        Assert.True( DerivedBody( PreviewBody( "<p>ab</p>", rules[ 6 ] ) ) == "<p>abaabab$</p>", "A named or numbered group, the whole match or a dollar sign was not written" );
        Assert.True( DerivedBody( PreviewBody( "<p>ab</p>", rules[ 1 ] with
        {
            Enabled = false
        }, LiteralRule( "a", "c" ) ) ) == "<p>cb</p>" && await PreviewRefusal( "<p>ab</p>", rules[ 1 ] ) == problems[ 1 ].Message,
            "A disabled invalid rule stopped the preview, or an enabled one ran" );
    }

    // Issue #675, macOS run 2935: the matcher exhausted the regex deadline on a plain word.
    [ Fact( DisplayName = "Literal replacements have no regex deadline and treat metacharacters as text" ) ]
    public void LiteralMatchDeadline()
    {
        var rule = LiteralRule( "taste.+", "$1" );
        Assert.Equal( Regex.InfiniteMatchTimeout, TextRuleMatcher.Pattern( rule ).MatchTimeout );
        Assert.Equal( "<p>$1 taste!</p>", DerivedBody( PreviewBody( "<p>Taste.+ taste!</p>", rule ) ) );
    }

    // Issue #454 (bounded execution, catastrophic patterns): a user pattern cannot stall a preview: a nested repetition runs
    // in linear time, a back-reference that has to backtrack is stopped by the match timeout and refused, and a rule that
    // matches more often than a preview lists is refused rather than listed in part.
    [ Fact( DisplayName = "A catastrophic pattern runs in linear time or is stopped and refused, and a rule that matches too often is refused" ) ]
    public async Task BoundsRegexTime()
    {
        var nested = PreviewBody( "<p>" + new string( 'a', 50_000 ) + "!</p>", RegexRule( "(a+)+$", "x" ) );
        Assert.True( nested is { TotalMatches: 0, Resources.IsEmpty: true }, "A nested repetition matched" );
        Assert.True( await PreviewRefusal( "<p>" + new string( 'a', 40 ) + "!</p>", RegexRule( "(a+)+\\1$", "x" ) ) == ErrorText.Format( PreparationText.TransformRuleTimedOut, "(a+)+\\1$", TransformChapter ), "A backtracking pattern was not stopped" );
        Assert.True( await PreviewRefusal( "<p>" + new string( 'x', TransformPipeline.MaximumMatchesPerRule + 1 ) + "</p>", LiteralRule( "x", "y" ) ) == ErrorText.Format( PreparationText.TransformRuleTooManyMatches, "x", TransformPipeline.MaximumMatchesPerRule ),
            "A rule that matches too often was listed" );
    }

    // Issue #454 (markup boundary, safe replacement): a rule reads each text node of the body on its own, so no match crosses
    // an element and no tag, attribute, comment, head, script, formula or note label changes; references read as their
    // characters and replacements are escaped, so the markup stays exactly as it was.
    [ Fact( DisplayName = "Rules change body text node by node: markup, attributes, comments, the head, scripts, formulas and note labels stay, references read as text and replacements are escaped" ) ]
    public void ChangesBodyTextOnly()
    {
        const string body = "<p class='ab'>a<b>b</b> a&amp;b <!-- ab --><a href='#n1' role='doc-noteref'>ab</a></p><pre>ab</pre><script>var ab;</script>" + "<math xmlns='http://www.w3.org/1998/Math/MathML'><mi>ab</mi></math><p>&lt;ab&gt;</p>";
        var source = XhtmlSource( body ).Replace( "<title></title>", "<title>ab</title>", StringComparison.Ordinal );
        var words = PreviewRule( LiteralRule( "ab", "X" ) );
        Assert.True( words.Resources.Single().After == source.Replace( "<pre>ab</pre>", "<pre>X</pre>", StringComparison.Ordinal ).Replace( "&lt;ab&gt;", "&lt;X&gt;", StringComparison.Ordinal ), "A rule changed markup, an attribute, a comment, the head, a script, a formula or a note label, or matched across an element" );
        var escaped = PreviewRule( LiteralRule( "a&b", "x<y>&z" ) );
        Assert.True( escaped.Findings.Single() is { Original: { } range, Before: "a&b", After: "x<y>&z" } && source.Substring( range.Offset, range.Length ) == "a&amp;b" && escaped.Resources.Single().After.Contains( " x&lt;y&gt;&amp;z ", StringComparison.Ordinal ),
            "A reference was not read as its character, or a replacement was not escaped" );
        Assert.True( DerivedBody( PreviewBody( "<p>a</p>", LiteralRule( "a", "\r" ) ) ) == "<p>&#13;</p>", "A carriage return was written raw, so it would read back as a line feed" );
        return;
        TextTransformPreview PreviewRule( TextTransformRule rule ) => TransformPipeline.Preview( new TransformRuleSet( [ rule ] ), [ new( TransformChapter, source ) ], ct: TestContext.Current.CancellationToken );
    }

    // Issue #454 (zero-length): an empty match is counted and skipped, never written, so a pattern that can match nothing
    // cannot insert text at every position; whole words are judged as Find judges them.
    [ Fact( DisplayName = "Empty matches are counted and skipped rather than written, and a whole-word rule skips matches inside words" ) ]
    public void SkipsEmptyMatches()
    {
        var stars = PreviewBody( "<p>axxb</p>", RegexRule( "x*", "-" ) );
        Assert.True( DerivedBody( stars ) == "<p>a-b</p>" && stars.RuleSummaries.Single() is { Matches: 1, Changes: 1, EmptyMatches: 3 }, "An empty match was written or not counted" );
        var anchors = PreviewBody( "<p>word</p>", RegexRule( "\\b", "|" ), RegexRule( "^", "^" ) );
        Assert.True( anchors.Findings.IsEmpty && anchors.Resources.IsEmpty && anchors.AcceptAll( ct: TestContext.Current.CancellationToken ).IsEmpty && anchors.RuleSummaries.Select( summary => summary.EmptyMatches ).SequenceEqual( [ 2, 1 ] ),
            "A rule that matches only positions changed the chapter" );
        Assert.True( DerivedBody( PreviewBody( "<p>cat concat cat_s cats Cat</p>", LiteralRule( "cat", "dog" ) with
        {
            WholeWord = true
        } ) ) == "<p>dog concat cat_s cats dog</p>", "A whole-word rule changed part of a word" );
    }

    // Issue #454 (Unicode): rules read whole characters, including combining marks, Serbian Cyrillic and Latin case and
    // astral characters written raw or as references; a pattern or replacement that would split one is refused, never written.
    [ Fact( DisplayName = "Rules read Unicode text whole and refuse a pattern or a replacement that would split a character" ) ]
    public async Task PreservesUnicode()
    {
        var stress = PreviewBody( "<p>ру́ка и мле́ко</p>", RegexRule( "́", "" ) );
        Assert.True( DerivedBody( stress ) == "<p>рука и млеко</p>" && stress.Findings.Length == 2, "A combining mark was not removed on its own" );
        Assert.True( DerivedBody( PreviewBody( "<p>Ђаво и ђаво, ČAŠA и čaša</p>", LiteralRule( "ђаво", "враг" ), LiteralRule( "čaša", "šolja" ) ) ) == "<p>враг и враг, šolja и šolja</p>", "Serbian Cyrillic or Latin text was not matched regardless of case" );
        var source = XhtmlSource( "<p>a\U0001F600b&#x1F600;c</p>" );
        var faces = TransformPipeline.Preview( new TransformRuleSet( [ LiteralRule( "\U0001F600", "*" ) ] ), [ new( TransformChapter, source ) ], ct: TestContext.Current.CancellationToken );
        Assert.True( faces.Findings.Select( finding => source.Substring( finding.Original!.Offset, finding.Original.Length ) ).SequenceEqual( [ "\U0001F600", "&#x1F600;" ] ) && DerivedBody( faces ) == "<p>a*b*c</p>",
            "An astral character was not anchored to its raw or referenced source" );
        Assert.True( await PreviewRefusal( "<p>a\U0001F600</p>", RegexRule( ".", "x" ) ) == ErrorText.Format( PreparationText.TransformRuleSplitsCharacter, ".", TransformChapter ) && await PreviewRefusal( "<p>\U0001F600</p>", RegexRule( "(.)(.)", "$2$1" ) ) == ErrorText.Format( PreparationText.TransformRuleSplitsCharacter, "(.)(.)", TransformChapter ),
            "A rule split a surrogate pair" );
    }

    // Issue #454 (rule ordering, original/derived anchors): each rule reads what the rules before it wrote, so a match of
    // written or joined text has no range in the original source and names the changes it reads, while every other match
    // keeps its exact original range.
    [ Fact( DisplayName = "Each rule reads the text earlier rules wrote, and a match of written or joined text is derived from the changes it reads" ) ]
    public void RunsRulesInOrder()
    {
        var start = XhtmlSource( "<p>ab</p>" ).IndexOf( "ab", StringComparison.Ordinal );
        var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ), LiteralRule( "c", "c" ) );
        var findings = chain.Findings;
        Assert.True( findings.Length == 3 && findings[ 0 ].Original == new SourceTextRange( start, 1 ) && findings[ 1 ].DerivedOnly && findings[ 1 ].DependsOn.SequenceEqual( [ 1 ] ) && findings[ 2 ].Original == new SourceTextRange( start + 1, 1 ) && findings[ 2 ].DependsOn.IsEmpty,
            "A match was anchored in the wrong source" );
        Assert.True( DerivedBody( chain ) == "<p>cc</p>" && chain.TotalMatches == 5 && chain.RuleSummaries.Select( summary => ( summary.Matches, summary.Changes ) ).SequenceEqual( [ ( 1, 1 ), ( 2, 2 ), ( 2, 0 ) ] ),
            "A rule did not read the output of the rules before it, or a count is wrong" );
        Assert.True( chain.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().Stages.Single().Changes.Single() is { Start: var changed, Length: 2, Before: "ab", After: "cc" } && changed == start,
            "The changes are not stated in the coordinates of the original source" );
        var joined = PreviewBody( "<p>a-b -ab</p>", LiteralRule( "-", "" ), LiteralRule( "ab", "X" ) );
        Assert.True( DerivedBody( joined ) == "<p>X X</p>" && joined.Findings[ 2 ].DependsOn.SequenceEqual( [ 1 ] ) && joined.Findings[ 2 ].DerivedOnly && joined.Findings[ 3 ] is { DerivedOnly: false, DependsOn.IsEmpty: true },
            "Text joined by a deletion inside a match, or next to one, was anchored wrongly" );
    }

    // Issue #454 (reject/accept individually): any subset of changes can be written, provided it holds the earlier changes
    // whose text its changes read, and accepting all of them reproduces the preview exactly.
    [ Fact( DisplayName = "Accepting a subset writes exactly the accepted changes, refuses a change without the earlier change it reads, and accepting all reproduces the preview" ) ]
    public async Task AppliesAcceptedChanges()
    {
        var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
        Assert.True( AcceptedBody( chain, 1 ) == "<p>bb</p>" && AcceptedBody( chain, 3 ) == "<p>ac</p>" && AcceptedBody( chain, 1, 2 ) == "<p>cb</p>" && AcceptedBody( chain, 1, 3 ) == "<p>bc</p>",
            "A subset wrote other changes than the accepted ones" );
        Assert.True( chain.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After == chain.Resources.Single().After && chain.Accept( [], ct: TestContext.Current.CancellationToken ).IsEmpty,
            "Accepting every change or none did not match the preview" );
        Assert.True( await TransformRefusal( () => Task.FromResult( chain.Accept( [ 2 ], ct: TestContext.Current.CancellationToken ) ) ) == ErrorText.Format( PreparationText.TransformChangeNeedsEarlierChange, 2, 1 ),
            "A change was written without the change whose text it reads" );
        var joined = PreviewBody( "<p>a-b -ab</p>", LiteralRule( "-", "" ), LiteralRule( "ab", "X" ) );
        Assert.True( AcceptedBody( joined, 4 ) == "<p>a-b -X</p>" && AcceptedBody( joined, 2, 4 ) == "<p>a-b X</p>" && AcceptedBody( joined, 1, 3 ) == "<p>X -ab</p>", "A subset next to or around a deletion wrote other text than the accepted changes" );
    }

    // Issue #454 (reject/accept individually, original/derived anchors): the rule editor accepts and rejects one change at a
    // time, so its selection takes along the earlier changes an accepted change reads and the later changes that read a
    // rejected one, transitively, and can therefore always be applied without a refusal.
    [ Fact( DisplayName = "Accepting a change accepts the changes it reads and rejecting one rejects every change that reads it, so a selection always applies" ) ]
    public void IncludesPrerequisites()
    {
        var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
        var all = TextTransformSelection.All( chain );
        var none = TextTransformSelection.None( chain );
        Assert.True( all.Accepted.SequenceEqual( [ 1, 2, 3 ] ) && none.Accepted.IsEmpty && none.Accept( 2 ).Accepted.SequenceEqual( [ 1, 2 ] ) && none.Accept( 3 ).Accepted.SequenceEqual( [ 3 ] ),
            "Accepting a change did not take along exactly the change it reads" );
        Assert.True( all.Reject( 1 ).Accepted.SequenceEqual( [ 3 ] ) && all.Reject( 2 ).Accepted.SequenceEqual( [ 1, 3 ] ) && all.Accepted.Count == 3,
            "Rejecting a change did not take along exactly the changes that read it, or changed the selection it started from" );
        Assert.True( BodyOf( chain.Accept( all.Reject( 1 ).Accepted, ct: TestContext.Current.CancellationToken ).Single().After ) == "<p>ac</p>" && BodyOf( chain.Accept( none.Accept( 2 ).Accepted, ct: TestContext.Current.CancellationToken ).Single().After ) == "<p>cb</p>",
            "A selection did not apply as the changes it holds" );
        var three = PreviewBody( "<p>a</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ), LiteralRule( "c", "d" ) );
        Assert.True( TextTransformSelection.None( three ).Accept( 3 ).Accepted.SequenceEqual( [ 1, 2, 3 ] ) && TextTransformSelection.All( three ).Reject( 1 ).Accepted.IsEmpty,
            "A chain of changes was not followed to its end" );
        Assert.True( OutOfRange( () => none.Accept( 0 ) ) && OutOfRange( () => none.Reject( 4 ) ), "A change number outside the preview was accepted" );
        return;
        static bool OutOfRange( Action action )
        {
            try
            {
                action();
                return false;
            }
            catch ( ArgumentOutOfRangeException )
            {
                return true;
            }
        }
    }

    // Issue #454 (preview exact original/derived anchors, Unicode): the editor's before/after compare shows each change in its
    // source as the accepted changes leave it, a rejected change as unchanged text, a change that reads only written text
    // where its original text lies, and never a broken surrogate pair at the edge of the excerpt.
    [ Fact( DisplayName = "A change is compared in its source before and with the accepted changes, a rejected change reads unchanged and a derived change shows its original text" ) ]
    public void ComparesSourceText()
    {
        var dashes = PreviewBody( "<p>Ново -- старо -- 😀x Đorđe</p>", LiteralRule( "--", "—" ) );
        var first = TextTransformSelection.All( dashes ).Compare( 1, 100, ct: TestContext.Current.CancellationToken );
        Assert.True( first is { Accepted: true, Path: TransformChapter } && Marked( first.Before, first.BeforeChange ) == "--" && Marked( first.After, first.AfterChange ) == "—" && first.After.Contains( "Ново — старо — 😀x Đorđe", StringComparison.Ordinal ),
            "An accepted change was not shown with its replacement in the source" );
        var rejected = TextTransformSelection.All( dashes ).Reject( 1 );
        var unchanged = rejected.Compare( 1, 100, ct: TestContext.Current.CancellationToken );
        var other = rejected.Compare( 2, 100, ct: TestContext.Current.CancellationToken );
        Assert.True( !unchanged.Accepted && Marked( unchanged.After, unchanged.AfterChange ) == "--" && other.Accepted && Marked( other.After, other.AfterChange ) == "—" && other.After.Contains( "Ново -- старо — 😀x", StringComparison.Ordinal ),
            "A rejected change was shown as written, or another change lost its place" );
        var edge = TextTransformSelection.All( dashes ).Compare( 2, 2, ct: TestContext.Current.CancellationToken );
        Assert.True( Paired( edge.Before ) && Paired( edge.After ) && edge.Before.EndsWith( "😀", StringComparison.Ordinal ) && edge.After.EndsWith( "😀", StringComparison.Ordinal ),
            "An excerpt split a surrogate pair at its edge" );
        var chain = PreviewBody( "<p>a b</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
        Assert.True( chain.Findings[ 1 ].DerivedOnly, "The second change does not read written text" );
        var derived = TextTransformSelection.All( chain ).Compare( 2, 100, ct: TestContext.Current.CancellationToken );
        var alone = TextTransformSelection.All( chain ).Reject( 2 ).Compare( 2, 100, ct: TestContext.Current.CancellationToken );
        Assert.True( Marked( derived.Before, derived.BeforeChange ) == "a" && Marked( derived.After, derived.AfterChange ) == "c" && !alone.Accepted && Marked( alone.After, alone.AfterChange ) == "b",
            "A derived change was not shown where its original text lies, or with only the changes accepted" );
        return;
        string Marked( string text, SourceTextRange range ) => text.Substring( range.Offset, range.Length );
        static bool Paired( string text ) => Enumerable.Range( 0, text.Length ).All( index => char.IsHighSurrogate( text[ index ] ) ? index + 1 < text.Length && char.IsLowSurrogate( text[ index + 1 ] ) : !char.IsLowSurrogate( text[ index ] ) || ( index > 0 && char.IsHighSurrogate( text[ index - 1 ] ) ) );
    }

    // Issue #454 (scope): a rule with listed resources changes only them, and a listed path that is not a content document
    // of the preview is refused by name instead of being ignored.
    [ Fact( DisplayName = "A rule with listed resources changes only those documents and refuses a listed path that is not one of them" ) ]
    public async Task ScopesResources()
    {
        TransformSource[] documents = [ new( "a.xhtml", XhtmlSource( "<p>x</p>" ) ), new( "b.xhtml", XhtmlSource( "<p>x</p>" ) ) ];
        Assert.True( TransformPipeline.Preview( ListedRules( "b.xhtml" ), documents, ct: TestContext.Current.CancellationToken ).Resources.Select( resource => resource.Path ).SequenceEqual( [ "b.xhtml" ] ), "A listed scope changed a document it does not list" );
        Assert.True( await TransformRefusal( () => Task.FromResult( TransformPipeline.Preview( ListedRules( "styles/book.css" ), documents, ct: TestContext.Current.CancellationToken ) ) ) == ErrorText.Format( PreparationText.TransformRuleResourceNotContent, "x", "styles/book.css" ),
            "A listed path that is not a content document was ignored" );
        return;
        TransformRuleSet ListedRules( string path ) => new( [ LiteralRule( "x", "y" ) with
        {
            Scope = TransformScope.Listed( [ path ] )
        } ] );
    }

    // Issue #585 (project persistence of the rule editors' rules) and #598 (plan persistence): a project's workspace state
    // keeps its text, CSS and HTML rules and its automation plan as their files' stable text, and drops a file that is no
    // longer readable rather than failing to open the project. Since the rules left Core (#649, owner direction of
    // 2026-12-15) Core carries these files as text and their owner rereads them when a project opens, so the check reads the
    // state as the host does: WorkspaceState.Restore, then SavedRuleFiles.Restore. The assertions are the original ones.
    [ Fact( DisplayName = "A project's workspace state keeps its rules files and automation plan and drops one that can no longer be read" ) ]
    public void PersistsWorkspaceRules()
    {
        var text = TransformRuleFile.Serialize( new TransformRuleSet( [ TextTransformRule.Create( "Dashes", TextMatchKind.Literal, "--", "—" ) ] ) );
        var css = CssTransformRuleFile.Serialize( new CssTransformRuleSet( [ CssRule( "p.note", "text-align: right" ) ] ) );
        var plan = AutomationPlanFile.Serialize( AutomationHeadingPlan() );
        var restored = Reopened( new()
        {
            TextTransformRules = text,
            CssTransformRules = css,
            AutomationPlan = plan
        } );
        Assert.True( restored.TextTransformRules == text && restored.CssTransformRules == css && restored.HtmlTransformRules is null && restored.AutomationPlan == plan, "The rules files or the plan did not come back with the workspace state" );
        var damaged = Reopened( new()
        {
            TextTransformRules = "{",
            CssTransformRules = text,
            HtmlTransformRules = "{\"format\":\"something-else\"}",
            AutomationPlan = text
        } );
        Assert.True( damaged is { TextTransformRules: null, CssTransformRules: null, HtmlTransformRules: null, AutomationPlan: null }, "A damaged file or one of another kind was kept" );
        return;
        static WorkspaceState Reopened( WorkspaceState saved )
        {
            var state = WorkspaceState.Restore( saved, null, null, false );
            SavedRuleFiles.Restore( state );
            return state;
        }
    }

    // Issue #585 (import/export buttons reusing the bounded rule file codecs): the rule editors export through one writer
    // for every kind of rules file, which writes the .bprules file atomically and never over a protected input or under
    // another extension.
    [ Fact( DisplayName = "A rules file of any kind is written atomically as .bprules and never over a protected input or under another extension" ) ]
    public async Task WritesRulesAtomically()
    {
        await WithExportDirectoryAsync( "bookproof-rules-",
            async directory =>
        {
            var path = Path.Combine( directory, "rules" + TransformRuleFile.FileExtension );
            var rules = new TransformRuleSet( [ TextTransformRule.Create( "Dashes", TextMatchKind.Literal, "--", "—" ) ] );
            await TransformRuleFile.WriteAsync( TransformRuleFile.Serialize( rules ), path, [], ct: TestContext.Current.CancellationToken );
            var written = await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( TransformRuleFile.Serialize( TransformRuleFile.Parse( written ) ) == written, "The written rules did not read back" );
            Assert.True( await OutputRefusal( () => TransformRuleFile.WriteAsync( "{}", path, [ path ], ct: TestContext.Current.CancellationToken ) ) == PreparationText.TheTransformRulesFileMustUseADifferentPath && await OutputRefusal( () => TransformRuleFile.WriteAsync( "{}", Path.Combine( directory, "rules.json" ), [], ct: TestContext.Current.CancellationToken ) ) == PreparationText.ChooseTransformRulesDestination && await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken ) == written && !File.Exists( Path.Combine( directory, "rules.json" ) ),
                "A protected or misnamed destination was written" );
        } );
    }

    // Issue #454 (import/export, round-trip): a rules file holds every field of every rule in order, reads back to an equal
    // set and writes the same text again; a newer, foreign, malformed or unusable file is refused with its reason.
    [ Fact( DisplayName = "Transform rules files round-trip every rule exactly in a stable text and refuse newer, foreign, malformed and unusable files" ) ]
    public void RoundTripsTransformRules()
    {
        var rules = new TransformRuleSet( [ LiteralRule( "--", "—" ),
            TextTransformRule.Create( "Navodnici „i“ ćirilica", TextMatchKind.Regex, "\"([^\"]*)\"", "„$1“" )with
{
    Enabled = false, MatchCase = true, WholeWord = true, Scope = TransformScope.Listed( [ TransformChapter, "Text/b.xhtml" ] )
} ] );
        var text = TransformRuleFile.Serialize( rules );
        var read = TransformRuleFile.Parse( text );
        Assert.True( read.Equals( rules ) && TransformRuleFile.Serialize( read ) == text && TransformRuleFile.Parse( TransformRuleFile.Serialize( TransformRuleSet.Empty ) ).Rules.IsEmpty, "A rules file did not read back to the same rules or the same text" );
        Assert.True( new[]
        {
            "\"format\": \"bookproof-transform-rules\"", "\"version\": 1", "\"kind\": \"text\"", "\"match\": \"regex\"", "\"scope\": \"listedResources\""
        }.All( member => text.Contains( member, StringComparison.Ordinal ) ), "The file does not name its format, version, rule kind, match or scope" );
        Assert.True( Read( Edited( "\"version\": 1", "\"version\": 2" ) ) == ErrorText.Format( PreparationText.UnsupportedTransformRulesVersion, 2 ), "A newer file was read" );
        Assert.True( Read( Edited( "\"kind\": \"text\"", "\"kind\": \"css\"" ) ) == ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, "css" ), "An unknown kind of rule was read as a text rule" );
        Assert.True( Read( Edited( rules.Rules[ 1 ].Id, rules.Rules[ 0 ].Id ) ) == ErrorText.Format( PreparationText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ), "A repeated id was read" );
        Assert.True( Read( new string( ' ', TransformRuleFile.MaximumCharacters + 1 ) ) == ErrorText.Format( PreparationText.TheTransformRulesFileIsTooLarge, TransformRuleFile.MaximumCharacters ), "An oversized file was read" );
        string[] damaged = [ Edited( "bookproof-transform-rules", "bookproof-print-profile" ),
            Edited( "\"version\": 1", "\"version\": \"1\"" ),
            Edited( "\"enabled\"", "\"color\": 1, \"enabled\"" ),
            Edited( "\"pattern\"", "\"patterns\"" ),
            Edited( "\"pattern\": \"--\"", "\"pattern\": null" ),
            Edited( "\"match\": \"literal\"", "\"match\": 7" ),
            Edited( "\"paths\": []", "\"paths\": [ null ]" ),
            Edited( "\"rules\": [", "\"rules\": [ null," ),
            text[ .. ^ 2 ] ];
        var readable = Enumerable.Range( 0, damaged.Length ).Where( index => Read( damaged[ index ] ) != PreparationText.TheTransformRulesFileCannotBeRead ).ToArray();
        Assert.True( readable.Length == 0, "Damaged rules files were not refused as unreadable: " + string.Join( ", ", readable ) );
        return;
        string Read( string file ) => Refusal( () => TransformRuleFile.Parse( file ) );
        string Edited( string from, string to ) => text.Replace( from, to, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "Text, CSS and HTML use the same version-one scope fields and refuse a null path in any rule file" ) ]
    public void ValidatesRuleFileScopes()
    {
        var scope = TransformScope.Listed( [ TransformChapter ] );
        ( string Json, Func<string, TransformScope> ReadScope )[] files = [
            ( TransformRuleFile.Serialize( new( [ LiteralRule( "x", "y" ) with
            {
                Scope = scope
            } ] ) ),
                json => TransformRuleFile.Parse( json ).Rules.Single().Scope ),
            ( CssTransformRuleFile.Serialize( new( [ CssRule( "p.note", "text-align: right" ) with
            {
                Scope = scope
            } ] ) ),
                json => CssTransformRuleFile.Parse( json ).Rules.Single().Scope ),
            ( HtmlTransformRuleFile.Serialize( new( [ HtmlRule( "h1", "h2" ) with
            {
                Scope = scope
            } ] ) ),
                json => HtmlTransformRuleFile.Parse( json ).Rules.Single().Scope )
        ];

        foreach ( var ( json, readScope ) in files )
        {
            Assert.Contains( "\"scope\": \"listedResources\"", json, StringComparison.Ordinal );
            Assert.Equal( scope, readScope( json ) );
            var damaged = json.Replace( $"\"{TransformChapter}\"", "null", StringComparison.Ordinal );
            Assert.NotEqual( json, damaged );
            Assert.Equal( PreparationText.TheTransformRulesFileCannotBeRead, Refusal( () => readScope( damaged ) ) );
        }
    }

    // Issue #454 (no implicit canonical edit, unchanged original): a session dry run reads the Revision with its valid
    // drafts and leaves every resource byte of both books, every draft and the history as they were; an invalid draft
    // refuses it under the shared draft policy and is kept.
    [ Fact( DisplayName = "A session preview reads the Revision with its valid drafts and leaves both books, the drafts and the history unchanged, and an invalid draft refuses it" ) ]
    public async Task PreviewsCurrentRevision()
    {
        var drafted = await WithRevisionDraft( TransformSession(), "b.xhtml", "two", "two -- three" );
        var session = drafted.Session;
        var preview = await session.PreviewTextTransformsAsync( DashRules(), ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Findings.Select( finding => finding.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml", "b.xhtml" ] ) && preview.Resources[ 1 ].Before == drafted.Draft && preview.Resources[ 1 ].After.Contains( "Beta — two — three", StringComparison.Ordinal ),
            "The preview did not read the valid draft" );
        Assert.True( drafted.Unchanged, "The preview changed a resource, a draft or the history" );
        var invalid = ReplaceRevisionDraftText( session, "a.xhtml", "</html>", "</html><broken>" );
        var broken = invalid.Draft;
        await AssertInvalidDraftRefusedAsync( () => session.PreviewTextTransformsAsync( DashRules(), ct: TestContext.Current.CancellationToken ), invalid, broken );
        Assert.NotNull( invalid.Error );
    }

    // Issue #454 (explicit Automation transaction/Undo, unchanged original): an apply writes the accepted changes of every
    // document as one undoable step; the Original keeps its bytes, and Undo and Redo restore and rewrite both documents.
    [ Fact( DisplayName = "Applying a preview writes its changes to every document as one undo step, keeps the Original byte-identical and writes only an accepted subset" ) ]
    public async Task AppliesAllChanges()
    {
        var ( session, preview ) = await DashPreview();
        var original = session.Project.Before!.Resources.Snapshot();
        var written = await session.ApplyTextTransformsAsync( preview, ct: TestContext.Current.CancellationToken );
        Assert.True( written.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && DocumentsHold( resource => resource.After ), "The changes were not written to both documents" );
        Assert.True( OriginalKeptAfter( session, original, 1 ), "The changes were not one history step, or the Original changed" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( DocumentsHold( resource => resource.Before ) && !session.CanUndo, "Undo did not restore both documents in one step" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( DocumentsHold( resource => resource.After ), "Redo did not write the changes again" );
        var ( subset, chosen ) = await DashPreview();
        await subset.ApplyTextTransformsAsync( chosen, [ 2 ], ct: TestContext.Current.CancellationToken );
        Assert.True( subset.Project.After!.GetDocumentSource( "a.xhtml" ) == chosen.Resources[ 0 ].Before && subset.Project.After!.GetDocumentSource( "b.xhtml" ) == chosen.Resources[ 1 ].After,
            "Accepting one change wrote another" );
        return;
        bool DocumentsHold( Func<TextTransformResource, string> side ) => preview.Resources.All( resource => session.Project.After!.GetDocumentSource( resource.Path ) == side( resource ) );
    }

    // Issue #454 (stale revision guard): a preview applies only to the session and the sources it read; a later change to a
    // document it changes, an earlier apply of part of it or another session's preview refuses it and writes nothing.
    [ Fact( DisplayName = "A preview whose document changed since, that was partly applied already or that another session made is refused without a change" ) ]
    public async Task RejectsStalePreviews()
    {
        var ( session, preview ) = await DashPreview();
        var ( _, foreign ) = await DashPreview();
        var loose = TransformPipeline.Preview( DashRules(), [ .. preview.Resources.Select( resource => new TransformSource( resource.Path, resource.Before ) ) ], ct: TestContext.Current.CancellationToken );
        Assert.True( await Stale( foreign ) == ProjectsErrors.SourceTransformationChanged && await Stale( loose ) == ProjectsErrors.SourceTransformationChanged && !session.CanUndo, "Another session's preview, or a preview of loose sources, was applied" );
        var buffer = ReplaceRevisionDraftText( session, "a.xhtml", "Alpha", "Alef" );
        var draft = buffer.Draft;
        Assert.True( await Stale( preview ) == ProjectsErrors.SourceTransformationChanged && buffer.Draft == draft && buffer.Modified && !session.CanUndo && session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Resources[ 0 ].Before,
            "A preview of a document changed since was applied" );
        buffer.Discard();
        await session.ApplyTextTransformsAsync( preview, [ 1 ], ct: TestContext.Current.CancellationToken );
        var history = session.HistoryCount;
        Assert.True( await Stale( preview ) == ProjectsErrors.SourceTransformationChanged && session.HistoryCount == history, "A partly applied preview was applied again" );
        return;
        Task<string> Stale( TextTransformPreview stale ) => TransformRefusal( () => session.ApplyTextTransformsAsync( stale, ct: TestContext.Current.CancellationToken ) );
    }

    // Issue #454 (cancel): a cancelled dry run or apply stops with nothing written, so a long preview can be abandoned safely.
    [ Fact( DisplayName = "A cancelled preview or apply stops and leaves the Revision and the history as they were" ) ]
    public async Task CancelsWithoutChanges()
    {
        var ( session, preview ) = await DashPreview();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Assert.True( await TransformCanceled( () => session.PreviewTextTransformsAsync( DashRules(), cancellation.Token ) ) && await TransformCanceled( () => Task.FromResult( TransformPipeline.Preview( DashRules(), [ new( "a.xhtml", preview.Resources[ 0 ].Before ) ], cancellation.Token ) ) ) && await TransformCanceled( () => session.ApplyTextTransformsAsync( preview, null, cancellation.Token ) ),
            "A cancelled preview or apply ran to its end" );
        Assert.True( !session.CanUndo && session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Resources[ 0 ].Before, "A cancelled apply changed the Revision" );
    }

    /// <summary>An enabled literal rule that ignores case, named after its pattern.</summary>
    private static TextTransformRule LiteralRule( string pattern, string replacement ) => TextTransformRule.Create( pattern, TextMatchKind.Literal, pattern, replacement );
    /// <summary>An enabled regular expression rule that ignores case, named after its pattern.</summary>
    private static TextTransformRule RegexRule( string pattern, string replacement ) => TextTransformRule.Create( pattern, TextMatchKind.Regex, pattern, replacement );
    /// <summary>A dry run of the rules, in order, over one chapter whose body holds <paramref name = "body"/>.</summary>
    private static TextTransformPreview PreviewBody( string body, params TextTransformRule[] rules ) => TransformPipeline.Preview( new TransformRuleSet( rules ), [ new( TransformChapter, XhtmlSource( body ) ) ], ct: TestContext.Current.CancellationToken );
    /// <summary>The chapter's body after every change of a one-chapter preview.</summary>
    private static string DerivedBody( TextTransformPreview preview ) => BodyOf( preview.Resources.Single().After );
    /// <summary>The chapter's body once only the accepted changes of a one-chapter preview are written.</summary>
    private static string AcceptedBody( TextTransformPreview preview, params int[] accepted ) => BodyOf( preview.Accept( accepted, ct: TestContext.Current.CancellationToken ).Single().After );
    /// <summary>The markup between the body tags of <paramref name = "source"/>.</summary>
    private static string BodyOf( string source )
    {
        var start = source.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length;
        return source[ start .. source.LastIndexOf( "</body>", StringComparison.Ordinal ) ];
    }

    /// <summary>The message a dry run over one chapter is refused with, or an empty text when it runs.</summary>
    private static Task<string> PreviewRefusal( string body, params TextTransformRule[] rules ) => TransformRefusal( () => Task.FromResult( PreviewBody( body, rules ) ) );
    /// <summary>Whether an operation stops because its cancellation was requested.</summary>
    private static async Task<bool> TransformCanceled( Func<Task> operation )
    {
        try
        {
            await operation();
            return false;
        }
        catch ( OperationCanceledException )
        {
            return true;
        }
    }

    /// <summary>The body the changes of an element preview write in its only changed document: every change, or the numbered ones.</summary>
    private static string WrittenBody<TRules, TFinding>( ElementTransformPreview<TRules, TFinding> preview, params int[] numbers )
        where TFinding : IElementTransformFinding<TFinding> => BodyOf( ( numbers.Length == 0 ? preview.AcceptAll( ct: TestContext.Current.CancellationToken ) : preview.Accept( numbers, ct: TestContext.Current.CancellationToken ) ).Single().After ).Trim();
    /// <summary>Whether a reader of another kind of rules file refuses a text rules file by its kind and a file of a newer version by its version.</summary>
    private static bool RefusesForeignRuleFiles( string text, Func<string, string> read ) => read( TransformRuleFile.Serialize( DashRules() ) ) == ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, "text" ) && read( text.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ) ) == ErrorText.Format( PreparationText.UnsupportedTransformRulesVersion, 2 );
    /// <summary>One rule that writes each double hyphen as an em dash.</summary>
    private static TransformRuleSet DashRules() => new( [ LiteralRule( "--", "—" ) ] );
    /// <summary>A session whose Original holds one chapter and whose Revision holds two, each with one double hyphen.</summary>
    private static Task<EditingSession> TransformSession() => ChapterSession( ( "a.xhtml", "<p>Alpha - one</p>" ), ( "a.xhtml", "<p>Alpha -- one</p>" ), ( "b.xhtml", "<p>Beta -- two</p>" ) );
    /// <summary>A review session whose Original holds one chapter and whose Revision holds the given chapters.</summary>
    private static async Task<EditingSession> ChapterSession( ( string Path, string Body ) original, params ( string Path, string Body )[] revision ) => new( new ReviewProject
    {
        Before = await ChapterBook( original ),
        After = await ChapterBook( revision )
    } );
    /// <summary>
    /// A review session whose Revision has one valid draft, with both books, the draft and the change version as they stood
    /// before a preview, which the preview must leave as they were.
    /// </summary>
    private sealed record DraftedSession( EditingSession Session, IReadOnlyDictionary<string, ImmutableArray<byte>> Original, IReadOnlyDictionary<string, ImmutableArray<byte>> Revision, SourceBuffer Buffer, string Draft, long Version )
    {
        /// <summary>Whether both books, the draft, the change version and the empty history are as they stood.</summary>
        public bool Unchanged => SameBooks( Session, Original, Revision ) && Buffer.Draft == Draft && Buffer.Modified && Session.ChangeVersion == Version && !Session.CanUndo;
    }

    /// <summary>Opens a valid Revision draft that replaces one text of a document, recording what a later preview must leave as it was.</summary>
    private static async Task<DraftedSession> WithRevisionDraft( Task<EditingSession> created, string path, string before, string after )
    {
        var session = await created;
        var ( original, revision ) = BookSnapshots( session );
        var buffer = ReplaceRevisionDraftText( session, path, before, after );
        return new( session, original, revision, buffer, buffer.Draft, session.ChangeVersion );
    }

    /// <summary>
    /// Applies the accepted changes of a reviewed preparation over a session with one valid draft and checks that it wrote
    /// exactly the given texts into a.xhtml and b.xhtml as one step after the draft's own, kept the Original, and that one Undo
    /// restores both documents as the preview read them.
    /// </summary>
    private static async Task CheckPreparationApplied<TOptions, TFinding>( DraftedSession drafted, PreparationPreview<TOptions, TFinding> preview, IEnumerable<int> accepted, params ( string Path, string Text )[] expected )
    {
        var session = drafted.Session;
        var written = await preview.ApplyAsync( session, accepted, ct: TestContext.Current.CancellationToken );
        Assert.True( written.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && expected.All( text => RevisionHolds( session, text.Path, text.Text ) ),
            "Apply did not write exactly the accepted changes: " + session.Project.After!.GetDocumentSource( "a.xhtml" ) );
        // The valid draft the preview read is committed as its own step first, so one Undo takes back exactly the preparation.
        Assert.True( OriginalKeptAfter( session, drafted.Original, 2 ), "Apply was not one step, or the Original changed" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Documents[ 0 ].Before && session.Project.After!.GetDocumentSource( "b.xhtml" ) == drafted.Draft && session.CanUndo,
            "Undo did not restore both documents as the preview read them in one step" );
    }

    /// <summary>Edits a document after a reviewed preparation's preview and checks that applying the preview is then refused with nothing written.</summary>
    private static async Task CheckStalePreparationRefused<TOptions, TFinding>( EditingSession session,
        PreparationPreview<TOptions, TFinding> preview,
        int[] accepted,
        ( string Path, string Before, string After ) edit,
        IReadOnlyDictionary<string, ImmutableArray<byte>> original,
        IReadOnlyDictionary<string, ImmutableArray<byte>> revision )
    {
        var buffer = ReplaceRevisionDraftText( session, edit.Path, edit.Before, edit.After );
        Assert.True( await TransformRefusal( () => preview.ApplyAsync( session, accepted, ct: TestContext.Current.CancellationToken ) ) == ProjectsErrors.SourceTransformationChanged && buffer.Modified && !session.CanUndo && SameBooks( session, original, revision ),
            "A preview of a document changed since was applied" );
    }

    /// <summary>Whether the session's history holds the given number of steps and its Original still holds the captured resource bytes.</summary>
    private static bool OriginalKeptAfter( EditingSession session, IReadOnlyDictionary<string, ImmutableArray<byte>> original, int steps ) => session.HistoryCount == steps && SameResources( original, session.Project.Before!.Resources.Snapshot() );
    /// <summary>Whether a Revision document's source holds the given text.</summary>
    private static bool RevisionHolds( EditingSession session, string path, string text ) => session.Project.After!.GetDocumentSource( path ).Contains( text, StringComparison.Ordinal );
    /// <summary>A fresh transform session and its preview of the dash rule, which changes both chapters of the Revision.</summary>
    private static async Task<( EditingSession Session, TextTransformPreview Preview )> DashPreview()
    {
        var session = await TransformSession();
        return ( session, await session.PreviewTextTransformsAsync( DashRules(), ct: TestContext.Current.CancellationToken ) );
    }
}
