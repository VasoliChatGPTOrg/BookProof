using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// Ordered CSS transform rules (#455): typed style operations, the dry run over XHTML style attributes with the cascade
// before and after, the replay of accepted changes and the explicit apply through the editing session.
internal sealed partial class CoreSuite
{
    private const string CssChapter = "a.xhtml";
    private const string CssSheet = "styles/book.css";

    private async Task CssTransformChecks()
    {
        // Issue #455 (typed safe operations, import/export text): the one-line operation text an editor shows reads back to
        // the same typed operations, and a value that would fetch a remote resource or leave the declaration is refused.
        await Test( "Style operation text round-trips set, remove, rename and replace and refuses unsafe or unreadable operations",
            () =>
            {
                const string text = "color: red !important; remove font-size; rename margin-left to margin-inline-start; replace font-family: Arial with \"Noto Serif\", serif";
                var operations = CssStyleOperations.Parse( text, out var unreadable )!.Value;
                Check( unreadable is null && operations.Select( operation => operation.Kind )
                        .SequenceEqual( [ CssStyleOperationKind.Set, CssStyleOperationKind.Remove, CssStyleOperationKind.RenameProperty, CssStyleOperationKind.ReplaceValue ] ),
                    "The operation kinds were not read in order" );
                Check( operations[ 0 ] is { Property: "color", Value: "red", Important: true } && operations[ 3 ] is { Property: "font-family", Value: "Arial", Replacement: "\"Noto Serif\", serif" },
                    "A value, its importance or a replacement was not read" );
                Check( CssStyleOperations.Format( operations ) == text && CssStyleOperations.Parse( CssStyleOperations.Format( operations ), out _ )!.Value.SequenceEqual( operations ),
                    "The operation text did not round-trip" );

                string[] refused = [ "background: url(https://example.com/a.png)", "width: expression(alert(1))", "color: red } p { color: blue", "color", "rename color to color", "1color: red", "content: \"open" ];
                foreach ( var unsafeText in refused )
                {
                    Check( CssStyleOperations.Parse( unsafeText, out var piece ) is null && piece is not null, "An unsafe or unreadable operation was accepted: " + unsafeText );
                }

                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #455 (test selectors; ordered rules; selected elements only): rules run in order over the elements their
        // selectors choose, a later rule reads what an earlier one declared, and everything outside the changed style
        // attributes keeps its exact source text.
        await Test( "CSS rules change only the elements their selectors choose, run in order and leave all other source text as written",
            () =>
            {
                const string body = "<div class='box'>\n  <p class=\"note\" style='COLOR: Blue; margin:0'>One</p>\n  <p id='two'>Two</p>\n</div>\n<p data-kind=\"x\"   lang='sr'>Three</p>\n<p>Four</p>";
                var preview = CssPreview( body, null,
                    CssRule( "div.box > p", "color: red" ),
                    CssRule( "p[data-kind='x'], p:last-child", "text-indent: 1em" ),
                    CssRule( ".note", "replace color: RED with green; remove margin" ) );
                Check( preview.RuleSummaries.Select( summary => ( summary.Elements, summary.Changes ) ).SequenceEqual( [ ( 2, 2 ), ( 3, 3 ), ( 1, 2 ) ] ),
                    "The rules did not select or change the expected elements: " + string.Join( " ", preview.RuleSummaries.Select( summary => summary.Elements + "/" + summary.Changes ) ) );
                Check( preview.Findings.Select( finding => finding.Number ).SequenceEqual( Enumerable.Range( 1, 7 ) )
                       && preview.Findings[ 0 ] is { Element: "p.note", Before: "Blue", After: "red", Property: "color" }
                       && preview.Findings[ 5 ] is { Before: "red", After: "green", Operation: CssStyleOperationKind.ReplaceValue } && preview.Findings[ 5 ].DependsOn.SequenceEqual( [ 1 ] )
                       && preview.Findings[ 6 ] is { Before: "0", After: null, Operation: CssStyleOperationKind.Remove },
                    "A finding did not show the declaration before and after, or the change it reads" );

                var after = preview.AcceptAll().Single().After;
                Check( BodyOf( after ) == "\n<div class='box'>\n  <p class=\"note\" style='COLOR: green'>One</p>\n  <p id='two' style=\"color: red; text-indent: 1em\">Two</p>\n</div>\n"
                    + "<p data-kind=\"x\"   lang='sr' style=\"text-indent: 1em\">Three</p>\n<p style=\"text-indent: 1em\">Four</p>\n",
                    "The accepted changes wrote other source than expected: " + BodyOf( after ) );
                Check( preview.Resources.Single().Before == Chapter( body ) && preview.Resources.Single().Changes == 7, "The preview changed the source it was given" );

                var only = CssPreview( body, null, CssRule( "p.note", "color: Blue; margin: 0" ), CssRule( "h1", "color: red" ) );
                Check( only.Findings.IsEmpty && only.AcceptAll().IsEmpty && only.RuleSummaries.Select( summary => summary.Elements ).SequenceEqual( [ 1, 0 ] ),
                    "A rule that declares what an element already declares, or selects nothing, reported a change" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #455 (test specificity; preview cascade/effective value before and after): each change lists the value the
        // cascade gives before and after with its source, so a declaration a stylesheet's !important overrides is shown
        // as overridden instead of as an effective change.
        await Test( "A CSS change lists the cascade before and after: specificity picks the stylesheet value and an important stylesheet rule overrides the new declaration",
            () =>
            {
                const string sheet = "p { text-align: left; } p.note { text-align: justify; } #lead { text-align: center; } .fixed { text-align: end !important; }";
                var preview = CssPreview( "<p id='lead' class='note'>One</p>\n<p class='note fixed'>Two</p>\n<p class='fixed' style='text-align: start !important'>Three</p>", sheet,
                    CssRule( "p", "text-align: right" ) );
                Check( preview.Findings.Length == 3, "Not every paragraph was changed" );
                Check( preview.Findings[ 0 ] is { Before: null, After: "right", Overridden: false, EffectiveBefore: { Value: "center", Source: "#lead", FromStyleAttribute: false }, EffectiveAfter: { Value: "right", FromStyleAttribute: true } },
                    "The more specific selector did not give the value before, or the new declaration did not win" );
                Check( preview.Findings[ 1 ] is { After: "right", Overridden: true, EffectiveBefore: { Value: "end", Important: true, Source: ".fixed" }, EffectiveAfter: { Value: "end", Source: ".fixed" } },
                    "An important stylesheet declaration was not shown to override the new declaration" );
                Check( preview.Findings[ 2 ] is { Before: "start !important", After: "right", Overridden: true, EffectiveBefore: { Value: "start", FromStyleAttribute: true }, EffectiveAfter.Source: ".fixed" },
                    "Replacing an important declaration by an unimportant one did not hand the property to the stylesheet" );

                var important = CssPreview( "<p class='fixed'>Two</p>", sheet, CssRule( "p", "text-align: right !important" ) );
                Check( important.Findings.Single() is { After: "right !important", Overridden: false, EffectiveAfter: { Value: "right", Important: true, FromStyleAttribute: true } },
                    "An important declaration on the element did not win over an important stylesheet declaration" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #455 (test CSS variables): custom properties keep their letter case and their whole value, including
        // semicolons and commas inside parentheses and quotes, while ordinary property names are matched without case.
        await Test( "CSS rules set, rename and replace custom properties by exact name and keep var() values with nested separators whole",
            () =>
            {
                var preview = CssPreview( "<p style=\"--Accent: #c00; --accent: url('a;b.png'); COLOR: var(--accent, rgb(1, 2, 3)); font: 1em 'A; B'\">One</p>", null,
                    CssRule( "p", "--accent: blue; rename --Accent to --brand; replace color: var(--accent, rgb(1,  2, 3)) with var(--brand); border-color: var(--brand, red)" ) );
                Check( preview.Findings.Select( finding => ( finding.Property, finding.ResultProperty, finding.Before, finding.After ) ).SequenceEqual( [
                    ( "--accent", "--accent", "url('a;b.png')", "blue" ), ( "--Accent", "--brand", "#c00", "#c00" ),
                    ( "color", "COLOR", "var(--accent, rgb(1, 2, 3))", "var(--brand)" ), ( "border-color", "border-color", null, "var(--brand, red)" ) ] ),
                    "A custom property was matched without its case or a nested value was split: " + string.Join( " | ", preview.Findings.Select( finding => finding.Property + "=" + finding.Before + ">" + finding.After ) ) );
                Check( WrittenBody( preview ) == "<p style=\"--brand: #c00; --accent: blue; COLOR: var(--brand); font: 1em 'A; B'; border-color: var(--brand, red)\">One</p>",
                    "The custom properties were not written in place: " + WrittenBody( preview ) );

                var quoted = CssPreview( "<p style='margin:0'>One</p>", null, CssRule( "p", "font-family: \"Noto Serif\", 'A&B'" ) );
                var written = quoted.AcceptAll().Single().After;
                Check( XDocument.Parse( written ).Descendants().Single( element => element.Name.LocalName == "p" ).Attribute( "style" )!.Value == "margin: 0; font-family: \"Noto Serif\", 'A&B'",
                    "A quoted value was not escaped into a well-formed attribute: " + written );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #455 (test malformed syntax; no remote/script evaluation; deterministic diagnostics): a rule that cannot run is
        // named with its reason and refuses the whole dry run, a malformed document is refused with its path, and a
        // malformed style attribute of an element no rule changes is left as written.
        await Test( "Malformed selectors, operations, documents and style attributes are diagnosed or left untouched and never partly applied",
            async () =>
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
                Check( problems.Select( problem => problem.RuleId ).SequenceEqual( [ "blank", "broken", "pseudo", "idle", "unsafe" ] )
                       && problems[ 0 ].Message == ErrorText.Format( ErrorText.CssRuleNeedsSelector, good.Name ) && problems[ 2 ].Message == ErrorText.Format( ErrorText.CssRuleSelectsNoElement, good.Name )
                       && problems[ 3 ].Message == ErrorText.Format( ErrorText.CssRuleNeedsOperation, good.Name ) && problems[ 4 ].Message == ErrorText.Format( ErrorText.CssRuleOperationNotValid, good.Name, "background" )
                       && problems[ 1 ].Message.StartsWith( ErrorText.Format( ErrorText.CssRuleSelectorNotValid, "Broken", "" ), StringComparison.Ordinal ),
                    "The rules that cannot run were not each named with their reason: " + string.Join( " | ", problems.Select( problem => problem.RuleId + ": " + problem.Message ) ) );

                TransformSource[] documents = [ new( CssChapter, Chapter( "<p>One</p>" ) ) ];
                Check( await TransformRefusal( () => Task.FromResult( CssTransformPipeline.Preview( new( [ good, broken ] ), documents ) ) ).ConfigureAwait( false ) == problems[ 1 ].Message,
                    "A set with a malformed selector ran" );
                Check( CssTransformPipeline.Preview( new( [ good, broken with
                {
                    Enabled = false
                } ] ), documents ).Findings.Length == 1, "A disabled malformed rule stopped the dry run" );
                Check( await TransformRefusal( () => Task.FromResult( CssTransformPipeline.Preview( new( [ good with
                    {
                        Scope = TransformScope.Listed( [ CssSheet ] )
                    } ] ), documents ) ) ).ConfigureAwait( false ) == ErrorText.Format( ErrorText.TransformRuleResourceNotContent, good.Name, CssSheet ),
                    "A listed path that is not a content document was ignored" );

                var malformed = Refusal( () => CssTransformPipeline.Preview( new( [ good ] ), [ new( CssChapter, Chapter( "<p>One" ) ) ] ) );
                Check( malformed.StartsWith( CssChapter, StringComparison.Ordinal ), "A malformed document was read or was not named: " + malformed );

                const string body = "<p class='a' style='color:; : red; broken; margin: 0 ; width: calc( 1px'>One</p>\n<h2 style=';;COLOR:red;;'>Two</h2>";
                var preview = CssPreview( body, null, CssRule( "h2", "color: red; remove margin" ), CssRule( "p.missing", "color: red" ) );
                Check( preview.Findings.IsEmpty && preview.AcceptAll().IsEmpty, "An untidy style attribute that already declares the value was rewritten" );
                var touched = CssPreview( body, null, CssRule( "p", "remove margin" ) ).AcceptAll().Single().After;
                Check( touched.Contains( "<h2 style=';;COLOR:red;;'>Two</h2>", StringComparison.Ordinal ) && !touched.Contains( "margin", StringComparison.Ordinal ),
                    "An element no rule changed was rewritten, or the removed declaration stayed: " + BodyOf( touched ) );
                _ = XDocument.Parse( touched );
            } ).ConfigureAwait( false );

        // Issue #455 (reject/accept individually; diagnostics deterministic): accepting a subset writes exactly those changes,
        // a change that reads an earlier change of the same declaration cannot be written without it, and the same input
        // gives the same findings every time.
        await Test( "An accepted subset of CSS changes writes only those changes, refuses a change without the one it reads and previews the same every time",
            async () =>
            {
                const string body = "<p>One</p>\n<p>Two</p>";
                CssTransformRule[] rules = [ CssRule( "p", "color: red" ), CssRule( "p:first-child", "replace color: red with green; margin: 0" ) ];
                var preview = CssPreview( body, null, rules );
                Check( preview.Findings.Select( finding => ( finding.Offset == preview.Findings[ 0 ].Offset, finding.After ) ).SequenceEqual( [ ( true, "red" ), ( false, "red" ), ( true, "green" ), ( true, "0" ) ] ),
                    "The findings were not numbered in rule order, then document order" );
                Check( WrittenBody( preview, 2, 4 ) == "<p style=\"margin: 0\">One</p>\n<p style=\"color: red\">Two</p>", "A subset wrote other changes than the accepted ones" );
                Check( await TransformRefusal( () => Task.FromResult( preview.Accept( [ 3 ] ) ) ).ConfigureAwait( false ) == ErrorText.Format( ErrorText.CssRuleChangeNeedsEarlierChange, 3, 1 ),
                    "A change was written without the change whose declaration it reads" );
                Check( preview.Accept( [] ).IsEmpty, "Accepting nothing wrote a document" );

                // Issue #455 (preview matched nodes and effective changes; reject/accept individually): a selection takes along the
                // changes linked to a decided change and compares a change in its exact start tag, before and as accepted.
                var selection = CssTransformSelection.All( preview ).Reject( 1 );
                Check( selection.Accepted.SequenceEqual( [ 2, 4 ] ) && selection.Accept( 3 ).Accepted.SequenceEqual( [ 1, 2, 3, 4 ] ) && selection.Found( rules[ 1 ].Id ) == ( 2, 1 ),
                    "Rejecting a change kept a change that reads it, or accepting one left out the change it reads" );
                var compared = selection.Compare( 4 );
                Check( compared is { Before: "<p>", After: "<p style=\"margin: 0\">", Accepted: true, BeforeChange.Length: 0 }
                       && compared.After.Substring( compared.AfterChange.Offset, compared.AfterChange.Length ) == " style=\"margin: 0\"" && selection.Compare( 1 ) is { After: "<p style=\"margin: 0\">", Accepted: false },
                    "A change was not compared in its start tag: " + compared.Before + " → " + compared.After );

                var again = CssPreview( body, null, rules );
                Check( preview.Findings.Select( Shown ).SequenceEqual( again.Findings.Select( Shown ) ) && preview.AcceptAll().Single().After == again.AcceptAll().Single().After,
                    "Two dry runs of the same input differed" );
                return;

                static string Shown( CssTransformFinding finding ) => $"{finding.Number} {finding.Path} {finding.Offset} {finding.Element} {finding.Property} {finding.Before} {finding.After} {string.Join( ',', finding.DependsOn )}";
            } ).ConfigureAwait( false );

        // Issue #455 (import/export): a CSS rules file holds every field of every rule and operation in order, reads back to an
        // equal set and writes the same text again; the text rules reader (#454) and this reader refuse each other's files by
        // rule kind, and a newer, malformed or unusable file is refused whole.
        await Test( "CSS rules files round-trip every rule and operation in a stable text and are never read as rules of another kind",
            () =>
            {
                var rules = new CssTransformRuleSet( [ CssRule( "p.note > em", "color: red !important; remove margin; rename --Old to --new; replace font-family: Arial with \"Noto Serif\", serif" ),
                    CssRule( "h2", "text-align: center" ) with
                    {
                        Enabled = false,
                        Name = "Naslovi — центар",
                        Scope = TransformScope.Listed( [ "b.xhtml", CssChapter ] )
                    } ] );
                var text = CssTransformRuleFile.Serialize( rules );
                var read = CssTransformRuleFile.Parse( text );
                Check( read.Equals( rules ) && CssTransformRuleFile.Serialize( read ) == text && CssTransformRuleFile.Parse( CssTransformRuleFile.Serialize( CssTransformRuleSet.Empty ) ).Rules.IsEmpty,
                    "A CSS rules file did not round-trip exactly" );

                Check( Refusal( () => TransformRuleFile.Parse( text ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRuleKind, CssTransformRuleFile.RuleKind )
                       && RefusesForeignRuleFiles( text, Read ),
                    "A rules file was read as rules of another kind, or a newer file was read" );
                Check( Read( "{" ) == ErrorText.TheTransformRulesFileCannotBeRead && Read( text.Replace( "\"important\": true", "\"important\": true, \"script\": \"x\"", StringComparison.Ordinal ) ) == ErrorText.TheTransformRulesFileCannotBeRead
                    && Read( text.Replace( "\"operation\": \"remove\"", "\"operation\": \"evaluate\"", StringComparison.Ordinal ) ) == ErrorText.TheTransformRulesFileCannotBeRead,
                    "A newer, malformed or extended file was read" );
                Check( text.Contains( "\"operation\": \"renameProperty\"", StringComparison.Ordinal ) && Read( text.Replace( "\"id\": \"" + rules.Rules[ 1 ].Id, "\"id\": \"" + rules.Rules[ 0 ].Id, StringComparison.Ordinal ) )
                    == ErrorText.Format( ErrorText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ),
                    "A file with a repeated rule id was read" );
                return Task.CompletedTask;

                string Read( string file ) => Refusal( () => CssTransformRuleFile.Parse( file ) );
            } ).ConfigureAwait( false );

        // Issue #455 (no mutation; unchanged original; one-transaction apply; selected elements only): the session dry run
        // reads the Revision with its drafts and linked stylesheet and changes nothing; the explicit apply writes the
        // accepted changes as one undoable step, never edits a stylesheet or the Original, and refuses a stale preview.
        await Test( "A session CSS preview changes nothing, and applying it writes one undoable step that leaves the Original and every stylesheet byte-identical",
            async () =>
            {
                var session = await CssSession().ConfigureAwait( false );
                var ( original, revision ) = BookSnapshots( session );
                var version = session.ChangeVersion;
                var rules = new CssTransformRuleSet( [ CssRule( "p.note", "text-align: right; text-indent: 0" ) ] );
                var preview = await session.PreviewCssTransformsAsync( rules ).ConfigureAwait( false );
                Check( preview.Findings.Select( finding => ( finding.Path, finding.Property ) ).SequenceEqual( [ ( "a.xhtml", "text-align" ), ( "a.xhtml", "text-indent" ), ( "b.xhtml", "text-align" ), ( "b.xhtml", "text-indent" ) ] )
                       && preview.Findings[ 0 ].EffectiveBefore is { Value: "justify", Source: "p.note" } && preview.Findings[ 2 ] is { Overridden: true, EffectiveAfter.Source: ".fixed" },
                    "The session preview did not read both chapters with the linked stylesheet" );
                Check( SameBooks( session, original, revision ) && session.ChangeVersion == version && !session.CanUndo,
                    "The preview changed a resource or the history" );

                var foreign = await ( await CssSession().ConfigureAwait( false ) ).PreviewCssTransformsAsync( rules ).ConfigureAwait( false );
                Check( await TransformRefusal( () => session.ApplyCssTransformsAsync( foreign ) ).ConfigureAwait( false ) == ErrorText.SourceTransformationChanged && !session.CanUndo, "Another session's preview was applied" );

                // The existing edit-conformance policy also governs rule changes: a profile without inline styles refuses the apply whole.
                Check( ( await TransformRefusal( () => session.ApplyCssTransformsAsync( preview ) ).ConfigureAwait( false ) ).Length > 0 && !session.CanUndo && SameResources( revision, session.Project.After!.Resources.Snapshot() ),
                    "A profile that forbids inline styles let the apply through or was left partly applied" );
                session.ChangeValidationProfile( session.Project.Profile with
                {
                    AllowInlineStyles = true
                } );
                var steps = session.HistoryCount;
                preview = await session.PreviewCssTransformsAsync( rules ).ConfigureAwait( false );
                var files = await session.ApplyCssTransformsAsync( preview, [ 1, 3, 4 ] ).ConfigureAwait( false );
                var after = session.Project.After!;
                Check( after.GetDocumentSource( "a.xhtml" ).Contains( "<p class='note' style=\"text-align: right\">Alpha</p>", StringComparison.Ordinal )
                       && after.GetDocumentSource( "b.xhtml" ).Contains( "<p class='note fixed' style=\"text-align: right; text-indent: 0\">Beta</p>", StringComparison.Ordinal ),
                    "The accepted subset was not written: " + after.GetDocumentSource( "a.xhtml" ) );
                await StyledApplyWasOneUndoableStep( session, ( original, revision ), steps, files, () => session.ApplyCssTransformsAsync( preview ) ).ConfigureAwait( false );

                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync().ConfigureAwait( false );
                Check( await TransformCanceled( () => session.PreviewCssTransformsAsync( rules, cancellation.Token ) ).ConfigureAwait( false ), "A cancelled preview ran to its end" );
            } ).ConfigureAwait( false );
    }

    private static string Chapter( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title><link rel='stylesheet' href='{CssSheet}'/></head><body>\n{body}\n</body></html>";

    /// <summary>An enabled rule named after its selector whose operations are read from their one-line text.</summary>
    private static CssTransformRule CssRule( string selector, string operations ) => CssTransformRule.Create( selector, selector, CssStyleOperations.Parse( operations, out _ )!.Value );

    /// <summary>The dry run of rules over one chapter, with the linked stylesheet when one is given.</summary>
    private static CssTransformPreview CssPreview( string body, string? stylesheet, params CssTransformRule[] rules ) => CssTransformPipeline.Preview( new( rules ),
        [ new( CssChapter, Chapter( body ) ) ],
        stylesheet is null ? null : new Dictionary<string, ImmutableArray<byte>>
        {
            [ CssSheet ] = [ .. Encoding.UTF8.GetBytes( stylesheet ) ]
        } );

    /// <summary>
    /// Checks what an apply over the styled session owes whatever rules made it (#455 one-transaction apply and unchanged
    /// original; #469 atomic apply, Undo and stale revision guard): one undoable step over both chapters, the Original and
    /// the stylesheet byte-identical, the same preview refused a second time, and undo restoring every Revision byte.
    /// </summary>
    private async Task StyledApplyWasOneUndoableStep( EditingSession session,
        ( IReadOnlyDictionary<string, ImmutableArray<byte>> Original, IReadOnlyDictionary<string, ImmutableArray<byte>> Revision ) before,
        int steps,
        ImmutableArray<SourceFileTransformation> files,
        Func<Task> applyAgain )
    {
        var after = session.Project.After!;
        Check( files.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && session.HistoryCount == steps + 1 && session.CanUndo, "The apply was not one undoable step over both documents" );
        Check( SameResources( before.Original, session.Project.Before!.Resources.Snapshot() ) && after.Resources[ CssSheet ].AsSpan().SequenceEqual( before.Revision[ CssSheet ].AsSpan() ),
            "The apply changed the Original or a stylesheet" );
        Check( await TransformRefusal( applyAgain ).ConfigureAwait( false ) == ErrorText.SourceTransformationChanged && session.HistoryCount == steps + 1, "A stale preview was applied again" );

        await session.UndoAsync().ConfigureAwait( false );
        Check( SameResources( before.Revision, session.Project.After!.Resources.Snapshot() ), "Undo did not restore every Revision byte" );
    }

    /// <summary>A session whose Revision holds two chapters that link one stylesheet with a class rule and an important rule.</summary>
    private static async Task<EditingSession> CssSession()
    {
        return new( new ReviewProject
        {
            Before = await Styled( ( "a.xhtml", "<p class='note'>Alpha</p>" ) ).ConfigureAwait( false ),
            After = await Styled( ( "a.xhtml", "<p class='note'>Alpha</p>" ), ( "b.xhtml", "<p class='note fixed'>Beta</p>" ) ).ConfigureAwait( false )
        } );

        static Task<Book> Styled( params ( string Path, string Body )[] chapters )
        {
            var items = chapters.Select( ( chapter, index ) => $"<item id='c{index}' href='{chapter.Path}' media-type='application/xhtml+xml'/>" );
            var order = chapters.Select( ( _, index ) => $"<itemref idref='c{index}'/>" );
            var files = chapters.ToDictionary( chapter => chapter.Path, chapter => Chapter( chapter.Body ) );
            files[ CssSheet ] = "p.note { text-align: justify; } .fixed { text-align: end !important; }";
            files[ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='css' href='{CssSheet}' media-type='text/css'/>{string.Concat( items )}</manifest><spine>{string.Concat( order )}</spine></package>";
            return EpubBook( "css.epub", "package.opf", files );
        }
    }
}
