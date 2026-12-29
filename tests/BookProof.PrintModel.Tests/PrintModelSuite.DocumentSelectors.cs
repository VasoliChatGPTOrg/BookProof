using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>
/// Issue #450 ("preserve/override source CSS precisely"): a print joins the documents of a book in one flow, so what the book's
/// stylesheets ask of the root, the body and the IDs of one document, and which documents a stylesheet belongs to, has to be said
/// of the element the document becomes there. The rewriting changes no more than that.
/// </summary>
public sealed partial class PrintModelSuite
{
    private static readonly PrintDocumentNames FlowNames = new( "doc", "path", "styles", "ids" );

    // A stylesheet without a use is one of all documents; the others belong to some, and are used by most of them or not.
    public static TheoryData<string, string?, bool, string> BookStylesheets =>
    [
        ( "html.vrtl { color: red }", null, false, "doc:where([path]).vrtl { color: red }" ),
        ( "body.a p, p { color: red }", null, false, "doc:where([path]).a p, p { color: red }" ),
        ( "BODY > p{color:red}", null, false, "doc:where([path]) > p{color:red}" ),
        ( "html.a > body.b::before { content: 'x' }", null, false, "body doc:where([path]).a.b::before { content: 'x' }" ),
        ( ".vrtl body h1 + p {}", null, false, "doc:where([path]).vrtl h1 + p {}" ),
        ( ":root[lang=ja] p {}", null, false, "[path]:where([path])[lang=ja] p {}" ),
        ( "body:not(.a, .b) p {}", null, false, "doc:where([path]):not(.a, .b) p {}" ),
        ( "@media print { body.a { color: red } } @keyframes k { from { top: 0 } }", null, false, "@media print { doc:where([path]).a { color: red } } @keyframes k { from { top: 0 } }" ),
        ( "h1/* one */, body#c/* two */.a {}", null, false, "h1, doc:where([path])#c.a {}" ),
        ( "#moved p, :not(#moved) {}", null, false, ":is(#moved, [ids~=\"moved\"]) p, :not(:is(#moved, [ids~=\"moved\"])) {}" ),
        ( "body#\\6doved {}", null, false, "doc:where([path]):is(#\\6doved, [ids~=\"moved\"]) {}" ),
        ( "p.a::first-line {}", "3", false, "p:where([styles~=\"3\"], [styles~=\"3\"] *).a::first-line {}" ),
        ( ".a > .b {}", "3", false, ".a > :where([styles~=\"3\"], [styles~=\"3\"] *).b {}" ),
        ( "* {}", "3", true, "*:where([styles~=\"3\"], [styles~=\"3\"] *) {}" ),
        ( "body {}", "3", true, "doc:where(doc[styles~=\"3\"]) {}" ),
        ( "html body p {}", "3", true, "body doc:where(doc[styles~=\"3\"]) p {}" ),
        ( "body.a {}", "3", true, "doc:where([path][styles~=\"3\"]).a {}" ),
        ( "html, body {}", "3", true, "html, doc:where(doc[styles~=\"3\"]) {}" ),
        ( "html, body {}", "3", false, "doc:where(doc[styles~=\"3\"]), doc:where(doc[styles~=\"3\"]) {}" ),
        ( ":root {}", "3", false, "[styles~=\"3\"]:where(doc[styles~=\"3\"]) {}" ),
        ( "@page { margin: 0 } p {}", "3", true, "@page { margin: 0 } p:where([styles~=\"3\"], [styles~=\"3\"] *) {}" ),
        ( "@page { margin: 0 } p {}", "3", false, " p:where([styles~=\"3\"], [styles~=\"3\"] *) {}" )
    ];

    [ Theory( DisplayName = "A selector that asks something of a document's root, body or ID, or belongs to some documents, names the elements of those documents in the flow" ) ]
    [ MemberData( nameof( BookStylesheets ) ) ]
    public void SelectorsOfDocuments( string css, string? use, bool usedByMost, string expected ) =>
        Assert.Equal( expected, new PrintDocumentSelectors( FlowNames, [ "moved" ] ).Rewrite( css, use, usedByMost ) );

    // What a document and the flow match alike must reach the engine as the book states it, byte for byte.
    public static TheoryData<string> UnchangedStylesheets =>
    [
        "html, body { margin: 0 }",
        "html  body p,:root { margin: 0 } /* body.a */",
        ".body, .html-a > p { background: url('body#a.png') }",
        "a[href='body.a > #other'], div body.a {}",
        "@font-face { font-family: body } @page :first { margin: 0 } #other {"
    ];

    [ Theory( DisplayName = "A selector that matches in the flow what it matches in a document stays as written" ) ]
    [ MemberData( nameof( UnchangedStylesheets ) ) ]
    public void SelectorsOfEveryDocument( string css ) => Assert.Equal( css, new PrintDocumentSelectors( FlowNames, [ "moved" ] ).Rewrite( css, null, false ) );

    // Issue #450 (precedence of the profile): a setting declared for the body also overrides what a document's own root or body declares.
    [ Fact( DisplayName = "A rule of the profile for the body also names the documents, and any other rule stays" ) ]
    public void ProfileRulesOfDocuments() =>
        Assert.Equal( "body, p, doc[path] { widows: 1 } :where(body) { margin: 0 } p { orphans: 2 }",
            new PrintDocumentSelectors( FlowNames, [] ).WithDocumentsAsBody( "body, p { widows: 1 } :where(body) { margin: 0 } p { orphans: 2 }" ) );
}
