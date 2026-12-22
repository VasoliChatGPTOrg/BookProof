using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;

// The before and after of the output copy (#427, "before/after inspection", "exact source/changed output anchors", acceptance
// "before/after diff, source anchors"; approved V17 Print › Preparation: "Conversion changes", kinds Structure, Text and Style):
// what the preparation steps of a profile did to the blocks of the book, each found in the book and in the printed copy.
public sealed partial class CoreSuite
{
    // Issue #427 ("before/after inspection" of the punctuation, transliteration and scene break steps of #690): a block whose words
    // changed is one Text change with its wording in the book and in the print, although no letter of it stayed the same. A block
    // that stayed as it was is not listed, and a profile without preparation steps lists nothing. The book keeps its bytes.
    [ Fact( DisplayName = "The changes of a print pair each reworded block of the book with the wording that was printed and leave out what stayed the same" ) ]
    public async Task ListsRewordedBlocks()
    {
        var book = await PrintBodyBook( "", "", $"<h1>Глава</h1>\n{PreparedChapter}", "sr" );
        var before = ResourceBytes( book );
        await AssertChanges( book,
            [ ( "punctuation", "plain-punctuation" ), ( "transliterate", "serbian-cyrillic-latin" ), ( "heuristics", true ), ( "sceneReplacement", "KRAJ" ) ],
            "Text: Глава => Glava",
            "Text: „Ноћ је била тамна…“ => \"Noć je bila tamna...\"",
            "Text: * * * => KRAJ" );
        await AssertChanges( book, [] );
        Assert.True( PrintLeftBook( book, before ), "Listing the changes changed the book" );
    }

    // Issue #427 ("before/after inspection" of the heuristics, #452): the paragraphs that a join made one stand together before it,
    // also over a word the line end cut, and each of the repeated blank paragraphs that were left out has nothing after it. The
    // paragraphs around them are not listed, so a reader sees each repair once.
    [ Fact( DisplayName = "The changes of a print show joined paragraphs beside the paragraph they became and a paragraph that was left out beside nothing" ) ]
    public async Task ListsJoinedBlocks()
    {
        const string first = "Prvi red dugog pasusa teče do kraja strane i nastavlja se";
        const string second = "u drugom redu, gde se rečenica lomi i staje usred završet-";
        const string third = "ka, pa se tek u trećem redu pasus završava kako i treba.";
        const string others = "<p>Do samog završetka knjige svaki pasus stoji u svom redu ovako.</p>\n<p>Naredni pasus je iste dužine kao i svi ostali redovi ove glave.</p>\n<p>Još jedan pasus iste dužine, da se zna koliko je red dugačak.</p>";
        var book = await PrintBodyBook( "", "", $"<p>{first}</p>\n<p>{second}</p>\n<p>{third}</p>\n<p>&#160;</p>\n<p></p>\n{others}" );
        await AssertChanges( book,
            [ ( "heuristics", true ) ],
            $"Structure: <p>{first} | <p>{second} | <p>{third} => <p>{first} {second[ .. ^ 1 ]}{third}",
            "Structure: <p>\u00A0 => ",
            "Structure: <p> => " );
    }

    // Issue #427 ("before/after inspection" of the ordered rules of #444 and the structure marks of #690): an element that was
    // renamed or lost its image is a Structure change, and one that only got a class or a style a Style change; both name the start
    // tags that differ. A rule that renames an element and one that rewords it make one change of the block, not two.
    [ Fact( DisplayName = "The changes of a print name the start tags that a rule, a chapter mark or a removed image changed" ) ]
    public async Task ListsChangedTags()
    {
        var book = await PrintBodyBook( "", "", "<p><img src='cover.png' alt=''/></p>\n<h1 class='title'>One</h1>\n<div class='target'>Starting phrase</div>\n<p>Next <i>one</i>.</p>" );
        var profile = PrintProfiles.WithRules( PrintProfileStating( ( "sourceCss", true ), ( "chapterXpath", "//h:h1" ), ( "chapterMark", "page-break" ), ( "removeFirstImage", true ) ),
            [ new( PrintRuleKind.Html, true, "div.target", "blockquote" ), new( PrintRuleKind.Text, true, "Starting", "Final" ), new( PrintRuleKind.Css, true, "i", "font-weight: bold" ) ] );
        await AssertChanges( book,
            profile,
            "Structure: <img src=\"cover.png\" alt=\"\"> => ",
            $"Style: <h1 class=\"title\">One => <h1 class=\"title {PrintOutputStructure.PageBreakClass}\">One",
            "Structure: <div class=\"target\">Starting phrase => <blockquote class=\"target\">Final phrase",
            "Style: <i>Next one. => <i style=\"font-weight: bold\">Next one." );
    }

    // Issue #427 ("exact source/changed output anchors"): the block of the book is named by the offset of its start tag in the text of
    // its document, also with the line ends of Windows, and the changed block leads to the page its text is printed on. A block that
    // was left out leads to the page of the block behind it.
    [ Fact( DisplayName = "Each change of a print leads to its block in the book's source and to the page where its text is printed" ) ]
    public async Task ChangesLeadToTheirPlaces()
    {
        var filler = string.Concat( Enumerable.Range( 1, 60 ).Select( number => $"<p>Red {number}</p>\r\n" ) );
        var book = await PrintBodyBook( "p { margin: 0 }", "", $"{filler}<p>„Navod“ posle prvih redova.</p>\r\n{filler}<p>&#160;</p>\r\n<p></p>\r\n<p>Posle praznog.</p>" );
        var source = Book.Decode( book.Resources[ PrintStyleChapter ] );
        var print = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ),
            PrintProfileStating( ( "paper", "A6" ), ( "sourceCss", true ), ( "punctuation", "plain-punctuation" ), ( "heuristics", true ) ),
            TestContext.Current.CancellationToken );
        Assert.Equal( [ "<p>„Navod“", "<p>&#160;</p>", "<p></p>" ],
            print.PreparationChanges.Select( change => source[ change.Before.Single().SourceOffset .. ] ),
            ( stated, found ) => found.StartsWith( stated, StringComparison.Ordinal ) );
        var pages = PdfPageSource.Open( [ .. print.PagesPdf ] );
        var ( quoted, last ) = ( PageOf( "\"Navod\"" ), PageOf( "Posle praznog." ) );
        Assert.True( quoted > 0 && last > quoted, "The changes do not stand on different pages" );
        Assert.Equal( [ quoted, last, last ], print.PreparationChanges.Select( change => print.PageFor( change.Place ) ) );
        return;

        int? PageOf( string text ) => Enumerable.Range( 0, print.PageCount ).First( page => pages.GetText( page ).Text.Contains( text, StringComparison.Ordinal ) );
    }

    // Issue #427 ("encoding at import", #451, with a "before/after inspection"): a document whose bytes do not decode as it declares is
    // missing from the print without the profile's encoding, so with it the whole document is what the print adds.
    [ Fact( DisplayName = "A document that only the profile's encoding can read is one change that adds the document to the print" ) ]
    public async Task ListsReadDocument()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var book = await PrintBodyBook( "", "", "<p>Čačak.</p><p>Šabac.</p>", "sr" );
        book.Resources[ PrintStyleChapter ] = [ .. Encoding.GetEncoding( 1250 ).GetBytes( Book.Decode( book.Resources[ PrintStyleChapter ] ) ) ];
        await AssertChanges( book, [ ( PrintInputEncoding.SettingKey, "windows-1250" ) ], "Structure:  => Čačak. Šabac." );
    }

    private static Task AssertChanges( Book book, ( string Key, object Value )[] settings, params string[] expected ) => AssertChanges( book, PrintProfileStating( settings ), expected );

    /// <summary>Compares the changes of a print, one line each: the kind, then the blocks before and after with the start tags that differ.</summary>
    private static async Task AssertChanges( Book book, PrintProfile profile, params string[] expected )
    {
        var output = await PrintOnA6( book, profile );
        Assert.Equal( expected, output.PreparationChanges.Select( change => $"{change.Kind}: {Side( change.Before )} => {Side( change.After )}" ) );
        return;

        static string Side( ImmutableArray<PrintPreparedBlock> blocks ) => string.Join( " | ", blocks.Select( block => block.Markup + block.Text ) );
    }
}
