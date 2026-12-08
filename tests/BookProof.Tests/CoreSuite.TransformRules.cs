using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// The shared engine for ordered text transform rules (#454): the rule set, the dry run over XHTML text, the replay of
// accepted changes, the rules file and the explicit apply through the editing session.
internal sealed partial class CoreSuite
{
    private const string TransformChapter = "a.xhtml";

    private async Task TransformRuleChecks()
    {
        // Issue #454 (ordered unlimited enable/reorder/add/remove rules): every edit returns a new set and leaves the one it
        // started from as it was, so an editor can keep its own history; a set has no rule limit but refuses a rule it could not save.
        await Test( "An ordered rule set adds, inserts, moves, enables, replaces and removes rules as new sets, holds any number of rules and refuses one it could not save",
            () =>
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
                Check( set.Rules.Select( rule => rule.Id ).SequenceEqual( [ first.Id, second.Id ] ) && moved.Rules.Select( rule => rule.Id ).SequenceEqual( [ second.Id, first.Id ] ),
                    "Moving a rule changed the set it started from or did not reorder it" );
                Check( moved.Find( first.Id )!.Enabled && !disabled.Find( first.Id )!.Enabled && named.Rules[ 0 ].Name == "Second" && disabled.Rules[ 0 ].Name == "b+",
                    "Enabling or replacing a rule changed another set or another rule" );
                Check( inserted.Rules.Select( rule => rule.Pattern ).SequenceEqual( [ "b+", "x", "a" ] ) && inserted.Remove( first.Id ).Rules.Select( rule => rule.Pattern ).SequenceEqual( [ "b+", "x" ] ),
                    "Inserting or removing a rule did not keep the order of the others" );

                var many = new TransformRuleSet( Enumerable.Range( 0, 500 ).Select( index => LiteralRule( "w" + index, "v" ) ) );
                Check( many.Rules.Length == 500 && many.Validate().IsEmpty, "A large rule set was limited or refused" );

                var unusableId = ErrorText.Format( ErrorText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength );
                Check( Refusal( () => set.Add( first with
                {
                    Name = "Copy"
                } ) ) == unusableId && Refusal( () => set.Add( first with
                {
                    Id = "two words"
                } ) ) == unusableId,
                    "A repeated or unusable id was accepted" );
                Check( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
                {
                    Name = "\t"
                } ) ) == ErrorText.Format( ErrorText.TransformRuleNameNotValid, TransformRuleSet.MaximumNameLength ), "A blank name was accepted" );
                Check( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
                {
                    Pattern = new string( 'p', TransformRuleSet.MaximumTextLength + 1 )
                } ) ) == ErrorText.Format( ErrorText.TransformRuleTextTooLong, "a", TransformRuleSet.MaximumTextLength ),
                    "An overlong pattern was accepted" );
                Check( Refusal( () => set.Add( LiteralRule( "a", "b" ) with
                {
                    Scope = TransformScope.Listed( [ TransformChapter, TransformChapter ] )
                } ) ) == ErrorText.Format( ErrorText.TransformRuleScopeNotValid, "a" ),
                    "A scope that lists a path twice was accepted" );
                return Task.CompletedTask;
            } );

        // Issue #454 (validation): each rule that cannot run is named with its reason, enabled or not, so an editor can mark
        // every unfinished rule, while only an enabled one stops a preview.
        await Test( "Validation names each rule that cannot run with its reason, a regular expression writes its groups, and only an enabled invalid rule stops a preview",
            async () =>
            {
                TextTransformRule[] rules =
                [
                    TextTransformRule.Create( "Empty", TextMatchKind.Literal, "", "x" ),
                    TextTransformRule.Create( "Broken", TextMatchKind.Regex, "(ab", "x" ),
                    TextTransformRule.Create( "Dollar", TextMatchKind.Regex, "(a)", "$2" ),
                    TextTransformRule.Create( "Named", TextMatchKind.Regex, "(?<word>a)", "${word}$$ ${other}" ),
                    TextTransformRule.Create( "Control", TextMatchKind.Literal, "a", "\u0001" ),
                    TextTransformRule.Create( "Nowhere", TextMatchKind.Literal, "a", "b" ) with
                    {
                        Scope = TransformScope.Listed( [] )
                    },
                    TextTransformRule.Create( "Groups", TextMatchKind.Regex, "(?<word>a)(b)", "${word}$1$2$0$&$$" )
                ];
                var problems = new TransformRuleSet( rules ).Validate();
                Check( problems.Select( problem => problem.RuleId ).SequenceEqual( rules.Take( 6 ).Select( rule => rule.Id ) ) && problems.Select( problem => problem.Message ).SequenceEqual( [
                    ErrorText.Format( ErrorText.TransformRuleNeedsPattern, "Empty" ),
                    ErrorText.Format( ErrorText.TransformRuleInvalidRegex, "Broken", 3 ),
                    ErrorText.Format( ErrorText.TransformRuleUnsupportedSubstitution, "Dollar", "$2" ),
                    ErrorText.Format( ErrorText.TransformRuleUnsupportedSubstitution, "Named", "${other}" ),
                    ErrorText.Format( ErrorText.TransformRuleReplacementNotText, "Control" ),
                    ErrorText.Format( ErrorText.TransformRuleListsNoResources, "Nowhere" ) ] ),
                    "A rule that cannot run was not named with its reason, or a rule that can was" );
                Check( DerivedBody( PreviewBody( "<p>ab</p>", rules[ 6 ] ) ) == "<p>abaabab$</p>", "A named or numbered group, the whole match or a dollar sign was not written" );
                Check( DerivedBody( PreviewBody( "<p>ab</p>", rules[ 1 ] with
                {
                    Enabled = false
                }, LiteralRule( "a", "c" ) ) ) == "<p>cb</p>" && await PreviewRefusal( "<p>ab</p>", rules[ 1 ] ) == problems[ 1 ].Message,
                    "A disabled invalid rule stopped the preview, or an enabled one ran" );
            } );

        // Issue #454 (bounded execution, catastrophic patterns): a user pattern cannot stall a preview: a nested repetition runs
        // in linear time, a back-reference that has to backtrack is stopped by the match timeout and refused, and a rule that
        // matches more often than a preview lists is refused rather than listed in part.
        await Test( "A catastrophic pattern runs in linear time or is stopped and refused, and a rule that matches too often is refused",
            async () =>
            {
                var nested = PreviewBody( "<p>" + new string( 'a', 50_000 ) + "!</p>", RegexRule( "(a+)+$", "x" ) );
                Check( nested is { TotalMatches: 0, Resources.IsEmpty: true }, "A nested repetition matched" );
                Check( await PreviewRefusal( "<p>" + new string( 'a', 40 ) + "!</p>", RegexRule( "(a+)+\\1$", "x" ) ) == ErrorText.Format( ErrorText.TransformRuleTimedOut, "(a+)+\\1$", TransformChapter ),
                    "A backtracking pattern was not stopped" );
                Check( await PreviewRefusal( "<p>" + new string( 'x', TransformPipeline.MaximumMatchesPerRule + 1 ) + "</p>", LiteralRule( "x", "y" ) )
                       == ErrorText.Format( ErrorText.TransformRuleTooManyMatches, "x", TransformPipeline.MaximumMatchesPerRule ),
                    "A rule that matches too often was listed" );
            } );

        // Issue #454 (markup boundary, safe replacement): a rule reads each text node of the body on its own, so no match crosses
        // an element and no tag, attribute, comment, head, script, formula or note label changes; references read as their
        // characters and replacements are escaped, so the markup stays exactly as it was.
        await Test( "Rules change body text node by node: markup, attributes, comments, the head, scripts, formulas and note labels stay, references read as text and replacements are escaped",
            () =>
            {
                const string body = "<p class='ab'>a<b>b</b> a&amp;b <!-- ab --><a href='#n1' role='doc-noteref'>ab</a></p><pre>ab</pre><script>var ab;</script>"
                                    + "<math xmlns='http://www.w3.org/1998/Math/MathML'><mi>ab</mi></math><p>&lt;ab&gt;</p>";
                var source = XhtmlSource( body ).Replace( "<title></title>", "<title>ab</title>", StringComparison.Ordinal );

                var words = PreviewRule( LiteralRule( "ab", "X" ) );
                Check( words.Resources.Single().After == source.Replace( "<pre>ab</pre>", "<pre>X</pre>", StringComparison.Ordinal ).Replace( "&lt;ab&gt;", "&lt;X&gt;", StringComparison.Ordinal ),
                    "A rule changed markup, an attribute, a comment, the head, a script, a formula or a note label, or matched across an element" );
                var escaped = PreviewRule( LiteralRule( "a&b", "x<y>&z" ) );
                Check( escaped.Findings.Single() is { Original: { } range, Before: "a&b", After: "x<y>&z" } && source.Substring( range.Offset, range.Length ) == "a&amp;b"
                    && escaped.Resources.Single().After.Contains( " x&lt;y&gt;&amp;z ", StringComparison.Ordinal ),
                    "A reference was not read as its character, or a replacement was not escaped" );
                Check( DerivedBody( PreviewBody( "<p>a</p>", LiteralRule( "a", "\r" ) ) ) == "<p>&#13;</p>", "A carriage return was written raw, so it would read back as a line feed" );
                return Task.CompletedTask;

                TextTransformPreview PreviewRule( TextTransformRule rule ) => TransformPipeline.Preview( new TransformRuleSet( [ rule ] ), [ new( TransformChapter, source ) ] );
            } );

        // Issue #454 (zero-length): an empty match is counted and skipped, never written, so a pattern that can match nothing
        // cannot insert text at every position; whole words are judged as Find judges them.
        await Test( "Empty matches are counted and skipped rather than written, and a whole-word rule skips matches inside words",
            () =>
            {
                var stars = PreviewBody( "<p>axxb</p>", RegexRule( "x*", "-" ) );
                Check( DerivedBody( stars ) == "<p>a-b</p>" && stars.RuleSummaries.Single() is { Matches: 1, Changes: 1, EmptyMatches: 3 }, "An empty match was written or not counted" );
                var anchors = PreviewBody( "<p>word</p>", RegexRule( "\\b", "|" ), RegexRule( "^", "^" ) );
                Check( anchors.Findings.IsEmpty && anchors.Resources.IsEmpty && anchors.AcceptAll().IsEmpty
                       && anchors.RuleSummaries.Select( summary => summary.EmptyMatches ).SequenceEqual( [ 2, 1 ] ),
                    "A rule that matches only positions changed the chapter" );
                Check( DerivedBody( PreviewBody( "<p>cat concat cat_s cats Cat</p>", LiteralRule( "cat", "dog" ) with
                {
                    WholeWord = true
                } ) ) == "<p>dog concat cat_s cats dog</p>", "A whole-word rule changed part of a word" );
                return Task.CompletedTask;
            } );

        // Issue #454 (Unicode): rules read whole characters, including combining marks, Serbian Cyrillic and Latin case and
        // astral characters written raw or as references; a pattern or replacement that would split one is refused, never written.
        await Test( "Rules read Unicode text whole and refuse a pattern or a replacement that would split a character",
            async () =>
            {
                var stress = PreviewBody( "<p>ру́ка и мле́ко</p>", RegexRule( "́", "" ) );
                Check( DerivedBody( stress ) == "<p>рука и млеко</p>" && stress.Findings.Length == 2, "A combining mark was not removed on its own" );
                Check( DerivedBody( PreviewBody( "<p>Ђаво и ђаво, ČAŠA и čaša</p>", LiteralRule( "ђаво", "враг" ), LiteralRule( "čaša", "šolja" ) ) ) == "<p>враг и враг, šolja и šolja</p>",
                    "Serbian Cyrillic or Latin text was not matched regardless of case" );

                var source = XhtmlSource( "<p>a\U0001F600b&#x1F600;c</p>" );
                var faces = TransformPipeline.Preview( new TransformRuleSet( [ LiteralRule( "\U0001F600", "*" ) ] ), [ new( TransformChapter, source ) ] );
                Check( faces.Findings.Select( finding => source.Substring( finding.Original!.Offset, finding.Original.Length ) ).SequenceEqual( [ "\U0001F600", "&#x1F600;" ] )
                       && DerivedBody( faces ) == "<p>a*b*c</p>",
                    "An astral character was not anchored to its raw or referenced source" );
                Check( await PreviewRefusal( "<p>a\U0001F600</p>", RegexRule( ".", "x" ) ) == ErrorText.Format( ErrorText.TransformRuleSplitsCharacter, ".", TransformChapter )
                       && await PreviewRefusal( "<p>\U0001F600</p>", RegexRule( "(.)(.)", "$2$1" ) ) == ErrorText.Format( ErrorText.TransformRuleSplitsCharacter, "(.)(.)", TransformChapter ),
                    "A rule split a surrogate pair" );
            } );

        // Issue #454 (rule ordering, original/derived anchors): each rule reads what the rules before it wrote, so a match of
        // written or joined text has no range in the original source and names the changes it reads, while every other match
        // keeps its exact original range.
        await Test( "Each rule reads the text earlier rules wrote, and a match of written or joined text is derived from the changes it reads",
            () =>
            {
                var start = XhtmlSource( "<p>ab</p>" ).IndexOf( "ab", StringComparison.Ordinal );
                var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ), LiteralRule( "c", "c" ) );
                var findings = chain.Findings;
                Check( findings.Length == 3 && findings[ 0 ].Original == new SourceTextRange( start, 1 ) && findings[ 1 ].DerivedOnly && findings[ 1 ].DependsOn.SequenceEqual( [ 1 ] )
                       && findings[ 2 ].Original == new SourceTextRange( start + 1, 1 ) && findings[ 2 ].DependsOn.IsEmpty,
                    "A match was anchored in the wrong source" );
                Check( DerivedBody( chain ) == "<p>cc</p>" && chain.TotalMatches == 5
                                                           && chain.RuleSummaries.Select( summary => ( summary.Matches, summary.Changes ) ).SequenceEqual( [ ( 1, 1 ), ( 2, 2 ), ( 2, 0 ) ] ),
                    "A rule did not read the output of the rules before it, or a count is wrong" );
                Check( chain.AcceptAll().Single().Stages.Single().Changes.Single() is { Start: var changed, Length: 2, Before: "ab", After: "cc" } && changed == start,
                    "The changes are not stated in the coordinates of the original source" );

                var joined = PreviewBody( "<p>a-b -ab</p>", LiteralRule( "-", "" ), LiteralRule( "ab", "X" ) );
                Check( DerivedBody( joined ) == "<p>X X</p>" && joined.Findings[ 2 ].DependsOn.SequenceEqual( [ 1 ] ) && joined.Findings[ 2 ].DerivedOnly
                       && joined.Findings[ 3 ] is { DerivedOnly: false, DependsOn.IsEmpty: true },
                    "Text joined by a deletion inside a match, or next to one, was anchored wrongly" );
                return Task.CompletedTask;
            } );

        // Issue #454 (reject/accept individually): any subset of changes can be written, provided it holds the earlier changes
        // whose text its changes read, and accepting all of them reproduces the preview exactly.
        await Test( "Accepting a subset writes exactly the accepted changes, refuses a change without the earlier change it reads, and accepting all reproduces the preview",
            async () =>
            {
                var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
                Check( AcceptedBody( chain, 1 ) == "<p>bb</p>" && AcceptedBody( chain, 3 ) == "<p>ac</p>" && AcceptedBody( chain, 1, 2 ) == "<p>cb</p>" && AcceptedBody( chain, 1, 3 ) == "<p>bc</p>",
                    "A subset wrote other changes than the accepted ones" );
                Check( chain.AcceptAll().Single().After == chain.Resources.Single().After && chain.Accept( [] ).IsEmpty, "Accepting every change or none did not match the preview" );
                Check( await TransformRefusal( () => Task.FromResult( chain.Accept( [ 2 ] ) ) ) == ErrorText.Format( ErrorText.TransformChangeNeedsEarlierChange, 2, 1 ),
                    "A change was written without the change whose text it reads" );

                var joined = PreviewBody( "<p>a-b -ab</p>", LiteralRule( "-", "" ), LiteralRule( "ab", "X" ) );
                Check( AcceptedBody( joined, 4 ) == "<p>a-b -X</p>" && AcceptedBody( joined, 2, 4 ) == "<p>a-b X</p>" && AcceptedBody( joined, 1, 3 ) == "<p>X -ab</p>",
                    "A subset next to or around a deletion wrote other text than the accepted changes" );
            } );

        // Issue #454 (reject/accept individually, original/derived anchors): the rule editor accepts and rejects one change at a
        // time, so its selection takes along the earlier changes an accepted change reads and the later changes that read a
        // rejected one, transitively, and can therefore always be applied without a refusal.
        await Test( "Accepting a change accepts the changes it reads and rejecting one rejects every change that reads it, so a selection always applies",
            () =>
            {
                var chain = PreviewBody( "<p>ab</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
                var all = TextTransformSelection.All( chain );
                var none = TextTransformSelection.None( chain );
                Check( all.Accepted.SequenceEqual( [ 1, 2, 3 ] ) && none.Accepted.IsEmpty && none.Accept( 2 ).Accepted.SequenceEqual( [ 1, 2 ] ) && none.Accept( 3 ).Accepted.SequenceEqual( [ 3 ] ),
                    "Accepting a change did not take along exactly the change it reads" );
                Check( all.Reject( 1 ).Accepted.SequenceEqual( [ 3 ] ) && all.Reject( 2 ).Accepted.SequenceEqual( [ 1, 3 ] ) && all.Accepted.Count == 3,
                    "Rejecting a change did not take along exactly the changes that read it, or changed the selection it started from" );
                Check( BodyOf( chain.Accept( all.Reject( 1 ).Accepted ).Single().After ) == "<p>ac</p>" && BodyOf( chain.Accept( none.Accept( 2 ).Accepted ).Single().After ) == "<p>cb</p>",
                    "A selection did not apply as the changes it holds" );

                var three = PreviewBody( "<p>a</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ), LiteralRule( "c", "d" ) );
                Check( TextTransformSelection.None( three ).Accept( 3 ).Accepted.SequenceEqual( [ 1, 2, 3 ] ) && TextTransformSelection.All( three ).Reject( 1 ).Accepted.IsEmpty,
                    "A chain of changes was not followed to its end" );

                Check( OutOfRange( () => none.Accept( 0 ) ) && OutOfRange( () => none.Reject( 4 ) ), "A change number outside the preview was accepted" );
                return Task.CompletedTask;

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
            } );

        // Issue #454 (preview exact original/derived anchors, Unicode): the editor's before/after compare shows each change in its
        // source as the accepted changes leave it, a rejected change as unchanged text, a change that reads only written text
        // where its original text lies, and never a broken surrogate pair at the edge of the excerpt.
        await Test( "A change is compared in its source before and with the accepted changes, a rejected change reads unchanged and a derived change shows its original text",
            () =>
            {
                var dashes = PreviewBody( "<p>Ново -- старо -- 😀x Đorđe</p>", LiteralRule( "--", "—" ) );
                var first = TextTransformSelection.All( dashes ).Compare( 1, 100 );
                Check( first is { Accepted: true, Path: TransformChapter } && Marked( first.Before, first.BeforeChange ) == "--" && Marked( first.After, first.AfterChange ) == "—"
                       && first.After.Contains( "Ново — старо — 😀x Đorđe", StringComparison.Ordinal ),
                    "An accepted change was not shown with its replacement in the source" );
                var rejected = TextTransformSelection.All( dashes ).Reject( 1 );
                var unchanged = rejected.Compare( 1, 100 );
                var other = rejected.Compare( 2, 100 );
                Check( !unchanged.Accepted && Marked( unchanged.After, unchanged.AfterChange ) == "--" && other.Accepted && Marked( other.After, other.AfterChange ) == "—"
                       && other.After.Contains( "Ново -- старо — 😀x", StringComparison.Ordinal ),
                    "A rejected change was shown as written, or another change lost its place" );

                var edge = TextTransformSelection.All( dashes ).Compare( 2, 2 );
                Check( Paired( edge.Before ) && Paired( edge.After ) && edge.Before.EndsWith( "😀", StringComparison.Ordinal ) && edge.After.EndsWith( "😀", StringComparison.Ordinal ),
                    "An excerpt split a surrogate pair at its edge" );

                var chain = PreviewBody( "<p>a b</p>", LiteralRule( "a", "b" ), LiteralRule( "b", "c" ) );
                Check( chain.Findings[ 1 ].DerivedOnly, "The second change does not read written text" );
                var derived = TextTransformSelection.All( chain ).Compare( 2, 100 );
                var alone = TextTransformSelection.All( chain ).Reject( 2 ).Compare( 2, 100 );
                Check( Marked( derived.Before, derived.BeforeChange ) == "a" && Marked( derived.After, derived.AfterChange ) == "c"
                                                                             && !alone.Accepted && Marked( alone.After, alone.AfterChange ) == "b",
                    "A derived change was not shown where its original text lies, or with only the changes accepted" );
                return Task.CompletedTask;

                string Marked( string text, SourceTextRange range ) => text.Substring( range.Offset, range.Length );

                static bool Paired( string text ) => Enumerable.Range( 0, text.Length ).All( index => char.IsHighSurrogate( text[ index ] )
                    ? index + 1 < text.Length && char.IsLowSurrogate( text[ index + 1 ] )
                    : !char.IsLowSurrogate( text[ index ] ) || ( index > 0 && char.IsHighSurrogate( text[ index - 1 ] ) ) );
            } );

        // Issue #454 (scope): a rule with listed resources changes only them, and a listed path that is not a content document
        // of the preview is refused by name instead of being ignored.
        await Test( "A rule with listed resources changes only those documents and refuses a listed path that is not one of them",
            async () =>
            {
                TransformSource[] documents = [ new( "a.xhtml", XhtmlSource( "<p>x</p>" ) ), new( "b.xhtml", XhtmlSource( "<p>x</p>" ) ) ];
                Check( TransformPipeline.Preview( ListedRules( "b.xhtml" ), documents ).Resources.Select( resource => resource.Path ).SequenceEqual( [ "b.xhtml" ] ),
                    "A listed scope changed a document it does not list" );
                Check( await TransformRefusal( () => Task.FromResult( TransformPipeline.Preview( ListedRules( "styles/book.css" ), documents ) ) )
                       == ErrorText.Format( ErrorText.TransformRuleResourceNotContent, "x", "styles/book.css" ),
                    "A listed path that is not a content document was ignored" );
                return;

                TransformRuleSet ListedRules( string path ) => new( [ LiteralRule( "x", "y" ) with
                {
                    Scope = TransformScope.Listed( [ path ] )
                } ] );
            } );

        // Issue #585 (project persistence of the rule editors' rules) and #598 (plan persistence): a project's workspace state
        // keeps its text, CSS and HTML rules and its automation plan as their files' stable text, and drops a file that is no
        // longer readable rather than failing to open the project.
        await Test( "A project's workspace state keeps its rules files and automation plan and drops one that can no longer be read",
            () =>
            {
                var text = TransformRuleFile.Serialize( new TransformRuleSet( [ TextTransformRule.Create( "Dashes", TextMatchKind.Literal, "--", "—" ) ] ) );
                var css = CssTransformRuleFile.Serialize( new CssTransformRuleSet( [ CssRule( "p.note", "text-align: right" ) ] ) );
                var plan = AutomationPlanFile.Serialize( AutomationHeadingPlan() );
                var restored = WorkspaceState.Restore( new()
                {
                    TextTransformRules = text,
                    CssTransformRules = css,
                    AutomationPlan = plan
                }, null, null, false );
                Check( restored.TextTransformRules == text && restored.CssTransformRules == css && restored.HtmlTransformRules is null && restored.AutomationPlan == plan,
                    "The rules files or the plan did not come back with the workspace state" );
                var damaged = WorkspaceState.Restore( new()
                {
                    TextTransformRules = "{",
                    CssTransformRules = text,
                    HtmlTransformRules = "{\"format\":\"something-else\"}",
                    AutomationPlan = text
                }, null, null, false );
                Check( damaged is { TextTransformRules: null, CssTransformRules: null, HtmlTransformRules: null, AutomationPlan: null },
                    "A damaged file or one of another kind was kept" );
                return Task.CompletedTask;
            } );

        // Issue #585 (import/export buttons reusing the bounded rule file codecs): the rule editors export through one writer
        // for every kind of rules file, which writes the .bprules file atomically and never over a protected input or under
        // another extension.
        await Test( "A rules file of any kind is written atomically as .bprules and never over a protected input or under another extension",
            async () =>
            {
                var directory = Directory.CreateTempSubdirectory( "bookproof-rules-" ).FullName;
                try
                {
                    var path = Path.Combine( directory, "rules" + TransformRuleFile.FileExtension );
                    var rules = new TransformRuleSet( [ TextTransformRule.Create( "Dashes", TextMatchKind.Literal, "--", "—" ) ] );
                    await TransformRuleFile.WriteAsync( TransformRuleFile.Serialize( rules ), path, [] );
                    var written = await File.ReadAllTextAsync( path );
                    Check( TransformRuleFile.Serialize( TransformRuleFile.Parse( written ) ) == written, "The written rules did not read back" );
                    Check( await OutputRefusal( () => TransformRuleFile.WriteAsync( "{}", path, [ path ] ) ) == ErrorText.TheTransformRulesFileMustUseADifferentPath
                           && await OutputRefusal( () => TransformRuleFile.WriteAsync( "{}", Path.Combine( directory, "rules.json" ), [] ) ) == ErrorText.ChooseTransformRulesDestination
                           && await File.ReadAllTextAsync( path ) == written && !File.Exists( Path.Combine( directory, "rules.json" ) ),
                        "A protected or misnamed destination was written" );
                }
                finally
                {
                    Directory.Delete( directory, true );
                }
            } );

        // Issue #454 (import/export, round-trip): a rules file holds every field of every rule in order, reads back to an equal
        // set and writes the same text again; a newer, foreign, malformed or unusable file is refused with its reason.
        await Test( "Transform rules files round-trip every rule exactly in a stable text and refuse newer, foreign, malformed and unusable files",
            () =>
            {
                var rules = new TransformRuleSet( [ LiteralRule( "--", "—" ),
                    TextTransformRule.Create( "Navodnici „i“ ćirilica", TextMatchKind.Regex, "\"([^\"]*)\"", "„$1“" ) with
                    {
                        Enabled = false,
                        MatchCase = true,
                        WholeWord = true,
                        Scope = TransformScope.Listed( [ TransformChapter, "Text/b.xhtml" ] )
                    } ] );
                var text = TransformRuleFile.Serialize( rules );
                var read = TransformRuleFile.Parse( text );
                Check( read.Equals( rules ) && TransformRuleFile.Serialize( read ) == text && TransformRuleFile.Parse( TransformRuleFile.Serialize( TransformRuleSet.Empty ) ).Rules.IsEmpty,
                    "A rules file did not read back to the same rules or the same text" );
                Check( new[]
                    {
                        "\"format\": \"bookproof-transform-rules\"", "\"version\": 1", "\"kind\": \"text\"", "\"match\": \"regex\"", "\"scope\": \"listedResources\""
                    }
                    .All( member => text.Contains( member, StringComparison.Ordinal ) ), "The file does not name its format, version, rule kind, match or scope" );

                Check( Read( Edited( "\"version\": 1", "\"version\": 2" ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRulesVersion, 2 ), "A newer file was read" );
                Check( Read( Edited( "\"kind\": \"text\"", "\"kind\": \"css\"" ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRuleKind, "css" ), "An unknown kind of rule was read as a text rule" );
                Check( Read( Edited( rules.Rules[ 1 ].Id, rules.Rules[ 0 ].Id ) ) == ErrorText.Format( ErrorText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ), "A repeated id was read" );
                Check( Read( new string( ' ', TransformRuleFile.MaximumCharacters + 1 ) ) == ErrorText.Format( ErrorText.TheTransformRulesFileIsTooLarge, TransformRuleFile.MaximumCharacters ),
                    "An oversized file was read" );
                string[] damaged =
                [
                    Edited( "bookproof-transform-rules", "bookproof-print-profile" ),
                    Edited( "\"version\": 1", "\"version\": \"1\"" ),
                    Edited( "\"enabled\"", "\"color\": 1, \"enabled\"" ),
                    Edited( "\"pattern\"", "\"patterns\"" ),
                    Edited( "\"pattern\": \"--\"", "\"pattern\": null" ),
                    Edited( "\"match\": \"literal\"", "\"match\": 7" ),
                    Edited( "\"paths\": []", "\"paths\": [ null ]" ),
                    Edited( "\"rules\": [", "\"rules\": [ null," ),
                    text[ .. ^ 2 ]
                ];
                var readable = Enumerable.Range( 0, damaged.Length ).Where( index => Read( damaged[ index ] ) != ErrorText.TheTransformRulesFileCannotBeRead ).ToArray();
                Check( readable.Length == 0, "Damaged rules files were not refused as unreadable: " + string.Join( ", ", readable ) );
                return Task.CompletedTask;

                string Read( string file ) => Refusal( () => TransformRuleFile.Parse( file ) );

                string Edited( string from, string to ) => text.Replace( from, to, StringComparison.Ordinal );
            } );

        // Issue #454 (no implicit canonical edit, unchanged original): a session dry run reads the Revision with its valid
        // drafts and leaves every resource byte of both books, every draft and the history as they were; an invalid draft
        // refuses it under the shared draft policy and is kept.
        await Test( "A session preview reads the Revision with its valid drafts and leaves both books, the drafts and the history unchanged, and an invalid draft refuses it",
            async () =>
            {
                var drafted = await WithRevisionDraft( TransformSession(), "b.xhtml", "two", "two -- three" );
                var session = drafted.Session;
                var preview = await session.PreviewTextTransformsAsync( DashRules() );
                Check( preview.Findings.Select( finding => finding.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml", "b.xhtml" ] ) && preview.Resources[ 1 ].Before == drafted.Draft
                    && preview.Resources[ 1 ].After.Contains( "Beta — two — three", StringComparison.Ordinal ),
                    "The preview did not read the valid draft" );
                Check( drafted.Unchanged, "The preview changed a resource, a draft or the history" );

                var invalid = ReplaceRevisionDraftText( session, "a.xhtml", "</html>", "</html><broken>" );
                var broken = invalid.Draft;
                Check( await TransformRefusal( () => session.PreviewTextTransformsAsync( DashRules() ) ) == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "a.xhtml" )
                       && invalid.Draft == broken && invalid.Error is not null,
                    "An invalid draft did not refuse the preview, or it was changed" );
            } );

        // Issue #454 (explicit Automation transaction/Undo, unchanged original): an apply writes the accepted changes of every
        // document as one undoable step; the Original keeps its bytes, and Undo and Redo restore and rewrite both documents.
        await Test( "Applying a preview writes its changes to every document as one undo step, keeps the Original byte-identical and writes only an accepted subset",
            async () =>
            {
                var ( session, preview ) = await DashPreview();
                var original = session.Project.Before!.Resources.Snapshot();
                var written = await session.ApplyTextTransformsAsync( preview );
                Check( written.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && DocumentsHold( resource => resource.After ), "The changes were not written to both documents" );
                Check( OriginalKeptAfter( session, original, 1 ), "The changes were not one history step, or the Original changed" );
                await session.UndoAsync();
                Check( DocumentsHold( resource => resource.Before ) && !session.CanUndo, "Undo did not restore both documents in one step" );
                await session.RedoAsync();
                Check( DocumentsHold( resource => resource.After ), "Redo did not write the changes again" );

                var ( subset, chosen ) = await DashPreview();
                await subset.ApplyTextTransformsAsync( chosen, [ 2 ] );
                Check( subset.Project.After!.GetDocumentSource( "a.xhtml" ) == chosen.Resources[ 0 ].Before && subset.Project.After!.GetDocumentSource( "b.xhtml" ) == chosen.Resources[ 1 ].After,
                    "Accepting one change wrote another" );
                return;
                bool DocumentsHold( Func<TextTransformResource, string> side ) => preview.Resources.All( resource => session.Project.After!.GetDocumentSource( resource.Path ) == side( resource ) );
            } );

        // Issue #454 (stale revision guard): a preview applies only to the session and the sources it read; a later change to a
        // document it changes, an earlier apply of part of it or another session's preview refuses it and writes nothing.
        await Test( "A preview whose document changed since, that was partly applied already or that another session made is refused without a change",
            async () =>
            {
                var ( session, preview ) = await DashPreview();
                var ( _, foreign ) = await DashPreview();
                var loose = TransformPipeline.Preview( DashRules(), [ .. preview.Resources.Select( resource => new TransformSource( resource.Path, resource.Before ) ) ] );
                Check( await Stale( foreign ) == ErrorText.SourceTransformationChanged && await Stale( loose ) == ErrorText.SourceTransformationChanged && !session.CanUndo,
                    "Another session's preview, or a preview of loose sources, was applied" );

                var buffer = ReplaceRevisionDraftText( session, "a.xhtml", "Alpha", "Alef" );
                var draft = buffer.Draft;
                Check( await Stale( preview ) == ErrorText.SourceTransformationChanged && buffer.Draft == draft && buffer.Modified && !session.CanUndo
                       && session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Resources[ 0 ].Before,
                    "A preview of a document changed since was applied" );

                buffer.Discard();
                await session.ApplyTextTransformsAsync( preview, [ 1 ] );
                var history = session.HistoryCount;
                Check( await Stale( preview ) == ErrorText.SourceTransformationChanged && session.HistoryCount == history, "A partly applied preview was applied again" );
                return;
                Task<string> Stale( TextTransformPreview stale ) => TransformRefusal( () => session.ApplyTextTransformsAsync( stale ) );
            } );

        // Issue #454 (cancel): a cancelled dry run or apply stops with nothing written, so a long preview can be abandoned safely.
        await Test( "A cancelled preview or apply stops and leaves the Revision and the history as they were",
            async () =>
            {
                var ( session, preview ) = await DashPreview();
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                Check( await TransformCanceled( () => session.PreviewTextTransformsAsync( DashRules(), cancellation.Token ) )
                       && await TransformCanceled( () => Task.FromResult( TransformPipeline.Preview( DashRules(), [ new( "a.xhtml", preview.Resources[ 0 ].Before ) ], cancellation.Token ) ) )
                       && await TransformCanceled( () => session.ApplyTextTransformsAsync( preview, null, cancellation.Token ) ),
                    "A cancelled preview or apply ran to its end" );
                Check( !session.CanUndo && session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Resources[ 0 ].Before, "A cancelled apply changed the Revision" );
            } );
    }

    /// <summary>An enabled literal rule that ignores case, named after its pattern.</summary>
    private static TextTransformRule LiteralRule( string pattern, string replacement ) => TextTransformRule.Create( pattern, TextMatchKind.Literal, pattern, replacement );

    /// <summary>An enabled regular expression rule that ignores case, named after its pattern.</summary>
    private static TextTransformRule RegexRule( string pattern, string replacement ) => TextTransformRule.Create( pattern, TextMatchKind.Regex, pattern, replacement );

    /// <summary>A dry run of the rules, in order, over one chapter whose body holds <paramref name="body"/>.</summary>
    private static TextTransformPreview PreviewBody( string body, params TextTransformRule[] rules ) =>
        TransformPipeline.Preview( new TransformRuleSet( rules ), [ new( TransformChapter, XhtmlSource( body ) ) ] );

    /// <summary>The chapter's body after every change of a one-chapter preview.</summary>
    private static string DerivedBody( TextTransformPreview preview ) => BodyOf( preview.Resources.Single().After );

    /// <summary>The chapter's body once only the accepted changes of a one-chapter preview are written.</summary>
    private static string AcceptedBody( TextTransformPreview preview, params int[] accepted ) => BodyOf( preview.Accept( accepted ).Single().After );

    /// <summary>The markup between the body tags of <paramref name="source"/>.</summary>
    private static string BodyOf( string source )
    {
        var start = source.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length;
        return source[ start .. source.LastIndexOf( "</body>", StringComparison.Ordinal ) ];
    }

    /// <summary>The message an operation is refused with, or an empty text when it completes.</summary>
    private static async Task<string> TransformRefusal( Func<Task> operation )
    {
        try
        {
            await operation();
            return "";
        }
        catch ( BookOperationRefusedException refused )
        {
            return refused.Message;
        }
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

    /// <summary>Whether two snapshots of a book's resources hold the same paths with the same bytes.</summary>
    private static bool SameResources( IReadOnlyDictionary<string, ImmutableArray<byte>> before, IReadOnlyDictionary<string, ImmutableArray<byte>> after ) =>
        before.Count == after.Count && before.All( entry => after.TryGetValue( entry.Key, out var bytes ) && bytes.AsSpan().SequenceEqual( entry.Value.AsSpan() ) );

    /// <summary>Whether both books of a session still hold exactly the resource bytes captured earlier.</summary>
    private static bool SameBooks( EditingSession session, IReadOnlyDictionary<string, ImmutableArray<byte>> original, IReadOnlyDictionary<string, ImmutableArray<byte>> revision ) =>
        SameResources( original, session.Project.Before!.Resources.Snapshot() ) && SameResources( revision, session.Project.After!.Resources.Snapshot() );

    /// <summary>Both books of a session as they stand, to compare with what later work leaves.</summary>
    private static ( IReadOnlyDictionary<string, ImmutableArray<byte>> Original, IReadOnlyDictionary<string, ImmutableArray<byte>> Revision ) BookSnapshots( EditingSession session ) =>
        ( session.Project.Before!.Resources.Snapshot(), session.Project.After!.Resources.Snapshot() );

    /// <summary>The body the changes of an element preview write in its only changed document: every change, or the numbered ones.</summary>
    private static string WrittenBody<TRules, TFinding>( ElementTransformPreview<TRules, TFinding> preview, params int[] numbers )
        where TFinding : IElementTransformFinding<TFinding> => BodyOf( ( numbers.Length == 0 ? preview.AcceptAll() : preview.Accept( numbers ) ).Single().After ).Trim();

    /// <summary>Whether a reader of another kind of rules file refuses a text rules file by its kind and a file of a newer version by its version.</summary>
    private static bool RefusesForeignRuleFiles( string text, Func<string, string> read ) =>
        read( TransformRuleFile.Serialize( DashRules() ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRuleKind, "text" )
        && read( text.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRulesVersion, 2 );

    /// <summary>One rule that writes each double hyphen as an em dash.</summary>
    private static TransformRuleSet DashRules() => new( [ LiteralRule( "--", "—" ) ] );

    /// <summary>A session whose Original holds one chapter and whose Revision holds two, each with one double hyphen.</summary>
    private static Task<EditingSession> TransformSession() =>
        ChapterSession( ( "a.xhtml", "<p>Alpha - one</p>" ), ( "a.xhtml", "<p>Alpha -- one</p>" ), ( "b.xhtml", "<p>Beta -- two</p>" ) );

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
    private sealed record DraftedSession( EditingSession Session, IReadOnlyDictionary<string, ImmutableArray<byte>> Original,
        IReadOnlyDictionary<string, ImmutableArray<byte>> Revision, SourceBuffer Buffer, string Draft, long Version )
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
    private static async Task CheckPreparationApplied<TOptions, TFinding>( DraftedSession drafted, PreparationPreview<TOptions, TFinding> preview, IEnumerable<int> accepted,
        params ( string Path, string Text )[] expected )
    {
        var session = drafted.Session;
        var written = await session.ApplyPreparationAsync( preview, accepted );
        Check( written.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && expected.All( text => RevisionHolds( session, text.Path, text.Text ) ),
            "Apply did not write exactly the accepted changes: " + session.Project.After!.GetDocumentSource( "a.xhtml" ) );
        // The valid draft the preview read is committed as its own step first, so one Undo takes back exactly the preparation.
        Check( OriginalKeptAfter( session, drafted.Original, 2 ), "Apply was not one step, or the Original changed" );
        await session.UndoAsync();
        Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == preview.Documents[ 0 ].Before && session.Project.After!.GetDocumentSource( "b.xhtml" ) == drafted.Draft
            && session.CanUndo,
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
        Check( await TransformRefusal( () => session.ApplyPreparationAsync( preview, accepted ) ) == ErrorText.SourceTransformationChanged && buffer.Modified
            && !session.CanUndo && SameBooks( session, original, revision ),
            "A preview of a document changed since was applied" );
    }

    /// <summary>Whether the session's history holds the given number of steps and its Original still holds the captured resource bytes.</summary>
    private static bool OriginalKeptAfter( EditingSession session, IReadOnlyDictionary<string, ImmutableArray<byte>> original, int steps ) =>
        session.HistoryCount == steps && SameResources( original, session.Project.Before!.Resources.Snapshot() );

    /// <summary>Whether a Revision document's source holds the given text.</summary>
    private static bool RevisionHolds( EditingSession session, string path, string text ) => session.Project.After!.GetDocumentSource( path ).Contains( text, StringComparison.Ordinal );

    /// <summary>A fresh transform session and its preview of the dash rule, which changes both chapters of the Revision.</summary>
    private static async Task<( EditingSession Session, TextTransformPreview Preview )> DashPreview()
    {
        var session = await TransformSession();
        return ( session, await session.PreviewTextTransformsAsync( DashRules() ) );
    }
}
