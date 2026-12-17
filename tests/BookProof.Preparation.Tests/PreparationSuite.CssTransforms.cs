using Xunit;

namespace Vipl.BookProof.Preparation.Tests;

// Ordered CSS transform rules (#455): typed style operations, the dry run over XHTML style attributes with the cascade
// before and after, the replay of accepted changes and the explicit apply through the editing session.
public sealed partial class PreparationSuite
{
    private const string CssChapter = "a.xhtml";
    // Issue #455 (typed safe operations, import/export text): the one-line operation text an editor shows reads back to
    // the same typed operations, and a value that would fetch a remote resource or leave the declaration is refused.
    [ Fact( DisplayName = "Style operation text round-trips set, remove, rename and replace and refuses unsafe or unreadable operations" ) ]
    public void RoundTripsStyleOperations()
    {
        const string text = "color: red !important; remove font-size; rename margin-left to margin-inline-start; replace font-family: Arial with \"Noto Serif\", serif";
        var operations = CssStyleOperations.Parse( text, out var unreadable )!.Value;
        Assert.True( unreadable is null && operations.Select( operation => operation.Kind ).SequenceEqual( [ CssStyleOperationKind.Set, CssStyleOperationKind.Remove, CssStyleOperationKind.RenameProperty, CssStyleOperationKind.ReplaceValue ] ), "The operation kinds were not read in order" );
        Assert.True( operations[ 0 ] is { Property: "color", Value: "red", Important: true } && operations[ 3 ] is { Property: "font-family", Value: "Arial", Replacement: "\"Noto Serif\", serif" }, "A value, its importance or a replacement was not read" );
        Assert.True( CssStyleOperations.Format( operations ) == text && CssStyleOperations.Parse( CssStyleOperations.Format( operations ), out _ )!.Value.SequenceEqual( operations ), "The operation text did not round-trip" );
        string[] refused = [ "background: url(https://example.com/a.png)", "width: expression(alert(1))", "color: red } p { color: blue", "color", "rename color to color", "1color: red", "content: \"open" ];
        foreach ( var unsafeText in refused )
        {
            Assert.True( CssStyleOperations.Parse( unsafeText, out var piece ) is null && piece is not null, "An unsafe or unreadable operation was accepted: " + unsafeText );
        }
    }

    // Issue #455 (test selectors; ordered rules; selected elements only): rules run in order over the elements their
    // selectors choose, a later rule reads what an earlier one declared, and everything outside the changed style
    // attributes keeps its exact source text.
    [ Fact( DisplayName = "CSS rules change only the elements their selectors choose, run in order and leave all other source text as written" ) ]
    public void SelectsMatchingElements()
    {
        const string body = "<div class='box'>\n  <p class=\"note\" style='COLOR: Blue; margin:0'>One</p>\n  <p id='two'>Two</p>\n</div>\n<p data-kind=\"x\"   lang='sr'>Three</p>\n<p>Four</p>";
        var preview = CssPreview( body, null, CssRule( "div.box > p", "color: red" ), CssRule( "p[data-kind='x'], p:last-child", "text-indent: 1em" ), CssRule( ".note", "replace color: RED with green; remove margin" ) );
        Assert.True( preview.RuleSummaries.Select( summary => ( summary.Elements, summary.Changes ) ).SequenceEqual( [ ( 2, 2 ), ( 3, 3 ), ( 1, 2 ) ] ),
            "The rules did not select or change the expected elements: " + string.Join( " ", preview.RuleSummaries.Select( summary => summary.Elements + "/" + summary.Changes ) ) );
        Assert.True( preview.Findings.Select( finding => finding.Number ).SequenceEqual( Enumerable.Range( 1, 7 ) ) && preview.Findings[ 0 ] is { Element: "p.note", Before: "Blue", After: "red", Property: "color" } && preview.Findings[ 5 ] is { Before: "red", After: "green", Operation: CssStyleOperationKind.ReplaceValue } && preview.Findings[ 5 ].DependsOn.SequenceEqual( [ 1 ] ) && preview.Findings[ 6 ] is { Before: "0", After: null, Operation: CssStyleOperationKind.Remove },
            "A finding did not show the declaration before and after, or the change it reads" );
        var after = preview.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After;
        Assert.True( BodyOf( after ) == "\n<div class='box'>\n  <p class=\"note\" style='COLOR: green'>One</p>\n  <p id='two' style=\"color: red; text-indent: 1em\">Two</p>\n</div>\n" + "<p data-kind=\"x\"   lang='sr' style=\"text-indent: 1em\">Three</p>\n<p style=\"text-indent: 1em\">Four</p>\n", "The accepted changes wrote other source than expected: " + BodyOf( after ) );
        Assert.True( preview.Resources.Single().Before == Chapter( body ) && preview.Resources.Single().Changes == 7, "The preview changed the source it was given" );
        var only = CssPreview( body, null, CssRule( "p.note", "color: Blue; margin: 0" ), CssRule( "h1", "color: red" ) );
        Assert.True( only.Findings.IsEmpty && only.AcceptAll( ct: TestContext.Current.CancellationToken ).IsEmpty && only.RuleSummaries.Select( summary => summary.Elements ).SequenceEqual( [ 1, 0 ] ),
            "A rule that declares what an element already declares, or selects nothing, reported a change" );
    }

    // Issue #455 (test specificity; preview cascade/effective value before and after): each change lists the value the
    // cascade gives before and after with its source, so a declaration a stylesheet's !important overrides is shown
    // as overridden instead of as an effective change.
    [ Fact( DisplayName = "A CSS change lists the cascade before and after: specificity picks the stylesheet value and an important stylesheet rule overrides the new declaration" ) ]
    public void ReportsCascade()
    {
        const string sheet = "p { text-align: left; } p.note { text-align: justify; } #lead { text-align: center; } .fixed { text-align: end !important; }";
        var preview = CssPreview( "<p id='lead' class='note'>One</p>\n<p class='note fixed'>Two</p>\n<p class='fixed' style='text-align: start !important'>Three</p>", sheet, CssRule( "p", "text-align: right" ) );
        Assert.True( preview.Findings.Length == 3, "Not every paragraph was changed" );
        Assert.True( preview.Findings[ 0 ] is { Before: null, After: "right", Overridden: false, EffectiveBefore: { Value: "center", Source: "#lead", FromStyleAttribute: false }, EffectiveAfter: { Value: "right", FromStyleAttribute: true } },
            "The more specific selector did not give the value before, or the new declaration did not win" );
        Assert.True( preview.Findings[ 1 ] is { After: "right", Overridden: true, EffectiveBefore: { Value: "end", Important: true, Source: ".fixed" }, EffectiveAfter: { Value: "end", Source: ".fixed" } },
            "An important stylesheet declaration was not shown to override the new declaration" );
        Assert.True( preview.Findings[ 2 ] is { Before: "start !important", After: "right", Overridden: true, EffectiveBefore: { Value: "start", FromStyleAttribute: true }, EffectiveAfter.Source: ".fixed" }, "Replacing an important declaration by an unimportant one did not hand the property to the stylesheet" );
        var important = CssPreview( "<p class='fixed'>Two</p>", sheet, CssRule( "p", "text-align: right !important" ) );
        Assert.True( important.Findings.Single() is { After: "right !important", Overridden: false, EffectiveAfter: { Value: "right", Important: true, FromStyleAttribute: true } }, "An important declaration on the element did not win over an important stylesheet declaration" );
    }

    // Issue #455 (test CSS variables): custom properties keep their letter case and their whole value, including
    // semicolons and commas inside parentheses and quotes, while ordinary property names are matched without case.
    [ Fact( DisplayName = "CSS rules set, rename and replace custom properties by exact name and keep var() values with nested separators whole" ) ]
    public void PreservesCustomProperties()
    {
        var preview = CssPreview( "<p style=\"--Accent: #c00; --accent: url('a;b.png'); COLOR: var(--accent, rgb(1, 2, 3)); font: 1em 'A; B'\">One</p>", null, CssRule( "p", "--accent: blue; rename --Accent to --brand; replace color: var(--accent, rgb(1,  2, 3)) with var(--brand); border-color: var(--brand, red)" ) );
        Assert.True( preview.Findings.Select( finding => ( finding.Property, finding.ResultProperty, finding.Before, finding.After ) ).SequenceEqual( [ ( "--accent", "--accent", "url('a;b.png')", "blue" ), ( "--Accent", "--brand", "#c00", "#c00" ), ( "color", "COLOR", "var(--accent, rgb(1, 2, 3))", "var(--brand)" ), ( "border-color", "border-color", null, "var(--brand, red)" ) ] ),
            "A custom property was matched without its case or a nested value was split: " + string.Join( " | ", preview.Findings.Select( finding => finding.Property + "=" + finding.Before + ">" + finding.After ) ) );
        Assert.True( WrittenBody( preview ) == "<p style=\"--brand: #c00; --accent: blue; COLOR: var(--brand); font: 1em 'A; B'; border-color: var(--brand, red)\">One</p>", "The custom properties were not written in place: " + WrittenBody( preview ) );
        var quoted = CssPreview( "<p style='margin:0'>One</p>", null, CssRule( "p", "font-family: \"Noto Serif\", 'A&B'" ) );
        var written = quoted.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After;
        Assert.True( XDocument.Parse( written ).Descendants().Single( element => element.Name.LocalName == "p" ).Attribute( "style" )!.Value == "margin: 0; font-family: \"Noto Serif\", 'A&B'", "A quoted value was not escaped into a well-formed attribute: " + written );
    }

    // Issue #455 (test malformed syntax; no remote/script evaluation; deterministic diagnostics): a rule that cannot run is
    // named with its reason and refuses the whole dry run, a malformed document is refused with its path, and a
    // malformed style attribute of an element no rule changes is left as written.
    [ Fact( DisplayName = "Malformed selectors, operations, documents and style attributes are diagnosed or left untouched and never partly applied" ) ]
    public async Task RejectsMalformedRules()
    {
        var good = CssRule( "p", "color: red" );
        var blank = good with
        {
            Id = "blank",
            Selector = " "
        };
        var broken = good with
        {
            Id = "broken",
            Selector = "p[",
            Name = "Broken"
        };
        var pseudo = good with
        {
            Id = "pseudo",
            Selector = "p::before"
        };
        var idle = good with
        {
            Id = "idle",
            Operations = []
        };
        var unsafeRule = good with
        {
            Id = "unsafe",
            Operations = [ new( CssStyleOperationKind.Set, "background", "url(//example.com/x.png)" ) ]
        };
        var problems = new CssTransformRuleSet( [ good, blank, broken, pseudo, idle, unsafeRule ] ).Validate();
        Assert.True( problems.Select( problem => problem.RuleId ).SequenceEqual( [ "blank", "broken", "pseudo", "idle", "unsafe" ] ) && problems[ 0 ].Message == ErrorText.Format( PreparationText.CssRuleNeedsSelector, good.Name ) && problems[ 2 ].Message == ErrorText.Format( PreparationText.CssRuleSelectsNoElement, good.Name ) && problems[ 3 ].Message == ErrorText.Format( PreparationText.CssRuleNeedsOperation, good.Name ) && problems[ 4 ].Message == ErrorText.Format( PreparationText.CssRuleOperationNotValid, good.Name, "background" ) && problems[ 1 ].Message.StartsWith( ErrorText.Format( PreparationText.CssRuleSelectorNotValid, "Broken", "" ), StringComparison.Ordinal ),
            "The rules that cannot run were not each named with their reason: " + string.Join( " | ", problems.Select( problem => problem.RuleId + ": " + problem.Message ) ) );
        TransformSource[] documents = [ new( CssChapter, Chapter( "<p>One</p>" ) ) ];
        Assert.True( await TransformRefusal( () => Task.FromResult( CssTransformPipeline.Preview( new( [ good, broken ] ), documents, ct: TestContext.Current.CancellationToken ) ) ) == problems[ 1 ].Message,
            "A set with a malformed selector ran" );
        Assert.True( CssTransformPipeline.Preview( new( [ good, broken with
        {
            Enabled = false
        } ] ), documents, ct: TestContext.Current.CancellationToken ).Findings.Length == 1, "A disabled malformed rule stopped the dry run" );
        Assert.True( await TransformRefusal( () => Task.FromResult( CssTransformPipeline.Preview( new( [ good with
        {
            Scope = TransformScope.Listed( [ CssSheet ] )
        } ] ), documents, ct: TestContext.Current.CancellationToken ) ) ) == ErrorText.Format( PreparationText.TransformRuleResourceNotContent, good.Name, CssSheet ),
            "A listed path that is not a content document was ignored" );
        var malformed = Refusal( () => CssTransformPipeline.Preview( new( [ good ] ), [ new( CssChapter, Chapter( "<p>One" ) ) ], ct: TestContext.Current.CancellationToken ) );
        Assert.True( malformed.StartsWith( CssChapter, StringComparison.Ordinal ), "A malformed document was read or was not named: " + malformed );
        const string body = "<p class='a' style='color:; : red; broken; margin: 0 ; width: calc( 1px'>One</p>\n<h2 style=';;COLOR:red;;'>Two</h2>";
        var preview = CssPreview( body, null, CssRule( "h2", "color: red; remove margin" ), CssRule( "p.missing", "color: red" ) );
        Assert.True( preview.Findings.IsEmpty && preview.AcceptAll( ct: TestContext.Current.CancellationToken ).IsEmpty, "An untidy style attribute that already declares the value was rewritten" );
        var touched = CssPreview( body, null, CssRule( "p", "remove margin" ) ).AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After;
        Assert.True( touched.Contains( "<h2 style=';;COLOR:red;;'>Two</h2>", StringComparison.Ordinal ) && !touched.Contains( "margin", StringComparison.Ordinal ), "An element no rule changed was rewritten, or the removed declaration stayed: " + BodyOf( touched ) );
        _ = XDocument.Parse( touched );
    }

    // Issue #455 (reject/accept individually; diagnostics deterministic): accepting a subset writes exactly those changes,
    // a change that reads an earlier change of the same declaration cannot be written without it, and the same input
    // gives the same findings every time.
    [ Fact( DisplayName = "An accepted subset of CSS changes writes only those changes, refuses a change without the one it reads and previews the same every time" ) ]
    public async Task AppliesAcceptedSubset()
    {
        const string body = "<p>One</p>\n<p>Two</p>";
        CssTransformRule[] rules = [ CssRule( "p", "color: red" ), CssRule( "p:first-child", "replace color: red with green; margin: 0" ) ];
        var preview = CssPreview( body, null, rules );
        Assert.True( preview.Findings.Select( finding => ( finding.Offset == preview.Findings[ 0 ].Offset, finding.After ) ).SequenceEqual( [ ( true, "red" ), ( false, "red" ), ( true, "green" ), ( true, "0" ) ] ),
            "The findings were not numbered in rule order, then document order" );
        Assert.True( WrittenBody( preview, 2, 4 ) == "<p style=\"margin: 0\">One</p>\n<p style=\"color: red\">Two</p>", "A subset wrote other changes than the accepted ones" );
        Assert.True( await TransformRefusal( () => Task.FromResult( preview.Accept( [ 3 ], ct: TestContext.Current.CancellationToken ) ) ) == ErrorText.Format( PreparationText.CssRuleChangeNeedsEarlierChange, 3, 1 ),
            "A change was written without the change whose declaration it reads" );
        Assert.True( preview.Accept( [], ct: TestContext.Current.CancellationToken ).IsEmpty, "Accepting nothing wrote a document" );
        // Issue #455 (preview matched nodes and effective changes; reject/accept individually): a selection takes along the
        // changes linked to a decided change and compares a change in its exact start tag, before and as accepted.
        var selection = CssTransformSelection.All( preview ).Reject( 1 );
        Assert.True( selection.Accepted.SequenceEqual( [ 2, 4 ] ) && selection.Accept( 3 ).Accepted.SequenceEqual( [ 1, 2, 3, 4 ] ) && selection.Found( rules[ 1 ].Id ) == ( 2, 1 ),
            "Rejecting a change kept a change that reads it, or accepting one left out the change it reads" );
        var compared = selection.Compare( 4 );
        Assert.True( compared is { Before: "<p>", After: "<p style=\"margin: 0\">", Accepted: true, BeforeChange.Length: 0 } && compared.After.Substring( compared.AfterChange.Offset, compared.AfterChange.Length ) == " style=\"margin: 0\"" && selection.Compare( 1 ) is { After: "<p style=\"margin: 0\">", Accepted: false },
            "A change was not compared in its start tag: " + compared.Before + " → " + compared.After );
        var again = CssPreview( body, null, rules );
        Assert.True( preview.Findings.Select( Shown ).SequenceEqual( again.Findings.Select( Shown ) ) && preview.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After == again.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After,
            "Two dry runs of the same input differed" );
        return;
        static string Shown( CssTransformFinding finding ) => $"{finding.Number} {finding.Path} {finding.Offset} {finding.Element} {finding.Property} {finding.Before} {finding.After} {string.Join( ',', finding.DependsOn )}";
    }

    // Issue #455 (import/export): a CSS rules file holds every field of every rule and operation in order, reads back to an
    // equal set and writes the same text again; the text rules reader (#454) and this reader refuse each other's files by
    // rule kind, and a newer, malformed or unusable file is refused whole.
    [ Fact( DisplayName = "CSS rules files round-trip every rule and operation in a stable text and are never read as rules of another kind" ) ]
    public void RoundTripsCssRules()
    {
        var rules = new CssTransformRuleSet( [ CssRule( "p.note > em", "color: red !important; remove margin; rename --Old to --new; replace font-family: Arial with \"Noto Serif\", serif" ), CssRule( "h2", "text-align: center" ) with
        {
            Enabled = false, Name = "Naslovi — центар", Scope = TransformScope.Listed( [ "b.xhtml", CssChapter ] )
        } ] );
        var text = CssTransformRuleFile.Serialize( rules );
        var read = CssTransformRuleFile.Parse( text );
        Assert.True( read.Equals( rules ) && CssTransformRuleFile.Serialize( read ) == text && CssTransformRuleFile.Parse( CssTransformRuleFile.Serialize( CssTransformRuleSet.Empty ) ).Rules.IsEmpty, "A CSS rules file did not round-trip exactly" );
        Assert.True( Refusal( () => TransformRuleFile.Parse( text ) ) == ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, CssTransformRuleFile.RuleKind ) && RefusesForeignRuleFiles( text, Read ), "A rules file was read as rules of another kind, or a newer file was read" );
        Assert.True( Read( "{" ) == PreparationText.TheTransformRulesFileCannotBeRead && Read( text.Replace( "\"important\": true", "\"important\": true, \"script\": \"x\"", StringComparison.Ordinal ) ) == PreparationText.TheTransformRulesFileCannotBeRead && Read( text.Replace( "\"operation\": \"remove\"", "\"operation\": \"evaluate\"", StringComparison.Ordinal ) ) == PreparationText.TheTransformRulesFileCannotBeRead,
            "A newer, malformed or extended file was read" );
        Assert.True( text.Contains( "\"operation\": \"renameProperty\"", StringComparison.Ordinal ) && Read( text.Replace( "\"id\": \"" + rules.Rules[ 1 ].Id, "\"id\": \"" + rules.Rules[ 0 ].Id, StringComparison.Ordinal ) ) == ErrorText.Format( PreparationText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ),
            "A file with a repeated rule id was read" );
        return;
        string Read( string file ) => Refusal( () => CssTransformRuleFile.Parse( file ) );
    }

    // Issue #455 (no mutation; unchanged original; one-transaction apply; selected elements only): the session dry run
    // reads the Revision with its drafts and linked stylesheet and changes nothing; the explicit apply writes the
    // accepted changes as one undoable step, never edits a stylesheet or the Original, and refuses a stale preview.
    [ Fact( DisplayName = "A session CSS preview changes nothing, and applying it writes one undoable step that leaves the Original and every stylesheet byte-identical" ) ]
    public async Task AppliesCssAtomically()
    {
        var session = await CssSession();
        var ( original, revision ) = BookSnapshots( session );
        var version = session.ChangeVersion;
        var rules = new CssTransformRuleSet( [ CssRule( "p.note", "text-align: right; text-indent: 0" ) ] );
        var preview = await session.PreviewCssTransformsAsync( rules, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Findings.Select( finding => ( finding.Path, finding.Property ) ).SequenceEqual( [ ( "a.xhtml", "text-align" ), ( "a.xhtml", "text-indent" ), ( "b.xhtml", "text-align" ), ( "b.xhtml", "text-indent" ) ] ) && preview.Findings[ 0 ].EffectiveBefore is { Value: "justify", Source: "p.note" } && preview.Findings[ 2 ] is { Overridden: true, EffectiveAfter.Source: ".fixed" },
            "The session preview did not read both chapters with the linked stylesheet" );
        Assert.True( SameBooks( session, original, revision ) && session.ChangeVersion == version && !session.CanUndo, "The preview changed a resource or the history" );
        var foreign = await ( await CssSession() ).PreviewCssTransformsAsync( rules, ct: TestContext.Current.CancellationToken );
        Assert.True( await TransformRefusal( () => session.ApplyCssTransformsAsync( foreign, ct: TestContext.Current.CancellationToken ) ) == ErrorText.SourceTransformationChanged && !session.CanUndo, "Another session's preview was applied" );
        // The existing edit-conformance policy also governs rule changes: a profile without inline styles refuses the apply whole.
        Assert.True( ( await TransformRefusal( () => session.ApplyCssTransformsAsync( preview, ct: TestContext.Current.CancellationToken ) ) ).Length > 0 && !session.CanUndo && SameResources( revision, session.Project.After!.Resources.Snapshot() ),
            "A profile that forbids inline styles let the apply through or was left partly applied" );
        session.ChangeValidationProfile( session.Project.Profile with
        {
            AllowInlineStyles = true
        } );
        var steps = session.HistoryCount;
        preview = await session.PreviewCssTransformsAsync( rules, ct: TestContext.Current.CancellationToken );
        var files = await session.ApplyCssTransformsAsync( preview, [ 1, 3, 4 ], ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        Assert.True( after.GetDocumentSource( "a.xhtml" ).Contains( "<p class='note' style=\"text-align: right\">Alpha</p>", StringComparison.Ordinal ) && after.GetDocumentSource( "b.xhtml" ).Contains( "<p class='note fixed' style=\"text-align: right; text-indent: 0\">Beta</p>", StringComparison.Ordinal ), "The accepted subset was not written: " + after.GetDocumentSource( "a.xhtml" ) );
        await StyledApplyWasOneUndoableStep( session, ( original, revision ), steps, files, () => session.ApplyCssTransformsAsync( preview, ct: TestContext.Current.CancellationToken ) );
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Assert.True( await TransformCanceled( () => session.PreviewCssTransformsAsync( rules, cancellation.Token ) ), "A cancelled preview ran to its end" );
    }

    // Issue #585 (shared Text/CSS/HTML rule editor workflow: "Test ... rule order, disabled rules, scope, cancellation"), on #455's CSS
    // engine. The text (#454) and HTML (#456) engines already test these; this protects the same contract for CSS: a disabled valid rule
    // changes nothing while the rules around it keep their order, a rule listed for one content document changes only that document, and a
    // cancelled apply of a session preview leaves the Revision, the Original and the history as they were.
    [ Fact( DisplayName = "A disabled CSS rule changes nothing, a scoped CSS rule changes only its listed document, and a cancelled CSS apply writes nothing" ) ]
    public async Task CssRuleStateScopeAndCancellation()
    {
        TransformSource[] documents = [ new( "a.xhtml", Chapter( "<p class='note'>Alpha</p>" ) ), new( "b.xhtml", Chapter( "<p class='note'>Beta</p>" ) ) ];
        var first = CssRule( "p.note", "color: red" );
        var disabled = CssRule( "p.note", "replace color: red with blue" ) with
        {
            Enabled = false
        };
        var last = CssRule( "p", "text-indent: 0" ) with
        {
            Scope = TransformScope.Listed( [ "b.xhtml" ] )
        };
        var preview = CssTransformPipeline.Preview( new( [ first, disabled, last ] ), documents, ct: TestContext.Current.CancellationToken );
        Assert.Equal( [ ( "a.xhtml", "color", "red" ), ( "b.xhtml", "color", "red" ), ( "b.xhtml", "text-indent", "0" ) ],
            preview.Findings.Select( finding => ( finding.Path, finding.Property, finding.After ) ) );
        var written = preview.AcceptAll( ct: TestContext.Current.CancellationToken ).ToDictionary( file => file.Path, file => BodyOf( file.After ) );
        Assert.Equal( "\n<p class='note' style=\"color: red\">Alpha</p>\n", written[ "a.xhtml" ] );
        Assert.Equal( "\n<p class='note' style=\"color: red; text-indent: 0\">Beta</p>\n", written[ "b.xhtml" ] );

        var session = await CssSession();
        session.ChangeValidationProfile( session.Project.Profile with
        {
            AllowInlineStyles = true
        } );
        var ( original, revision ) = BookSnapshots( session );
        var history = session.HistoryCount;
        var sessionPreview = await session.PreviewCssTransformsAsync( new( [ first ] ), ct: TestContext.Current.CancellationToken );
        Assert.True( await TransformCanceled( () => session.ApplyCssTransformsAsync( sessionPreview, ct: new( true ) ) ), "A cancelled CSS apply ran to its end" );
        Assert.True( SameBooks( session, original, revision ) && session.HistoryCount == history, "A cancelled CSS apply changed a book or the history" );
    }

    private static string Chapter( string body ) => CssPage( body );
    /// <summary>An enabled rule named after its selector whose operations are read from their one-line text.</summary>
    private static CssTransformRule CssRule( string selector, string operations ) => CssTransformRule.Create( selector, selector, CssStyleOperations.Parse( operations, out _ )!.Value );
    /// <summary>The dry run of rules over one chapter, with the linked stylesheet when one is given.</summary>
    private static CssTransformPreview CssPreview( string body, string? stylesheet, params CssTransformRule[] rules ) => CssTransformPipeline.Preview( new( rules ),
        [ new( CssChapter, Chapter( body ) ) ],
        stylesheet is null ? null : new Dictionary<string, ImmutableArray<byte>>
        {
            [ CssSheet ] = [ .. Encoding.UTF8.GetBytes( stylesheet ) ]
        },
        ct: TestContext.Current.CancellationToken );
    /// <summary>
    /// Checks what an apply over the styled session owes whatever rules made it (#455 one-transaction apply and unchanged
    /// original; #469 atomic apply, Undo and stale revision guard): one undoable step over both chapters, the Original and
    /// the stylesheet byte-identical, the same preview refused a second time, and undo restoring every Revision byte.
    /// </summary>
    private static async Task StyledApplyWasOneUndoableStep( EditingSession session,
        ( IReadOnlyDictionary<string, ImmutableArray<byte>> Original, IReadOnlyDictionary<string, ImmutableArray<byte>> Revision ) before,
        int steps,
        ImmutableArray<SourceFileTransformation> files,
        Func<Task> applyAgain )
    {
        var after = session.Project.After!;
        Assert.True( files.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && session.HistoryCount == steps + 1 && session.CanUndo, "The apply was not one undoable step over both documents" );
        Assert.True( SameResources( before.Original, session.Project.Before!.Resources.Snapshot() ) && after.Resources[ CssSheet ].AsSpan().SequenceEqual( before.Revision[ CssSheet ].AsSpan() ),
            "The apply changed the Original or a stylesheet" );
        Assert.True( await TransformRefusal( applyAgain ) == ErrorText.SourceTransformationChanged && session.HistoryCount == steps + 1, "A stale preview was applied again" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( SameResources( before.Revision, session.Project.After!.Resources.Snapshot() ), "Undo did not restore every Revision byte" );
    }
}
