using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Preparation.Tests;

internal sealed partial class PreparationSuite
{
    private static readonly OcrHeuristicOptions EveryHeuristic = new( Unwrap: true, Dehyphenate: true, BlankParagraphs: true, SceneBreaks: true, DetectHeadings: true,
        EntityIndent: true, RenumberHeadings: true, Italicize: true );

    // Running text that OCR split in English, Serbian Latin and Serbian Cyrillic, beside structures a join must never cross.
    private const string UnwrapBody = "<p>The night was dark and the road ran on toward the old</p>\n<p>village where nobody waited for him any more.</p>\n"
        + "<p>Noć je bila tamna, a put je vodio prema starom</p>\n<p id='selo'>selu u kojem ga niko više nije čekao.</p>\n"
        + "<p>Ноћ је била тамна, а пут је водио према старом</p>\n<p>селу у којем га нико више није чекао.</p>\n"
        + "<h2>A heading that does not end</h2>\n<p>but a paragraph follows it.</p>\n<ul><li>An item that goes</li><li>on in the next item.</li></ul>\n"
        + "<table><tr><td>A cell that goes</td><td>on in the next cell.</td></tr></table>\n"
        + "<blockquote><p>A quotation that goes</p><p>on in the next paragraph.</p></blockquote>\n"
        + "<aside epub:type='footnote' id='n1'><p>A note that goes</p><p>on in the next paragraph.</p></aside>\n"
        + "<p>A paragraph that runs into</p>\n<p id='target'>a paragraph that a link targets.</p>\n<p><a href='#target'>See it.</a></p>\n"
        + "<p>and so</p>\n<p>it went on.</p>";

    // Words that OCR split at line ends, before a page marker, at a note reference and at a paragraph boundary, with the forms the
    // rest of the text uses as evidence.
    private const string DehyphenationBody = "<p>The example is short. Another example follows, and a well-known poem too.</p>\n"
        + "<p>This exam-\nple splits a word, a well-\nknown phrase splits a compound and a zorg-\nnak splits nothing known.</p>\n"
        + "<p>Učiteljica je došla. Učite-\nljica je otišla.</p>\n<p>Учитељица је дошла. Учите-\nљица је отишла.</p>\n"
        + "<p>The marker stands in exam-\n<span epub:type='pagebreak' role='doc-pagebreak' id='page9'/>ple text.</p>\n"
        + "<p>A note reference stops a split-<a epub:type='noteref' href='#n2'>2</a>\nting word.</p>\n"
        + "<p>Ovo je rečenica u kojoj se reč u pasu-</p>\n<p id='nastavak'>su nastavlja, kao u svakom pasusu.</p>\n"
        + "<aside epub:type='footnote' id='n2'><p>Note.</p></aside>";

    // Empty paragraphs OCR left between text, beside empty markers that carry an ID, semantics, a page, an anchor, a comment or an image.
    private const string BlankBody = "<p>First paragraph of the scene.</p>\n<p></p>\n<p>Second paragraph of the scene.</p>\n<p/>\n<p> <br/> </p>\n"
        + "<p>Third paragraph.</p>\n<p class='spacer'></p>\n<p>Fourth paragraph.</p>\n<p id='kept'></p>\n<p epub:type='bridgehead'></p>\n"
        + "<p><span epub:type='pagebreak' role='doc-pagebreak' id='page4'/></p>\n<p><a id='anchor'></a></p>\n<p><!-- kept --></p>\n"
        + "<p><img src='rule.png' alt=''/></p>\n<p>Fifth paragraph.</p>\n<p>Sixth paragraph.</p>\n<p>Seventh paragraph.</p>";

    private const string SceneBody = "<p>The first scene ends here.</p>\n<p id='s1'>* * *</p>\n<p>The second scene begins.</p>\n<p>⁂</p>\n"
        + "<p>The third scene begins.</p>\n<p>~</p>\n<p>The fourth scene begins.</p>\n<p><a id='mark'></a>***</p>\n<p>The end.</p>";

    private const string HeadingBody = "<p>CHAPTER 3</p>\n<p>It was a cold morning when the story began.</p>\n<p>Glava III</p>\n"
        + "<p>Bilo je hladno jutro kada je priča počela.</p>\n<p>ГЛАВА III</p>\n<p>Било је хладно јутро када је прича почела.</p>\n"
        + "<p>The road went on and on until</p>\n<p>12</p>\n<p>miles later he stopped.</p>";

    // A heading candidate whose open ending would also let the unwrap rule join it to the next paragraph.
    private const string PrecedenceBody = "<p>Text that closes.</p>\n<p>CHAPTER 4</p>\n<p>and so the story went on and on.</p>";

    // Indents typed as non-breaking and fixed-width spaces (#690, transferred from #452 entityIndent), beside spaces that glue a word,
    // sit inside markup, add to a stated indent, align verse lines or open a heading. Owner decision of 2026-12-10 on #690, changing
    // the expectations of a8406a3f: the proposal removes the spaces and keeps the opening tag; the CSS indent named by its subject is
    // set through direct formatting on Apply, never as an inline style.
    // sit inside markup, add to a stated indent, align verse lines or open a heading.
    private const string IndentBody = "<p>&#160;&#160;&#160;&#160;The first paragraph is indented by four spaces.</p>\n"
        + "<p>\n  &#160; &#160; The second one mixes them with ordinary spaces.</p>\n<p style='color: red'>&#x2003;An em space opens this one.</p>\n"
        + "<p>&#160;Only one space glues this paragraph.</p>\n<p>&#160;&#160;&#160;<em>Markup</em> follows a narrower indent.</p>\n"
        + "<p><em>&#160;&#160;</em>The indent is inside markup.</p>\n<p style='text-indent: 2em'>&#160;&#160;An author indent is stated.</p>\n"
        + "<p>&#160;&#160;&#160;&#160;A verse line<br/>&#160;&#160;&#160;&#160;and its aligned line.</p>\n<h2>&#160;&#160;A heading</h2>";

    // Headings that skip levels inside a document and across documents (#690, transferred from #452 renumberHeadings), beside a
    // heading in an aside that keeps its level and opens none.
    private const string SkippingHeadings = "<h1>Part One</h1>\n<h3>Chapter 1</h3>\n<p>Text.</p>\n<h5 class='minor'>A section</h5>\n<p>Text.</p>\n"
        + "<h3>Chapter 2</h3>\n<h4>Section 2.1</h4>\n<aside><h6>Sidebar</h6></aside>\n<h6>Deep</h6>";

    // Plain-text italic markers in English, Serbian Latin and Serbian Cyrillic (#690, transferred from #452 italicize), beside
    // underscores inside a word, a note mark, literal code, a pair split by markup and a bold marker pair.
    private const string ItalicBody = "<p>She said it was _very_ important and _truly_ urgent.</p>\n<p>Read *The Hobbit* again.</p>\n"
        + "<p>The variable snake_case_name stays.</p>\n<p>A note mark *1* stays.</p>\n<p>Code <code>_x_</code> stays.</p>\n"
        + "<p>Split _across <b>markup</b>_ stays.</p>\n<p>Bold **strong** stays.</p>\n<p>Rekla je _reč_, a ćirilica _реч_.</p>";

    private async Task OcrHeuristicChecks()
    {
        // Issue #452 (Independently toggle and tune ... off by default): no rule runs unless it is enabled, and the print profile's
        // heuristic switch is off until the user turns it on, so opening or printing a book never proposes OCR edits by itself.
        await Test( "OCR heuristics are off by default, follow the print profile's switch, toggles and tuning, and each rule proposes only its own edits",
            CheckOcrHeuristicSwitches );
        // Issue #452 (test noisy OCR and clean books): every rule stays silent on a well-formed book, so proposals appear only where
        // OCR damage leaves evidence and a clean book is never rewritten by guesswork.
        await Test( "Every OCR heuristic leaves the clean sample books without a proposal", CheckOcrHeuristicsOnCleanBooks );
        // Issue #452 (unwrap ... use evidence and context; preserve notes and links): paragraphs OCR split mid-sentence join in every
        // script with the evidence that supports them, the unwrap factor grades short lines, and no join crosses a heading, list,
        // table, quotation, note or an ID a link targets.
        await Test( "OCR unwrap joins split running text with its evidence, keeps IDs and never crosses headings, lists, tables, quotations, notes or link targets",
            CheckOcrUnwrap );
        // Issue #452 (dehyphenation ... use evidence and context rather than unconditional guess): the existing OCR line-wrap review
        // finds the split words, and the book's other forms decide whether each joins or keeps a compound's hyphen, with low confidence
        // when the book offers no evidence; markers in the word stay and a note reference stops the join.
        await Test( "OCR dehyphenation weighs the line-wrap review's split words against the book's forms in every script and keeps markers",
            CheckOcrDehyphenation );
        // Issue #452 (blank paragraphs ... preserve meaningful empty markers): only empty paragraphs that carry nothing are removed,
        // graded by where they stand, while empty markers with an ID, semantics, a page, an anchor, a comment or an image stay.
        await Test( "OCR blank paragraph removal keeps every meaningful empty marker and grades soft scene breaks and styled spacers lower",
            CheckOcrBlankParagraphs );
        // Issue #452 (scene breaks ... preserve meaningful empty markers): an ornament paragraph becomes the configured thematic break or
        // marker text with its ID kept, an ambiguous marker is graded lower, a marker holding an anchor is left alone, and an invalid
        // replacement is refused before anything is read.
        await Test( "OCR scene breaks become the configured break or marker with their IDs and refuse an invalid replacement", CheckOcrSceneBreaks );
        // Issue #452 (headings/levels ... use evidence and context): unmarked chapter lines in English, Serbian Latin and Serbian
        // Cyrillic followed by body text are proposed at the level the book already uses, and a page number inside a sentence is not.
        await Test( "OCR heading detection proposes CHAPTER 3, Glava III and ГЛАВА III at the book's level and skips a page number inside a sentence",
            CheckOcrHeadings );
        // Issue #452 (Each rule reports locations/confidence and before/after, allow acceptance/rejection; no hidden mutation):
        // overlapping candidates resolve the same way on every run, any accepted subset changes exactly its own ranges, and a stale
        // source, a foreign document or overlapping proposals are refused.
        await Test( "OCR heuristic proposals are deterministic and never overlap, and applying any subset changes exactly those ranges or refuses a stale source",
            CheckOcrHeuristicAcceptance );
        // Issue #452 (Reuse shared pipeline ... no hidden mutation): the analysis reads the revision's current drafts, reports an invalid
        // draft as unreadable instead of guessing, treats every ID as a possible link target meanwhile, and changes no draft or book.
        await Test( "OCR heuristics read current revision drafts, report an invalid draft as unreadable and change neither drafts nor the book",
            CheckOcrHeuristicDrafts );
        // Issue #690 (transferred #452 acceptance: entity indent ... off by default, use evidence and context rather than unconditional
        // guess; each rule reports confidence and before/after): a typed indent at the start of a running-text paragraph becomes the
        // CSS text-indent of the same width in the paragraph's own style, repeated indents are graded high and a lone or verse indent
        // lower, while a single gluing space, an indent inside markup, a stated author indent and a heading are left as written.
        await Test( "OCR entity indent replaces typed paragraph indents with the CSS text-indent of their width and leaves glue, markup, stated indents and headings",
            CheckOcrEntityIndent );
        // Issue #690 (transferred #452 acceptance: headings/levels ... use evidence and context; each rule reports confidence and
        // before/after): headings that skip a level under the heading they fall under move up to close the gap in reading order across
        // the book, keeping their IDs, classes and content; a skip that only appears across documents is graded lower; the first heading,
        // a heading without a skip and a heading outside running text keep their levels.
        await Test( "OCR heading level repair closes skipped levels across the book, keeps attributes and grades a skip across documents lower",
            CheckOcrHeadingLevels );
        // Issue #690 (transferred #452 acceptance: italic patterns ... use evidence and context rather than unconditional guess; each
        // rule reports confidence and before/after): words between a pair of underscores or asterisks become italic without the
        // markers in every script, a single or asterisk pair is graded lower, and markers inside a word, around digits, in code,
        // across markup or doubled for bold stay as written.
        await Test( "OCR italic pattern recognition italicizes marked words in every script and leaves word-internal, numeric, literal, split and bold markers",
            CheckOcrItalicPatterns );
    }

    private static Task CheckOcrHeuristicSwitches()
    {
        const string noisy = "<p>A line that runs on and</p><p>continues here.</p><p></p><p>* * *</p>";
        Check( !OcrHeuristicOptions.Disabled.AnyEnabled && OcrHeuristics.Analyze( HeuristicBook( ( "book.xhtml", noisy ) ), new() ) == OcrHeuristicResult.Empty,
            "A heuristic ran without being enabled" );

        var profile = PrintProfiles.Create( "ocr", "OCR" );
        var enabled = PrintProfiles.Set( profile, "heuristics", PrintSettingValue.Of( true ) );
        var tuned = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( enabled, "unwrap", PrintSettingValue.Of( false ) ), "unwrapFactor", PrintSettingValue.Of( 0.6m ) ),
            "sceneReplacement", PrintSettingValue.Of( " ⁂ " ) );
        Check( OcrHeuristicOptions.FromProfile( profile ) == OcrHeuristicOptions.Disabled && OcrHeuristicOptions.FromProfile( enabled ) == EveryHeuristic
            && OcrHeuristicOptions.FromProfile( tuned ) == EveryHeuristic with
            {
                Unwrap = false,
                UnwrapFactor = 0.6,
                SceneReplacement = "⁂"
            },
            "The print profile's heuristic settings were not read as stated" );

        // Issue #443 (contextual dependencies): the heuristics read a profile as the toggles its settings wait for say. Nothing
        // runs with unwrapping stated but heuristic processing off, and unwrapping runs once both are on. These two assertions
        // came from the Core print inspector check "Switching on one paragraph spacing mode…" when the heuristics left Core (#649).
        var unwrapping = PrintProfiles.Set( profile, "unwrap", PrintSettingValue.Of( true ) );
        Check( !OcrHeuristicOptions.FromProfile( unwrapping ).AnyEnabled && OcrHeuristicOptions.FromProfile( PrintProfiles.Set( enabled, "unwrap", PrintSettingValue.Of( true ) ) ).Unwrap,
            "The heuristics read differ from the toggles their settings wait for" );

        var proposed = Enum.GetValues<HeuristicRule>().ToDictionary( rule => rule, rule => Proposals( noisy, Only( rule ) ).Select( proposal => proposal.Rule ).Distinct().ToArray() );
        Check( proposed[ HeuristicRule.Unwrap ] is [ HeuristicRule.Unwrap ] && proposed[ HeuristicRule.BlankParagraphs ] is [ HeuristicRule.BlankParagraphs ]
            && proposed[ HeuristicRule.SceneBreaks ] is [ HeuristicRule.SceneBreaks ] && proposed[ HeuristicRule.Dehyphenate ] is [] && proposed[ HeuristicRule.Headings ] is [],
            "A rule proposed another rule's edits or missed its own" );
        return Task.CompletedTask;
    }

    /// <summary>A sample book the project copies beside the suite.</summary>
    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ) );

    private static async Task CheckOcrHeuristicsOnCleanBooks()
    {
        foreach ( var name in new[] { "revision.epub", "original.html" } )
        {
            var input = OcrHeuristicInput.Capture( await Sample( name ) );
            var result = OcrHeuristics.Analyze( input, EveryHeuristic );
            Check( input.Documents.Length > 0 && result is { Proposals.Length: 0, UnreadableDocuments.Length: 0 },
                $"{name} was not read or got proposals: " + string.Join( " | ", result.Proposals.Select( proposal => proposal.Description ) ) );
        }
    }

    private static Task CheckOcrUnwrap()
    {
        var joins = Proposals( UnwrapBody, Only( HeuristicRule.Unwrap ) );
        CheckListed( "joins",
            joins,
            join => ( join.Before, join.After, join.Confidence ),
            [ ( "</p>\n<p>", " ", HeuristicConfidence.High ),
                ( "</p>\n<p id='selo'>", " <span id='selo'></span>", HeuristicConfidence.High ), ( "</p>\n<p>", " ", HeuristicConfidence.High ),
                ( "</p>\n<p>", " ", HeuristicConfidence.Medium ) ] );
        Check( joins[ 0 ].Evidence.Select( item => item.Kind ).SequenceEqual( [ HeuristicEvidenceKind.OpenSentence, HeuristicEvidenceKind.LowercaseContinuation, HeuristicEvidenceKind.LongLine ] )
            && joins[ 3 ].Evidence is [ _, _, { Kind: HeuristicEvidenceKind.ShortLine, Supports: false, Threshold: OcrHeuristicOptions.DefaultUnwrapFactor } ]
            && joins.All( join => join is { Action: HeuristicAction.JoinParagraphs, Description.Length: > 0 } && join.Evidence.All( item => item.Description.Length > 0 ) ),
            "The evidence did not explain the joins" );
        Check( Proposals( UnwrapBody, Only( HeuristicRule.Unwrap, new( UnwrapFactor: 0.1 ) ) ).All( join => join.Confidence == HeuristicConfidence.High ),
            "A lower unwrap factor did not accept the short line" );

        var joined = AcceptAll( UnwrapBody, joins );
        Check( Holds( joined, "toward the old village where", "prema starom <span id='selo'></span>selu u kojem", "према старом селу у којем", "<p>and so it went on.</p>" )
            && Markers( joined ).SequenceEqual( Markers( NoteSource( UnwrapBody ) ) ), "The joined text or its IDs and links were wrong" );

        var navigation = new HeuristicDocument( "nav.xhtml", NoteSource( "<nav><ol><li><a href='book.xhtml#selo'>Selo</a></li></ol></nav>" ) );
        var linked = OcrHeuristics.Analyze( HeuristicBook( ( "book.xhtml", UnwrapBody ) ) with
        {
            LinkSources = [ navigation ]
        }, Only( HeuristicRule.Unwrap ) ).Proposals;
        Check( linked.Length == 3 && !Replaces( linked, "selo" ), "A paragraph the navigation links to was joined into another" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrDehyphenation()
    {
        var source = NoteSource( DehyphenationBody );
        var words = Proposals( DehyphenationBody, Only( HeuristicRule.Dehyphenate ) );
        CheckListed( "split words",
            words,
            word => ( word.Action, word.Confidence, word.Subject ),
            [ ( HeuristicAction.JoinWord, HeuristicConfidence.High, "example" ),
                ( HeuristicAction.KeepCompoundHyphen, HeuristicConfidence.High, "well-known" ),
                ( HeuristicAction.JoinWord, HeuristicConfidence.Low, "zorgnak" ),
                ( HeuristicAction.JoinWord, HeuristicConfidence.High, "Učiteljica" ),
                ( HeuristicAction.JoinWord, HeuristicConfidence.High, "Учитељица" ),
                ( HeuristicAction.JoinWord, HeuristicConfidence.High, "example" ),
                ( HeuristicAction.JoinWord, HeuristicConfidence.High, "pasusu" ) ] );
        Check( words[ 1 ] is { Before: "-\n", After: "-" } && words[ 1 ].Evidence.Select( item => ( item.Kind, item.Supports, item.Measure ) ).SequenceEqual( [
            ( HeuristicEvidenceKind.LineEndHyphen, true, 0 ), ( HeuristicEvidenceKind.JoinedWordMissing, true, 0 ), ( HeuristicEvidenceKind.HyphenatedFormFound, true, 1 ),
            ( HeuristicEvidenceKind.CompoundPrefix, true, 0 ) ] )
            && words[ 2 ].Evidence.Any( item => item is { Kind: HeuristicEvidenceKind.JoinedWordMissing, Supports: false } ),
            "The evidence for keeping a compound or joining an unknown word was wrong" );

        var review = OcrHyphenation.Preview( source, 0, source.Length, false ).Changes.Select( change => ( change.Start, change.Length ) ).Order();
        Check( review.SequenceEqual( words.Where( word => word.Action == HeuristicAction.JoinWord && word.Subject != "pasusu" ).Select( word => ( word.Offset, word.Length ) ) ),
            "The heuristic and the OCR line-wrap review found different split words" );

        var repaired = AcceptAll( DehyphenationBody, words );
        Check( Holds( repaired, "This example splits a word, a well-known phrase splits a compound and a zorgnak splits", "Učiteljica je otišla", "Учитељица је отишла",
            "exam<span epub:type='pagebreak' role='doc-pagebreak' id='page9'/>ple text", "split-<a epub:type='noteref' href='#n2'>2</a>\nting",
            "pasu<span id='nastavak'></span>su nastavlja" ) && Markers( repaired ).SequenceEqual( Markers( source ) ),
            "The repaired words lost a marker, a note reference or an ID" );
        Check( !Replaces( Proposals( DehyphenationBody, Only( HeuristicRule.Unwrap ) ), "nastavak" ), "Unwrap joined a paragraph that ends inside a word with a space" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrBlankParagraphs()
    {
        var blanks = Proposals( BlankBody, Only( HeuristicRule.BlankParagraphs ) );
        CheckListed( "removable blanks",
            blanks,
            blank => ( blank.Before, blank.After, blank.Confidence ),
            [ ( "\n<p></p>", "", HeuristicConfidence.Medium ),
                ( "\n<p/>", "", HeuristicConfidence.High ), ( "\n<p> <br/> </p>", "", HeuristicConfidence.High ), ( "\n<p class='spacer'></p>", "", HeuristicConfidence.Low ) ] );
        Check( blanks.All( blank => blank.Action == HeuristicAction.RemoveBlankParagraph ) && blanks[ 0 ].Evidence.Any( item => item is { Kind: HeuristicEvidenceKind.SoftSceneBreak, Supports: false } )
            && blanks[ 3 ].Evidence.Any( item => item is { Kind: HeuristicEvidenceKind.StyledSpacer, Subject: "spacer" } ),
            "A blank's doubt was not reported" );

        var cleaned = AcceptAll( BlankBody, blanks );
        Check( Holds( cleaned, "<p id='kept'></p>", "<p epub:type='bridgehead'></p>", "id='page4'", "<a id='anchor'></a>", "<!-- kept -->", "rule.png", "scene.</p>\n<p>Third" ),
            "A meaningful empty marker was removed or a blank stayed" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrSceneBreaks()
    {
        var breaks = Proposals( SceneBody, Only( HeuristicRule.SceneBreaks ) );
        CheckListed( "scene breaks",
            breaks,
            scene => ( scene.Subject, scene.After, scene.Confidence ),
            [ ( "* * *", "<hr id='s1' class=\"scene-break\"/>", HeuristicConfidence.High ),
                ( "⁂", "<hr class=\"scene-break\"/>", HeuristicConfidence.High ), ( "~", "<hr class=\"scene-break\"/>", HeuristicConfidence.Medium ) ] );
        Check( Markers( AcceptAll( SceneBody, breaks ) ).SequenceEqual( Markers( NoteSource( SceneBody ) ) ), "A scene break lost an ID" );
        Check( Proposals( SceneBody, Only( HeuristicRule.SceneBreaks, new( SceneReplacement: "* * *" ) ) ).Select( scene => scene.After ).SequenceEqual( [ "<p>* * *</p>", "<p>* * *</p>" ] )
            && Proposals( SceneBody, Only( HeuristicRule.SceneBreaks, new( SceneBreakClass: "" ) ) )[ 0 ].After == "<hr id='s1'/>",
            "The configured marker text or break class was not written" );

        var input = HeuristicBook( ( "book.xhtml", SceneBody ) );
        var invalid = ErrorText.Format( PreparationText.HeuristicSceneReplacementInvalid, OcrHeuristicOptions.MaximumSceneReplacementLength );
        Check( Refusal( () => OcrHeuristics.Analyze( input, new( SceneBreaks: true, SceneReplacement: new string( '*', OcrHeuristicOptions.MaximumSceneReplacementLength + 1 ) ) ) ) == invalid
            && Refusal( () => OcrHeuristics.Analyze( input, new( SceneBreaks: true, SceneReplacement: "*\a*" ) ) ) == invalid
            && Throws<ArgumentOutOfRangeException>( () => OcrHeuristics.Analyze( input, new( Unwrap: true, UnwrapFactor: 1.5 ) ) )
            && Throws<ArgumentException>( () => OcrHeuristics.Analyze( input, new( SceneBreaks: true, SceneBreakClass: "a\nb" ) ) ),
            "An invalid scene replacement, break class or unwrap factor was accepted" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrEntityIndent()
    {
        var indents = Proposals( IndentBody, Only( HeuristicRule.EntityIndent ) );
        CheckListed( "entity indents",
            indents,
            indent => ( indent.Before, indent.After, indent.Confidence ),
            [ ( "<p>&#160;&#160;&#160;&#160;", "<p>", HeuristicConfidence.High ),
                ( "<p>\n  &#160; &#160; ", "<p>", HeuristicConfidence.High ),
                ( "<p style='color: red'>&#x2003;", "<p style='color: red'>", HeuristicConfidence.High ),
                ( "<p>&#160;&#160;&#160;", "<p>", HeuristicConfidence.Medium ),
                ( "<p>&#160;&#160;&#160;&#160;", "<p>", HeuristicConfidence.Medium ) ] );
        Check( Observed( indents[ 3 ], HeuristicEvidenceKind.TypedIndent, HeuristicEvidenceKind.SingleIndent )
            && Observed( indents[ 4 ], HeuristicEvidenceKind.TypedIndent, HeuristicEvidenceKind.RepeatedIndent, HeuristicEvidenceKind.IndentedLines )
            && indents[ 0 ].Description == ErrorText.Format( PreparationText.HeuristicReplaceEntityIndent, "1em" )
            && indents.Select( indent => indent.Subject ).SequenceEqual( [ "1em", "1em", "1em", "0.75em", "1em" ] ),
            "The entity indent evidence or description was wrong" );
        CheckAcceptedKeeps( IndentBody,
            indents,
            "the typed indents",
            "<p>The first paragraph",
            "<p><em>Markup</em>",
            "<p>&#160;Only one space",
            "<p><em>&#160;&#160;</em>The indent",
            "<p style='text-indent: 2em'>&#160;&#160;An author",
            "<br/>&#160;&#160;&#160;&#160;and its",
            "<h2>&#160;&#160;A heading" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrHeadingLevels()
    {
        var input = HeuristicBook( ( "book.xhtml", SkippingHeadings ), ( "second.xhtml", "<h3 id='c3'>Chapter 3</h3>\n<p>Text.</p>" ) );
        var repairs = OcrHeuristics.Analyze( input, Only( HeuristicRule.RenumberHeadings ) ).Proposals;
        CheckListed( "heading level repairs",
            repairs,
            repair => ( repair.Path, repair.After, repair.Level, repair.Confidence ),
            [ ( "book.xhtml", "<h2>Chapter 1</h2>", 2, HeuristicConfidence.High ),
                ( "book.xhtml", "<h3 class='minor'>A section</h3>", 3, HeuristicConfidence.High ),
                ( "book.xhtml", "<h2>Chapter 2</h2>", 2, HeuristicConfidence.High ),
                ( "book.xhtml", "<h3>Section 2.1</h3>", 3, HeuristicConfidence.High ),
                ( "book.xhtml", "<h4>Deep</h4>", 4, HeuristicConfidence.High ),
                ( "second.xhtml", "<h2 id='c3'>Chapter 3</h2>", 2, HeuristicConfidence.Medium ) ] );
        Check( repairs[ 1 ].Evidence is [ { Kind: HeuristicEvidenceKind.SkippedHeadingLevel, Supports: true, Measure: 5, Threshold: 3 } ]
            && Observed( repairs[ 5 ], HeuristicEvidenceKind.SkippedHeadingLevel, HeuristicEvidenceKind.SkipAcrossDocuments )
            && repairs[ 0 ].Description == ErrorText.Format( PreparationText.HeuristicRenumberHeading, "Chapter 1", 2 ),
            "The heading level evidence or description was wrong" );
        Check( Proposals( "<h2>First</h2>\n<p>Text.</p>\n<h3>Next</h3>\n<h2>Again</h2>\n<h4>Deeper</h4>", Only( HeuristicRule.RenumberHeadings ) ) is [ { After: "<h3>Deeper</h3>" } ],
            "The first heading or a heading without a skip changed its level" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrItalicPatterns()
    {
        var italics = Proposals( ItalicBody, Only( HeuristicRule.Italicize ) );
        CheckListed( "italic patterns",
            italics,
            italic => ( italic.Subject, italic.Before, italic.After, italic.Confidence ),
            [ ( "very", "_very_", "<i>very</i>", HeuristicConfidence.High ),
                ( "truly", "_truly_", "<i>truly</i>", HeuristicConfidence.High ),
                ( "The Hobbit", "*The Hobbit*", "<i>The Hobbit</i>", HeuristicConfidence.Low ),
                ( "reč", "_reč_", "<i>reč</i>", HeuristicConfidence.High ),
                ( "реч", "_реч_", "<i>реч</i>", HeuristicConfidence.High ) ] );
        Check( italics[ 0 ].Evidence.Select( item => ( item.Kind, item.Measure ) ).SequenceEqual( [ ( HeuristicEvidenceKind.ItalicMarkers, 0d ), ( HeuristicEvidenceKind.RepeatedItalicMarkers, 4d ) ] )
            && Observed( italics[ 2 ], HeuristicEvidenceKind.ItalicMarkers, HeuristicEvidenceKind.SingleItalicMarkers, HeuristicEvidenceKind.AsteriskMarkers )
            && italics[ 0 ].Description == ErrorText.Format( PreparationText.HeuristicItalicize, "very" ),
            "The italic pattern evidence or description was wrong" );
        CheckAcceptedKeeps( ItalicBody,
            italics,
            "the marked words",
            "it was <i>very</i> important and <i>truly</i> urgent",
            "snake_case_name",
            "*1*",
            "<code>_x_</code>",
            "_across <b>markup</b>_",
            "**strong**" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrHeadings()
    {
        var headings = Proposals( HeadingBody, Only( HeuristicRule.Headings ) );
        CheckListed( "headings",
            headings,
            heading => ( heading.After, heading.Level, heading.Confidence ),
            [ ( "<h1>CHAPTER 3</h1>", 1, HeuristicConfidence.High ),
                ( "<h1>Glava III</h1>", 1, HeuristicConfidence.High ), ( "<h1>ГЛАВА III</h1>", 1, HeuristicConfidence.High ) ] );
        Check( headings[ 0 ].Evidence.Select( item => item.Kind ).SequenceEqual( [ HeuristicEvidenceKind.HeadingKeyword, HeuristicEvidenceKind.Capitals,
            HeuristicEvidenceKind.BodyTextFollows, HeuristicEvidenceKind.IsolatedBlock, HeuristicEvidenceKind.DefaultHeadingLevel ] ),
            "The heading evidence was wrong" );

        var marked = OcrHeuristics.Analyze( HeuristicBook( ( "one.xhtml", "<h2>Chapter 1</h2>\n<p>The first chapter is marked already.</p>" ), ( "book.xhtml", HeadingBody ) ),
            Only( HeuristicRule.Headings ) ).Proposals;
        Check( marked.Length == 3 && marked.All( heading => heading is { Path: "book.xhtml", Level: 2 } && heading.After.StartsWith( "<h2>", StringComparison.Ordinal )
            && heading.Evidence[ ^ 1 ] is { Kind: HeuristicEvidenceKind.HeadingLevelFromBook, Measure: 2 } ),
            "The book's chapter level was not followed" );
        return Task.CompletedTask;
    }

    private static Task CheckOcrHeuristicAcceptance()
    {
        var input = HeuristicBook( ( "one.xhtml", UnwrapBody ), ( "two.xhtml", DehyphenationBody ), ( "three.xhtml", BlankBody ), ( "four.xhtml", SceneBody ),
            ( "five.xhtml", HeadingBody ), ( "six.xhtml", PrecedenceBody ) );
        var result = OcrHeuristics.Analyze( input, EveryHeuristic );
        var proposals = result.Proposals;
        Check( proposals.SequenceEqual( OcrHeuristics.Analyze( input, EveryHeuristic ).Proposals ) && proposals.Length > 20
            && proposals.Zip( proposals.Skip( 1 ) ).All( pair => pair.First.Path != pair.Second.Path || pair.First.End <= pair.Second.Offset ),
            "The proposals changed between runs or overlap" );
        foreach ( var document in input.Documents )
        {
            Check( Markers( OcrHeuristics.Apply( document, result.In( document.Path ) ) ).SequenceEqual( Markers( document.Source ) ),
                $"Accepting every proposal of {document.Path} lost an ID, a link or a note" );
        }

        var precedence = input.Documents[ 5 ];
        var heading = result.In( precedence.Path ).Single();
        var join = OcrHeuristics.Analyze( input, Only( HeuristicRule.Unwrap ) ).In( precedence.Path ).Single();
        Check( heading.Action == HeuristicAction.MarkHeading && join.Offset < heading.End && heading.Offset < join.End
            && Refusal( () => OcrHeuristics.Apply( precedence, [ heading, join ] ) ) == PreparationText.HeuristicProposalsOverlap,
            "The heading did not win over the overlapping join, or overlapping proposals were applied" );

        var words = input.Documents[ 1 ];
        var accepted = result.In( words.Path ).Where( ( _, index ) => index % 2 == 0 ).ToArray();
        var expected = Spliced( words.Source, accepted );
        Check( OcrHeuristics.Apply( words, accepted ) == expected && OcrHeuristics.Apply( words, accepted.Reverse().Concat( accepted ) ) == expected
            && OcrHeuristics.Apply( words, [] ) == words.Source,
            "An accepted subset changed more or less than its own ranges" );
        Check( Refusal( () => OcrHeuristics.Apply( words with
        {
            Source = "<!-- changed -->" + words.Source
        }, accepted ) ) == ErrorText.SourceTransformationChanged
            && Throws<ArgumentException>( () => OcrHeuristics.Apply( precedence, accepted ) ),
            "A stale source or another document's proposals were applied" );
        Check( Throws<OperationCanceledException>( () => OcrHeuristics.Analyze( input, EveryHeuristic, new CancellationToken( true ) ) ), "A cancelled run went on" );
        return Task.CompletedTask;
    }

    private static async Task CheckOcrHeuristicDrafts()
    {
        var chapters = await ChapterBook( ( "one.xhtml", "<p>The line runs on and</p>\n<p id='next'>continues in the next paragraph.</p>\n<p>Short and</p>\n<p>closed.</p>" ),
            ( "two.xhtml", "<p>Second chapter.</p>" ) );
        var saved = chapters.GetResourceSource( "one.xhtml" );
        var session = new EditingSession( new()
        {
            After = chapters
        } );
        var one = session.Open( BookSide.Revision, "one.xhtml" );
        var draft = one.Draft.Replace( "continues in", "goes on in", StringComparison.Ordinal );
        session.UpdateDraft( one, draft );
        session.UpdateDraft( session.Open( BookSide.Revision, "two.xhtml" ), "<p>broken" );

        var result = OcrHeuristics.Analyze( OcrHeuristicInput.Capture( session ), Only( HeuristicRule.Unwrap ) );
        Check( result.UnreadableDocuments.SequenceEqual( [ "two.xhtml" ] ) && result.Proposals is [ { Path: "one.xhtml", Before: "</p>\n<p>" } join ]
            && draft.Substring( join.Offset, join.Length ) == join.Before && draft.IndexOf( "Short and", StringComparison.Ordinal ) < join.Offset,
            "The analysis did not read the drafts, or joined a paragraph with an ID while a document was unreadable" );
        Check( one.Draft == draft && chapters.GetResourceSource( "one.xhtml" ) == saved, "The analysis changed a draft or the book" );
        Check( Throws<BookOperationRefusedException>( () => OcrHeuristicInput.Capture( new EditingSession( new() ) ) ), "Drafts were captured without a revision" );
    }

    /// <summary>Options that enable only <paramref name="rule"/>, with the tuning of <paramref name="tuning"/>.</summary>
    private static OcrHeuristicOptions Only( HeuristicRule rule, OcrHeuristicOptions? tuning = null ) => ( tuning ?? OcrHeuristicOptions.Disabled ) with
    {
        Unwrap = rule == HeuristicRule.Unwrap,
        Dehyphenate = rule == HeuristicRule.Dehyphenate,
        BlankParagraphs = rule == HeuristicRule.BlankParagraphs,
        SceneBreaks = rule == HeuristicRule.SceneBreaks,
        DetectHeadings = rule == HeuristicRule.Headings,
        EntityIndent = rule == HeuristicRule.EntityIndent,
        RenumberHeadings = rule == HeuristicRule.RenumberHeadings,
        Italicize = rule == HeuristicRule.Italicize
    };

    /// <summary>Content documents in reading order whose bodies hold the given markup, with the EPUB namespace declared.</summary>
    private static OcrHeuristicInput HeuristicBook( params ( string Path, string Body )[] documents ) =>
        new( [ .. documents.Select( document => new HeuristicDocument( document.Path, NoteSource( document.Body ) ) ) ], [] );

    /// <summary>The proposals for one document, book.xhtml, whose body holds <paramref name="body"/>.</summary>
    private static ImmutableArray<HeuristicProposal> Proposals( string body, OcrHeuristicOptions options ) =>
        OcrHeuristics.Analyze( HeuristicBook( ( "book.xhtml", body ) ), options ).Proposals;

    /// <summary>Whether a proposal rests on exactly these observations, in order.</summary>
    private static bool Observed( HeuristicProposal proposal, params HeuristicEvidenceKind[] kinds ) => proposal.Evidence.Select( item => item.Kind ).SequenceEqual( kinds );

    /// <summary>Accepts every proposal for <paramref name="body"/> and checks that the result holds each expected stretch.</summary>
    private static void CheckAcceptedKeeps( string body, ImmutableArray<HeuristicProposal> proposals, string what, params string[] expected )
    {
        var applied = AcceptAll( body, proposals );
        Check( expected.All( stretch => applied.Contains( stretch, StringComparison.Ordinal ) ), $"Accepting changed more than {what}: " + applied );
    }

    /// <summary>Checks that the proposals, each described as <paramref name="describe"/> reads it, are exactly the expected ones in order.</summary>
    private static void CheckListed<T>( string what, IEnumerable<HeuristicProposal> proposals, Func<HeuristicProposal, T> describe, T[] expected )
    {
        var listed = proposals.Select( describe ).ToArray();
        Check( listed.SequenceEqual( expected ), $"The {what} were wrong: " + string.Join( " | ", listed ) );
    }

    /// <summary>Whether a proposal replaces source that holds <paramref name="text"/>.</summary>
    private static bool Replaces( IEnumerable<HeuristicProposal> proposals, string text ) => proposals.Any( proposal => proposal.Before.Contains( text, StringComparison.Ordinal ) );

    private static bool Holds( string text, params string[] parts ) => parts.All( part => text.Contains( part, StringComparison.Ordinal ) );

    /// <summary>The source with exactly the given proposals written into it, computed apart from <see cref="OcrHeuristics.Apply"/>.</summary>
    private static string Spliced( string source, IEnumerable<HeuristicProposal> proposals ) => proposals
        .OrderByDescending( proposal => proposal.Offset )
        .Aggregate( source, ( text, proposal ) => text[ .. proposal.Offset ] + proposal.After + text[ proposal.End .. ] );

    /// <summary>The document after accepting every proposal, which must differ from its source only inside their ranges.</summary>
    private static string AcceptAll( string body, ImmutableArray<HeuristicProposal> proposals )
    {
        var source = NoteSource( body );
        var accepted = OcrHeuristics.Apply( new( "book.xhtml", source ), proposals );
        Check( accepted == Spliced( source, proposals ), "Accepting the proposals changed text outside their ranges" );
        return accepted;
    }

    /// <summary>Every ID, link and EPUB semantic of a document in document order, which accepting proposals must keep.</summary>
    private static string[] Markers( string source ) =>
    [
        .. XDocument.Parse( source )
            .Descendants()
            .SelectMany( element => element.Attributes() )
            .Where( attribute => attribute.Name.LocalName is "id" or "href" or "type" )
            .Select( attribute => attribute.Name.LocalName + "=" + attribute.Value )
    ];
}
