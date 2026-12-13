using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// Ordered HTML transform rules (#456): typed structural operations, the dry run over element source ranges, link
// protection, the replay of accepted changes, the rules file and the explicit apply through the editing session.
internal sealed partial class CoreSuite
{
    private async Task HtmlTransformChecks()
    {
        // Issue #456 (supported structural operations; no arbitrary scripts/remote load): the one-line operation text reads
        // back to the same typed operation, and an operation that would add script, an event handler, embedded content, a
        // namespace declaration or a remote reference is refused.
        await Test( "Element operation text round-trips rename, wrap, unwrap, remove and attribute edits and refuses scripts, handlers and remote references",
            () =>
            {
                ( string Text, HtmlElementOperation Operation )[] read =
                [
                    ( "h2", new( HtmlElementOperationKind.Rename, "h2" ) ),
                    ( "rename to h3", new( HtmlElementOperationKind.Rename, "h3" ) ),
                    ( "wrap in blockquote", new( HtmlElementOperationKind.Wrap, "blockquote" ) ),
                    ( "unwrap", new( HtmlElementOperationKind.Unwrap ) ),
                    ( "remove", new( HtmlElementOperationKind.Remove ) ),
                    ( "set class=\"note big\"", new( HtmlElementOperationKind.SetAttribute, "class", "note big" ) ),
                    ( "set epub:type=footnote", new( HtmlElementOperationKind.SetAttribute, "epub:type", "footnote" ) ),
                    ( "set href=../text/a.xhtml#n1", new( HtmlElementOperationKind.SetAttribute, "href", "../text/a.xhtml#n1" ) ),
                    ( "unset lang", new( HtmlElementOperationKind.RemoveAttribute, "lang" ) )
                ];
                foreach ( var ( text, operation ) in read )
                {
                    Check( HtmlElementOperations.Parse( text ) == operation && HtmlElementOperations.Parse( HtmlElementOperations.Format( operation ) ) == operation, "An operation did not round-trip: " + text );
                }

                string[] refused =
                [
                    "script", "rename to iframe", "wrap in object", "wrap in style", "H2", "h:div", "set onclick=run()", "set ONLOAD=x", "set style=color:red", "set xmlns:x=urn:x", "set xmlns=urn:x",
                    "set href=https://example.com/a", "set src=//example.com/a.png", "set href=javascript:alert(1)", "set srcdoc=x", "set class", "unset onclick", "wrap", "remove all", ""
                ];
                foreach ( var text in refused )
                {
                    Check( HtmlElementOperations.Parse( text ) is null, "An unsafe or unreadable operation was accepted: " + text );
                }

                return Task.CompletedTask;
            } );

        // Issue #456 (ordered selectors/XPath; structural operations; source integrity; preserve IDs, namespaces, EPUB
        // markers): CSS selectors and XPath expressions choose elements of the body, each operation rewrites only the tags
        // it changes, and every other character of the source, including attribute quoting, spacing, comments and
        // entities, stays as written.
        await Test( "HTML rules rename, wrap, unwrap, remove and edit attributes of selected elements and leave every other source character as written",
            () =>
            {
                const string body = "<div class='old'  id=\"d\">\n  <p class=\"lead\" epub:type='bridgehead'>One &amp; <b>two</b></p>\n  <!-- note -->\n  <span lang=\"sr\">tri</span><br/>\n  <font size='2'>four</font>\n</div>\n<p>Five</p>";
                var preview = HtmlPreview( body,
                    HtmlRule( "p.lead", "h2" ),
                    HtmlRule( "//h:span[@lang]", "unwrap" ),
                    HtmlRule( "font", "remove" ),
                    HtmlRule( "div.old", "set class=box" ),
                    HtmlRule( "div#d", "unset id" ),
                    HtmlRule( "body > p", "wrap in blockquote" ),
                    HtmlRule( "br", "set class=\"a&b\"" ),
                    HtmlRule( "p.lead", "set title=Lead" ) );
                Check( preview.Findings.Length == 8 && preview.Findings.All( finding => !finding.Blocked ) && preview.RuleSummaries.All( summary => summary is { Elements: 1, Changes: 1 } ),
                    "Not every rule selected and changed its one element: " + string.Join( " ", preview.RuleSummaries.Select( summary => summary.Elements + "/" + summary.Changes ) ) );
                Check( preview.Findings[ 0 ] is { Element: "p.lead", Before: "<p class=\"lead\" epub:type='bridgehead'>", After: "<h2 class=\"lead\" epub:type='bridgehead'>", Operation: HtmlElementOperationKind.Rename }
                       && preview.Findings[ 1 ] is { Element: "span", After: "" } && preview.Findings[ 7 ] is { Before: "<h2 class=\"lead\" epub:type='bridgehead'>", After: "<h2 class=\"lead\" epub:type='bridgehead' title=\"Lead\">" }
                       && preview.Findings[ 7 ].DependsOn.SequenceEqual( [ 1 ] ) && preview.Findings[ 4 ].DependsOn.SequenceEqual( [ 4 ] ),
                    "A finding did not show the tag before and after, or the change it builds on" );

                var after = preview.AcceptAll().Single().After;
                Check( BodyOf( after ) == "\n<div class='box'>\n  <h2 class=\"lead\" epub:type='bridgehead' title=\"Lead\">One &amp; <b>two</b></h2>\n  <!-- note -->\n  tri<br class=\"a&amp;b\"/>\n  \n</div>\n<blockquote><p>Five</p></blockquote>\n",
                    "The accepted changes wrote other source than expected: " + BodyOf( after ) );
                _ = XDocument.Parse( after );
                Check( preview.Resources.Single().Before == HtmlChapter( body ), "The preview changed the source it was given" );

                // Head elements and the body itself are never changed, and an operation that changes nothing is no change.
                var outside = HtmlPreview( "<p class='a'>One</p>", HtmlRule( "title", "remove" ), HtmlRule( "body", "unwrap" ), HtmlRule( "p", "p" ), HtmlRule( "p", "set class=a" ), HtmlRule( "p", "unset id" ) );
                Check( outside.Findings.IsEmpty && outside.AcceptAll().IsEmpty, "An element outside the body, or an operation that changes nothing, was listed" );
                return Task.CompletedTask;
            } );

        // Issue #456 (test nested content; explicit selection; accept/reject): nested selected elements are each changed, a
        // removed element takes the changes inside it along, an accepted subset writes exactly those changes, and a
        // change cannot be written without the earlier change of the same element it builds on.
        await Test( "Nested elements are changed independently, a removal takes the changes inside it along, and a subset writes only its changes",
            async () =>
            {
                const string body = "<div><div><span>a</span></div><span>b</span></div>";
                HtmlTransformRule[] rules = [ HtmlRule( "div", "section" ), HtmlRule( "span", "em" ), HtmlRule( "div > div", "remove" ), HtmlRule( "span", "set class=x" ) ];
                var preview = HtmlPreview( body, rules );
                Check( preview.Findings.Select( finding => ( finding.Element, finding.Operation ) ).SequenceEqual( [ ( "div", HtmlElementOperationKind.Rename ),
                    ( "div", HtmlElementOperationKind.Rename ),
                    ( "span", HtmlElementOperationKind.Rename ),
                    ( "span", HtmlElementOperationKind.Rename ),
                    ( "div", HtmlElementOperationKind.Remove ),
                    ( "span", HtmlElementOperationKind.SetAttribute ) ] ),
                    "The changes were not listed in rule order, with no change inside an element an earlier rule removed: " + string.Join( " ", preview.Findings.Select( finding => finding.Element + ":" + finding.Operation ) ) );
                Check( WrittenBody( preview ) == "<section><em class=\"x\">b</em></section>" && WrittenBody( preview, 1, 3 ) == "<section><div><em>a</em></div><span>b</span></section>",
                    "All changes together, or a subset, wrote other source: " + WrittenBody( preview ) + " | " + WrittenBody( preview, 1, 3 ) );
                Check( await TransformRefusal( () => Task.FromResult( preview.Accept( [ 5 ] ) ) ) == ErrorText.Format( ErrorText.HtmlRuleChangeNeedsEarlierChange, 5, 2 )
                       && await TransformRefusal( () => Task.FromResult( preview.Accept( [ 6 ] ) ) ) == ErrorText.Format( ErrorText.HtmlRuleChangeNeedsEarlierChange, 6, 4 ),
                    "A change was written without the earlier change of its element" );

                var selection = HtmlTransformSelection.All( preview ).Reject( 2 );
                Check( selection.Accepted.SequenceEqual( [ 1, 3, 4, 6 ] ) && selection.Accept( 5 ).Accepted.Count == 6 && selection.Found( rules[ 1 ].Id ) == ( 2, 2 )
                       && selection.Compare( 4 ) is { Before: "<span>", After: "<em class=\"x\">", Accepted: true } && selection.Reject( 4 ).Compare( 6 ) is { After: "<span>", Accepted: false },
                    "A selection did not take linked changes along or did not compare a change at its tag" );

                var again = HtmlPreview( body, rules );
                Check( preview.Findings.Select( finding => finding.ToString() ).SequenceEqual( again.Findings.Select( finding => finding.ToString() ) ), "Two dry runs of the same input differed" );
            } );

        // Issue #456 (preserve IDs, links; test broken links): a change that would take away an id a link points to, in the
        // same or in another document, is listed as one that cannot be accepted and is never written; renaming keeps the
        // id, and a change that builds on a blocked change cannot be accepted either.
        await Test( "A change that would break a link in any document is listed as blocked and refused, while renaming a link target keeps it",
            async () =>
            {
                TransformSource[] documents =
                [
                    new( "text/a.xhtml", HtmlChapter( "<h2 id='t'>Title</h2><div id='box'><p id='inner'>x</p></div><p id='free'>y</p><a href='#t'>up</a>" ) ),
                    new( "text/b.xhtml", HtmlChapter( "<a href='a.xhtml#inner'>there</a><a href='https://example.com/#free'>out</a>" ) )
                ];
                var preview = HtmlTransformPipeline.Preview( new( [ HtmlRule( "h2", "h1" ), HtmlRule( "div#box", "remove" ), HtmlRule( "#free", "unwrap" ), HtmlRule( "h2", "unset id" ), HtmlRule( "h2", "set class=c" ) ] ),
                    documents );
                Check( preview.Findings.Select( finding => ( finding.BrokenTarget, finding.LinkedFrom ) ).SequenceEqual( [ ( null, null ), ( "inner", "text/b.xhtml" ), ( null, null ), ( "t", "text/a.xhtml" ), ( null, null ) ] ),
                    "The changes that would break a link were not named with their target and linking document" );
                Check( preview.Acceptable.SequenceEqual( [ 1, 3 ] ) && HtmlTransformSelection.All( preview ).Accept( 2 ).Accept( 5 ).Accepted.SequenceEqual( [ 1, 3 ] ),
                    "A blocked change, or a change that builds on one, could be accepted" );
                Check( await TransformRefusal( () => Task.FromResult( preview.Accept( [ 2 ] ) ) ) == ErrorText.Format( ErrorText.HtmlRuleChangeBreaksLink, 2, "inner", "text/b.xhtml" ),
                    "A change that breaks a link was written" );
                var written = preview.AcceptAll().Single();
                Check( written.Path == "text/a.xhtml" && BodyOf( written.After ).Trim() == "<h1 id='t'>Title</h1><div id='box'><p id='inner'>x</p></div>y<a href='#t'>up</a>", "The acceptable changes wrote other source: " + BodyOf( written.After ) );
            } );

        // Issue #586 ("Extend [link protection] to EPUB nav and NCX, including IDs inside removed subtrees ...; Test
        // nested and cross-document links"), follow-up to #456: an id that a nested entry of the EPUB navigation document,
        // an NCX navigation point or page target, or a document outside an automation stage's scope points to is
        // protected like the target of a link in a content document; the NCX is never changed.
        await Test( "An id that the navigation document, the NCX or a document outside the scope points to cannot be taken away, also inside a removed subtree",
            async () =>
            {
                const string ncx = "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/' version='2005-1'><navMap><navPoint id='n1' playOrder='1'><navLabel><text>One</text></navLabel><content src='text/a.xhtml#deep'/>"
                                   + "<navPoint id='n2' playOrder='2'><navLabel><text>Two</text></navLabel><content src='text/a.xhtml#sp%20ace'/></navPoint></navPoint></navMap>"
                                   + "<pageList><pageTarget id='p1' type='normal'><navLabel><text>1</text></navLabel><content src='text/b.xhtml#page1'/></pageTarget></pageList></ncx>";
                var chapter = new TransformSource( "text/a.xhtml", HtmlChapter( "<section id='outer'><div><p id='deep'>x</p></div></section><p id='sp ace'>y</p><p id='navonly'>z</p><p id='free'>w</p>" ) );
                var pages = new TransformSource( "text/b.xhtml", HtmlChapter( "<span id='page1'/><p id='other'>v</p>" ) );
                var nav = new TransformSource( "nav.xhtml", HtmlChapter( "<nav xmlns:epub='http://www.idpf.org/2007/ops' epub:type='toc'><ol><li><a href='text/a.xhtml'>A</a><ol><li><a href='text/a.xhtml#navonly'>Nested</a></li></ol></li></ol></nav>" ) );
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "section#outer", "remove" ), HtmlRule( "p", "unset id" ), HtmlRule( "span", "unwrap" ) ] );
                TransformSource[] references = [ new( "toc.ncx", ncx ) ];
                var preview = HtmlTransformPipeline.Preview( rules, [ chapter, pages, nav ], references );
                Check( preview.Findings.Where( finding => finding.Blocked ).Select( finding => ( finding.Path, finding.BrokenTarget, finding.LinkedFrom ) ).Order().SequenceEqual(
                    [ ( "text/a.xhtml", "deep", "toc.ncx" ), ( "text/a.xhtml", "navonly", "nav.xhtml" ), ( "text/a.xhtml", "sp ace", "toc.ncx" ), ( "text/b.xhtml", "page1", "toc.ncx" ) ] ),
                    "The ids the navigation document and the NCX point to were not protected: " + string.Join( "; ", preview.Findings.Select( finding => ( finding.Path, finding.BrokenTarget, finding.LinkedFrom ) ) ) );
                var written = preview.AcceptAll();
                Check( written.Select( change => change.Path ).SequenceEqual( [ "text/a.xhtml", "text/b.xhtml" ] )
                       && BodyOf( written[ 0 ].After ).Trim() == "<section id='outer'><div><p id='deep'>x</p></div></section><p id='sp ace'>y</p><p id='navonly'>z</p><p>w</p>"
                       && BodyOf( written[ 1 ].After ).Trim() == "<span id='page1'/><p>v</p>",
                    "The acceptable changes did not keep every navigation target: " + string.Join( " | ", written.Select( change => BodyOf( change.After ) ) ) );

                // Without the NCX the same rules may take those ids away, so the protection is the reference's and not a general refusal.
                Check( HtmlTransformPipeline.Preview( rules, [ chapter, pages, nav ] ).Findings.Where( finding => finding.Blocked ).Select( finding => finding.BrokenTarget ).SequenceEqual( [ "navonly" ] ),
                    "An id only the NCX points to was protected without the NCX" );

                // A stage scoped to one document still honours a link from a document outside its scope and the book's NCX.
                TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<p id='t'>x</p><p id='n'>y</p><p id='f'>z</p>" ) ), new( "b.xhtml", HtmlChapter( "<a href='a.xhtml#t'>there</a>" ) ) ];
                var stage = AutomationStage.Of( "Ids", new HtmlTransformRuleSet( [ HtmlRule( "p", "unset id" ) ] ) ) with
                {
                    Scope = [ "a.xhtml" ]
                };
                var resources = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( "toc.ncx",
                    [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='n1'><content src='a.xhtml#n'/></navPoint></navMap></ncx>"u8 ] );
                var staged = AutomationPipeline.Preview( new( [ stage ] ), book, resources );
                Check( staged.Files is [ { Path: "a.xhtml" } file ] && BodyOf( file.After ).Trim() == "<p id='t'>x</p><p id='n'>y</p><p>z</p>", "A scoped stage took away an id that a document outside its scope or the NCX points to" );

                // The session reads the NCX of the Revision itself and leaves it byte-identical.
                var revision = await SpineBook( "navigation.epub", [ ( "a.xhtml", HtmlChapter( "<p id='t'>x</p><p id='f'>z</p>" ) ) ],
                    ( "nav.xhtml", HtmlChapter( "<nav xmlns:epub='http://www.idpf.org/2007/ops' epub:type='toc'><ol><li><a href='a.xhtml'>A</a></li></ol></nav>" ), "nav" ) );
                ImmutableArray<byte> toc = [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='n1'><content src='a.xhtml#t'/></navPoint></navMap></ncx>"u8 ];
                revision.Resources[ "toc.ncx" ] = toc;
                var session = new EditingSession( new ReviewProject
                {
                    After = revision
                } );
                var own = await session.PreviewHtmlTransformsAsync( new( [ HtmlRule( "p", "unset id" ) ] ) );
                Check( own.Findings.Select( finding => ( finding.BrokenTarget, finding.LinkedFrom ) ).SequenceEqual( [ ( "t", "toc.ncx" ), ( null, null ) ] ), "The session did not protect the target of its Revision's NCX" );
                await session.ApplyHtmlTransformsAsync( own );
                Check( BodyOf( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Trim() == "<p id='t'>x</p><p>z</p>" && session.Project.After.Resources[ "toc.ncx" ].SequenceEqual( toc ),
                    "Applying the session preview took away the NCX target or changed the NCX" );
            } );

        // #586 and #456. Protect a nested target linked by any XLink prefix, a query-only link into
        // this chapter and a valid link after a broken path. A remote link and a foreign href cannot
        // protect an unrelated id. Scoped automation must read the same links outside its edit scope.
        await Test( "HTML transforms keep local targets after a broken path and resolve XLink aliases and query fragments",
            () =>
            {
                const string path = "text/a.xhtml";
                const string retained = "<section><p id='nested'>A</p></section><p id='later'>B</p><p id='self'>C</p>";
                const string local = "<a href='?mode=reading#self'>Self</a>";
                var chapter = new TransformSource( path, HtmlChapter( retained + "<p id='free'>D</p>" + local ) );
                var diagram = new TransformSource( "diagram.xhtml", HtmlChapter(
                    "<svg xmlns='http://www.w3.org/2000/svg' xmlns:jump='http://www.w3.org/1999/xlink'><a jump:href='text/a.xhtml#n%65sted'>A</a></svg>" ) );
                var links = new TransformSource( "links.xhtml", HtmlChapter(
                    "<a href='../missing#bad'>Broken</a><a href='text/a.xhtml#later'>B</a><a href='https://example.org/#free'>Remote</a><span xmlns:j='urn:other' j:href='text/a.xhtml#free'/>" ) );
                TransformSource[] sources = [ chapter, diagram, links ];
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "section", "remove" ), HtmlRule( "p", "unset id" ) ] );
                var preview = HtmlTransformPipeline.Preview( rules, sources );
                var blocked = preview.Findings.Where( finding => finding.Blocked ).Select( finding => ( finding.BrokenTarget, finding.LinkedFrom ) ).ToArray();
                Check( blocked.Contains( ( "nested", diagram.Path ) ) && blocked.Contains( ( "later", links.Path ) ) && blocked.Contains( ( "self", path ) ) );
                var expected = HtmlChapter( retained + "<p>D</p>" + local );
                Check( preview.AcceptAll() is [ { Path: path } edited ] && edited.After == expected );

                var stage = AutomationStage.Of( "Protect links", rules ) with
                {
                    Scope = [ path ]
                };
                var plan = AutomationPipeline.Preview( new( [ stage ] ), sources, ImmutableDictionary<string, ImmutableArray<byte>>.Empty );
                Check( plan.Refusal is null && plan.Files is [ { Path: path } file ] && file.After == expected );
                return Task.CompletedTask;
            } );

        // Issue #586: resolve the EPUB 2 package's NCX by its manifest entry and decode its original encoding.
        // Selecting an automation stage must keep the same read-only navigation input when replaying the stage.
        await Test( "HTML transforms honor a UTF-16 NCX at the path declared by the EPUB manifest",
            async () =>
            {
                const string ncxPath = "navigation.xml";
                const string package = """
                    <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
                      <metadata/>
                      <manifest>
                        <item id="chapter" href="a.xhtml" media-type="application/xhtml+xml"/>
                        <item id="contents" href="navigation.xml" media-type="application/x-dtbncx+xml"/>
                      </manifest>
                      <spine toc="contents"><itemref idref="chapter"/></spine>
                    </package>
                    """;
                const string ncx = """
                    <?xml version="1.0" encoding="UTF-16"?>
                    <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"><navMap><navPoint id="n1"><content src="a.xhtml#odeljak"/></navPoint></navMap></ncx>
                    """;
                var book = await EpubBook( "epub2.epub",
                    "package.opf",
                    new Dictionary<string, string>
                    {
                        [ "package.opf" ] = package,
                        [ "a.xhtml" ] = HtmlChapter( "<p id='odeljak'>Odeljak</p><p id='other'>Other</p>" ),
                        [ ncxPath ] = ncx.Replace( "UTF-16", "UTF-8", StringComparison.Ordinal )
                    } );
                ImmutableArray<byte> bytes = [ .. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes( ncx ) ];
                book.Resources[ ncxPath ] = bytes;
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );

                var rules = new HtmlTransformRuleSet( [ HtmlRule( "p", "unset id" ) ] );
                var preview = await session.PreviewHtmlTransformsAsync( rules );
                Check( preview.Findings.Any( finding => finding is { BrokenTarget: "odeljak", LinkedFrom: ncxPath } ),
                    "The declared UTF-16 NCX did not protect its destination" );
                var plan = await session.PreviewAutomationAsync( new( [ AutomationStage.Of( "Remove unused ids", rules ) ] ) );
                Check( plan.Files is [ { } chapter ] && BodyOf( chapter.After ).Trim() == "<p id='odeljak'>Odeljak</p><p>Other</p>",
                    "Automation did not honor the declared NCX" );
                await session.ApplyAutomationAsync( plan, [ 1 ] );
                Check( BodyOf( session.Project.After!.GetDocumentSource( "a.xhtml" ) ).Trim() == "<p id='odeljak'>Odeljak</p><p>Other</p>" &&
                       session.Project.After.Resources[ ncxPath ].SequenceEqual( bytes ),
                    "Applying the selected stage removed the target or rewrote the NCX" );

                // Issue #586: a broken navigation resource cannot safely supply the protected IDs.
                var staged = session.Project.After!;
                staged.Resources[ ncxPath ] = [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap>"u8 ];
                var unchanged = staged.GetDocumentSource( "a.xhtml" );
                var expected = ErrorText.Format( ErrorText.HtmlTransformNavigationCannotBeRead, ncxPath );
                var directRefusal = await TransformRefusal( () => session.PreviewHtmlTransformsAsync( rules ) );
                var refusedPlan = await session.PreviewAutomationAsync( new( [ AutomationStage.Of( "Remove unused ids", rules ) ] ) );
                Check( directRefusal == expected && refusedPlan.Refusal == expected && refusedPlan.Files.IsEmpty &&
                       staged.GetDocumentSource( "a.xhtml" ) == unchanged,
                    "An unreadable NCX did not block the direct transform and automation plan" );
            } );

        // Issue #586 (protect the navigation document's structure): broad rules can change a chapter list while the
        // manifest-designated TOC remains a link source only, including during automation and selected-stage replay.
        await Test( "HTML rules preserve the manifest navigation document without skipping chapter lists",
            async () =>
            {
                const string navigationPath = "front/contents.xhtml";
                var nav = HtmlChapter( "<nav xmlns:epub='http://www.idpf.org/2007/ops' epub:type='toc'><ol><li><a href='../a.xhtml'>Chapter</a><ol><li><a href='../a.xhtml#target'>Section</a></li></ol></li></ol></nav>" );
                var revision = await SpineBook( "navigation.epub",
                    [ ( "a.xhtml", HtmlChapter( "<ol><li>Chapter list</li></ol><p id='target'>Section</p><p id='free'>Other</p>" ) ) ],
                    ( navigationPath, nav, "nav" ) );
                var session = new EditingSession( new ReviewProject
                {
                    After = revision
                } );
                var removeLists = HtmlRule( "ol", "remove" );
                var rules = new HtmlTransformRuleSet( [ removeLists, HtmlRule( "p", "unset id" ) ] );
                var preview = await session.PreviewHtmlTransformsAsync( rules );
                Check( preview.Findings.All( finding => finding.Path == "a.xhtml" ) &&
                       preview.Findings.Any( finding => finding is { BrokenTarget: "target", LinkedFrom: navigationPath } ),
                    "The navigation document was edited or its nested link did not protect its target" );
                var files = preview.AcceptAll();
                Check( files is [ { Path: "a.xhtml" } chapter ] && BodyOf( chapter.After ).Trim() == "<p id='target'>Section</p><p>Other</p>",
                    "Broad HTML rules skipped a chapter list or removed the nested link target" );

                var stage = AutomationStage.Of( "Remove lists and ids", rules );
                var automation = await session.PreviewAutomationAsync( new( [ stage ] ) );
                var expectedFile = files.Single();
                // Issue #586: each preview creates its own stage arrays. Compare the edits and document text by value.
                Check( automation.Refusal is null && automation.Files is [ var actual ] &&
                       ( actual.Path, actual.Before, actual.After ) == ( expectedFile.Path, expectedFile.Before, expectedFile.After ) &&
                       actual.Stages.Length == expectedFile.Stages.Length && actual.Stages.Zip( expectedFile.Stages ).All( pair =>
                           pair.First.Before == pair.Second.Before && pair.First.After == pair.Second.After &&
                           pair.First.Changes.SequenceEqual( pair.Second.Changes ) && pair.First.Unchanged.SequenceEqual( pair.Second.Unchanged ) ),
                    "The automation HTML stage did not preserve navigation: " + automation.Refusal );
                await session.ApplyAutomationAsync( automation, [ 1 ] );
                Check( session.Project.After!.GetDocumentSource( navigationPath ) == nav && session.Project.After.GetDocumentSource( "a.xhtml" ) == files[ 0 ].After,
                    "Applying the selected stage changed the navigation document or failed to edit the chapter" );

                var scopedRule = removeLists with
                {
                    Scope = TransformScope.Listed( [ navigationPath ] )
                };
                var expected = ErrorText.Format( ErrorText.HtmlTransformNavigationDocumentReadOnly, navigationPath );
                var refusedRule = await TransformRefusal( () => session.PreviewHtmlTransformsAsync( new( [ scopedRule ] ) ) );
                Check( refusedRule == expected, "An HTML rule that explicitly scoped itself to navigation was not refused" );
                var scopedStage = stage with
                {
                    Scope = [ navigationPath ]
                };
                var refusedStage = await session.PreviewAutomationAsync( new( [ scopedStage ] ) );
                Check( refusedStage.Stages is [ { Refusal: { } reason } ] && reason == expected,
                    "An HTML stage that explicitly scoped itself to navigation was not refused" );
            } );

        // Issue #586 (validate stale changes): a TOC edit or a newly added NCX can start pointing to an id that the
        // old preview was free to remove. Applying either kind of preview must leave the chapter intact.
        await Test( "HTML transforms refuse to apply after the navigation references change",
            async () =>
            {
                const string navPath = "contents.xhtml";
                var nav = HtmlChapter( "<nav xmlns:epub='http://www.idpf.org/2007/ops' epub:type='toc'><ol><li><a href='a.xhtml'>Chapter</a></li></ol></nav>" );
                var chapter = HtmlChapter( "<p id='first'>First</p><p id='second'>Second</p>" );
                var revision = await SpineBook( "stale-navigation.epub", [ ( "a.xhtml", chapter ) ], ( navPath, nav, "nav" ) );
                var session = new EditingSession( new ReviewProject
                {
                    After = revision
                } );
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "p", "unset id" ) ] );
                var html = await session.PreviewHtmlTransformsAsync( rules );
                Check( html.AcceptAll().Length == 1, "The initial HTML preview had no chapter edits" );
                var editedNav = nav.Replace( "a.xhtml", "a.xhtml#first", StringComparison.Ordinal );
                await revision.ReplaceDocumentSourceAsync( navPath, editedNav );
                var staleHtml = await TransformRefusal( () => session.ApplyHtmlTransformsAsync( html ) );
                Check( staleHtml == ErrorText.SourceTransformationChanged && session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter,
                    "The old HTML preview applied after the navigation document added a link" );

                var automation = await session.PreviewAutomationAsync( new( [ AutomationStage.Of( "Strip ids", rules ) ] ) );
                Check( automation.Files is [ { Path: "a.xhtml" } edited ] && BodyOf( edited.After ).Trim() == "<p id='first'>First</p><p>Second</p>",
                    "The fresh automation preview did not honor the updated navigation link" );
                revision.Resources[ "toc.ncx" ] =
                    [ .. "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/'><navMap><navPoint id='n1'><content src='a.xhtml#second'/></navPoint></navMap></ncx>"u8 ];
                var staleAutomation = await TransformRefusal( () => session.ApplyAutomationAsync( automation, [ 1 ] ) );
                Check( staleAutomation == ErrorText.SourceTransformationChanged && session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter &&
                       session.Project.After.GetDocumentSource( navPath ) == editedNav,
                    "The old automation preview applied after an NCX added a link" );
            } );

        // #586 extends the #456 session guard from 2563687b. An out-of-scope chapter can add a link
        // after preview. Only the accepted changes that remove its target make the preview unsafe.
        await Test( "HTML and scoped automation recheck incoming links at apply and keep unrelated chapter edits",
            async () =>
            {
                const string path = "a.xhtml";
                const string other = "b.xhtml";
                var chapter = HtmlChapter( "<p id='keep'>First</p><p id='free'>Second</p>" );
                var revision = await SpineBook( "incoming.epub", [ ( path, chapter ), ( other, HtmlChapter( "<p>Initial</p>" ) ) ] );
                var session = RevisionSession( revision );
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "p", "unset id" ) ] );
                var html = await session.PreviewHtmlTransformsAsync( rules );
                var stage = AutomationStage.Of( "Strip ids", rules ) with
                {
                    Scope = [ path ]
                };
                var automation = await session.PreviewAutomationAsync( new( [ stage ] ) );
                var linked = HtmlChapter( "<svg xmlns='http://www.w3.org/2000/svg' xmlns:jump='http://www.w3.org/1999/xlink'><a jump:href='a.xhtml#k%65ep'>New</a></svg>" );
                await revision.ReplaceDocumentSourceAsync( other, linked );
                var before = revision.Resources.Snapshot();

                var direct = await TransformRefusal( () => session.ApplyHtmlTransformsAsync( html ) );
                var scoped = await TransformRefusal( () => session.ApplyAutomationAsync( automation, [ 1 ] ) );
                Check( direct == ErrorText.SourceTransformationChanged && scoped == direct );
                Check( session.HistoryCount == 0 && SameResources( before, session.Project.After!.Resources.Snapshot() ) );

                var applied = await session.ApplyHtmlTransformsAsync( html, [ 2 ] );
                Check( applied is [ { Path: path } edited ] && edited.After == HtmlChapter( "<p id='keep'>First</p><p>Second</p>" ) );
                Check( session.Project.After!.GetDocumentSource( other ) == linked && session.HistoryCount == 1 );
                await session.UndoAsync( CancellationToken.None );
                Check( SameResources( before, session.Project.After!.Resources.Snapshot() ) );

                var unrelated = HtmlChapter( "<p>Updated text</p>" );
                await session.Project.After!.ReplaceDocumentSourceAsync( other, unrelated );
                var stripped = await session.ApplyAutomationAsync( automation, [ 1 ] );
                Check( stripped is [ { Path: path } file ] && file.After == HtmlChapter( "<p>First</p><p>Second</p>" ) );
                Check( session.Project.After!.GetDocumentSource( other ) == unrelated );
            } );

        // Issue #456 (test invalid selectors; validate output; no arbitrary scripts): a rule that cannot run is named with its
        // reason and refuses the whole dry run, a malformed document is refused with its path, and accepted changes that
        // would leave a document not well-formed are refused instead of written.
        await Test( "Invalid selectors, XPath expressions, operations and documents are diagnosed, and a result that is not well-formed is refused",
            async () =>
            {
                var good = HtmlRule( "p", "h2" );
                var blank = good with
                {
                    Id = "blank",
                    Selector = ""
                };
                var broken = good with
                {
                    Id = "broken",
                    Selector = "p["
                };
                var path = good with
                {
                    Id = "path",
                    Selector = "//h:p["
                };
                var function = good with
                {
                    Id = "function",
                    Selector = "//h:p[document('x')]"
                };
                var idle = good with
                {
                    Id = "idle",
                    Operation = null
                };
                var script = good with
                {
                    Id = "script",
                    Operation = new( HtmlElementOperationKind.Wrap, "script" )
                };
                var problems = new HtmlTransformRuleSet( [ good, blank, broken, path, function, idle, script ] ).Validate();
                Check( problems.Select( problem => problem.RuleId ).SequenceEqual( [ "blank", "broken", "path", "function", "idle", "script" ] )
                       && problems[ 4 ].Message == ErrorText.Format( ErrorText.HtmlRuleOperationNotValid, good.Name ) && problems[ 5 ].Message == problems[ 4 ].Message
                       && problems[ 0 ].Message == ErrorText.Format( ErrorText.CssRuleNeedsSelector, good.Name ) && problems.Skip( 1 ).Take( 3 ).All( problem => problem.Message.StartsWith( ErrorText.Format( ErrorText.CssRuleSelectorNotValid, good.Name, "" ), StringComparison.Ordinal ) ),
                    "The rules that cannot run were not each named with their reason: " + string.Join( " | ", problems.Select( problem => problem.RuleId + ": " + problem.Message ) ) );

                TransformSource[] documents = [ new( CssChapter, HtmlChapter( "<p>One</p>" ) ) ];
                Check( await TransformRefusal( () => Task.FromResult( HtmlTransformPipeline.Preview( new( [ good, broken ] ), documents ) ) ) == problems[ 1 ].Message
                       && HtmlTransformPipeline.Preview( new( [ good, broken with
                       {
                           Enabled = false
                       } ] ), documents ).Findings.Length == 1,
                    "A malformed enabled rule ran, or a disabled one stopped the dry run" );
                var malformed = Refusal( () => HtmlTransformPipeline.Preview( new( [ good ] ), [ new( CssChapter, HtmlChapter( "<p>One" ) ) ] ) );
                Check( malformed.StartsWith( CssChapter, StringComparison.Ordinal ), "A malformed document was read or was not named: " + malformed );

                // The prefix epub is declared on the chapter's root; the prefix other is not, so writing it would not be well-formed.
                var undeclared = HtmlPreview( "<p>One</p>", HtmlRule( "p", "set other:kind=x" ) );
                Check( ( await TransformRefusal( () => Task.FromResult( undeclared.AcceptAll() ) ) ).StartsWith( ErrorText.Format( ErrorText.HtmlRuleResultNotWellFormed, CssChapter, "" ), StringComparison.Ordinal ),
                    "A result that is not well-formed was written" );
                Check( HtmlPreview( "<p>One</p>", HtmlRule( "p", "set epub:type=note" ) ).AcceptAll().Single().After.Contains( "<p epub:type=\"note\">One</p>", StringComparison.Ordinal ), "A declared prefix was refused" );
            } );

        // Issue #456 (versioned import/export): an HTML rules file holds every field of every rule in order in the versioned
        // transform rules format, reads back to an equal set, and is never read as rules of another kind (#454, #455).
        await Test( "HTML rules files round-trip every rule in a stable versioned text and are never read as rules of another kind",
            () =>
            {
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "//h:div[@class='x']", "wrap in section" ), HtmlRule( "p.note", "set class=\"a b\"" ) with
                {
                    Enabled = false,
                    Name = "Напомене",
                    Scope = TransformScope.Listed( [ "b.xhtml", CssChapter ] )
                } ] );
                var text = HtmlTransformRuleFile.Serialize( rules );
                var read = HtmlTransformRuleFile.Parse( text );
                Check( read.Equals( rules ) && HtmlTransformRuleFile.Serialize( read ) == text && text.Contains( "\"operation\": \"setAttribute\"", StringComparison.Ordinal )
                       && text.Contains( "\"version\": " + TransformRuleFile.CurrentVersion, StringComparison.Ordinal ),
                    "An HTML rules file did not round-trip exactly" );

                Check( Refusal( () => TransformRuleFile.Parse( text ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRuleKind, HtmlTransformRuleFile.RuleKind )
                       && Refusal( () => CssTransformRuleFile.Parse( text ) ) == ErrorText.Format( ErrorText.UnsupportedTransformRuleKind, HtmlTransformRuleFile.RuleKind )
                       && RefusesForeignRuleFiles( text, Read ),
                    "A rules file was read as rules of another kind, or a newer file was read" );
                Check( Read( text.Replace( "\"target\": \"section\"", "\"target\": \"script\"", StringComparison.Ordinal ) ) == ErrorText.TheTransformRulesFileCannotBeRead
                       && Refusal( () => HtmlTransformRuleFile.Serialize( new( [ HtmlTransformRule.Create( "Idle", "p", null ) ] ) ) ) == ErrorText.Format( ErrorText.HtmlRuleOperationNotValid, "Idle" ),
                    "A file with an unsafe operation or a rule without an operation was accepted" );
                return Task.CompletedTask;

                string Read( string file ) => Refusal( () => HtmlTransformRuleFile.Parse( file ) );
            } );

        // Issue #456 (cancel/stale guards; explicit Automation Undo; preserve original): the session dry run reads the
        // Revision with its drafts and changes nothing; the explicit apply writes the accepted changes as one undoable
        // step and leaves the Original byte-identical; a stale or foreign preview and a cancelled run write nothing.
        await Test( "A session HTML preview changes nothing, applying it is one undoable step that keeps the Original, and stale or cancelled work writes nothing",
            async () =>
            {
                var rules = new HtmlTransformRuleSet( [ HtmlRule( "p", "h3" ) ] );
                var session = await TransformSession();
                var ( original, revision ) = BookSnapshots( session );
                var version = session.ChangeVersion;
                var preview = await session.PreviewHtmlTransformsAsync( rules );
                Check( preview.Findings.Select( finding => finding.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && SameBooks( session, original, revision ) && session.ChangeVersion == version && !session.CanUndo,
                    "The session preview did not read both chapters, or changed a resource or the history" );

                var foreign = await ( await TransformSession() ).PreviewHtmlTransformsAsync( rules );
                Check( await TransformRefusal( () => session.ApplyHtmlTransformsAsync( foreign ) ) == ErrorText.SourceTransformationChanged && !session.CanUndo, "Another session's preview was applied" );
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                Check( await TransformCanceled( () => session.PreviewHtmlTransformsAsync( rules, cancellation.Token ) ) && await TransformCanceled( () => session.ApplyHtmlTransformsAsync( preview, null, cancellation.Token ) )
                    && SameBooks( session, original, revision ),
                    "A cancelled preview or apply ran to its end or wrote something" );

                var files = await session.ApplyHtmlTransformsAsync( preview, [ 2 ], CancellationToken.None );
                Check( files.Single().Path == "b.xhtml" && RevisionHolds( session, "b.xhtml", "<h3>Beta -- two</h3>" ) && RevisionHolds( session, "a.xhtml", "<p>Alpha -- one</p>" )
                       && OriginalKeptAfter( session, original, 1 ),
                    "The accepted change was not written as one step, or the Original changed" );
                await CheckStaleThenUndone( session, () => session.ApplyHtmlTransformsAsync( preview, ct: CancellationToken.None ), revision );
            } );
    }

    /// <summary>
    /// Shared by the HTML transform (#456) and element move (#601) session tests: applying the same plan again is refused as stale
    /// with the one written step kept, and one Undo restores every Revision byte.
    /// </summary>
    private static async Task CheckStaleThenUndone( EditingSession session, Func<Task> applyAgain, IReadOnlyDictionary<string, ImmutableArray<byte>> revision )
    {
        Check( await TransformRefusal( applyAgain ) == ErrorText.SourceTransformationChanged && session.HistoryCount == 1, "A stale plan was applied again" );
        await session.UndoAsync( CancellationToken.None );
        Check( SameResources( revision, session.Project.After!.Resources.Snapshot() ), "Undo did not restore every Revision byte" );
    }

    private static string HtmlChapter( string body ) =>
        $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>t</title></head><body>\n{body}\n</body></html>";

    /// <summary>An enabled rule named after its selector whose operation is read from its one-line text.</summary>
    private static HtmlTransformRule HtmlRule( string selector, string operation ) => HtmlTransformRule.Create( selector, selector, HtmlElementOperations.Parse( operation ) );

    /// <summary>The dry run of rules over one chapter.</summary>
    private static HtmlTransformPreview HtmlPreview( string body, params HtmlTransformRule[] rules ) => HtmlTransformPipeline.Preview( new( rules ), [ new( CssChapter, HtmlChapter( body ) ) ] );
}
