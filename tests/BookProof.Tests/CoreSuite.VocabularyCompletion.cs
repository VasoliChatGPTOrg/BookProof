namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task VocabularyCompletionChecks() => await Test( "Completion offers package, NCX, SVG and MathML names with the prefixes in scope, manifest IDs from the draft, local resources and epub:type terms",
        async () =>
        {
            await Task.CompletedTask.ConfigureAwait( false );
            var catalog = new SourceCompletionCatalog( Elements: [ "p", "span", "svg" ],
                Attributes: [ "class", "id" ],
                Classes: [],
                Paths: [ "OEBPS/content.opf", "OEBPS/toc.ncx", "OEBPS/Text/chapter.xhtml", "OEBPS/Images/cover.png" ],
                Targets: [ new( "OEBPS/Text/chapter.xhtml", "start" ) ],
                Styles: [] );

            const string opf = "OEBPS/content.opf";
            const string package = "<package xmlns=\"http://www.idpf.org/2007/opf\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" version=\"3.0\">";
            const string manifest = package + "<manifest><item id=\"chapter\" href=\"Text/chapter.xhtml\"/><item id='ncx' href=\"toc.ncx\"/>";

            // Elements follow the package structure; Dublin Core is offered under the prefix that is in scope, or not at all.
            Check( Offered( "<|", opf )!.SequenceEqual( [ "package" ] ), "An empty package document does not offer its root element" );
            Check( Offered( package + "<|", opf )!.SequenceEqual( [ "collection", "guide", "manifest", "metadata", "spine" ] ), "The package children are wrong" );
            Check( Offered( package + "<metadata><dc:t|", opf )!.SequenceEqual( [ "dc:title", "dc:type" ] ), "Dublin Core elements are not offered under their prefix" );
            Check( Offered( "<package xmlns=\"http://www.idpf.org/2007/opf\"><metadata><|", opf )!.SequenceEqual( [ "link", "meta" ] ), "An undeclared namespace was offered" );
            Check( Offered( "<opf:package xmlns:opf=\"http://www.idpf.org/2007/opf\"><|", opf )!.Contains( "opf:manifest" ), "A prefixed package does not prefix its children" );
            Check( Offered( package + "<metadata></|", opf )!.SequenceEqual( [ "metadata" ] ), "The open element is not offered for closing" );

            // Attributes belong to the element, without those already written; values are the format's or the book's.
            var item = Offered( manifest + "<item id=\"x\" |", opf )!;
            Check( item.Contains( "href" ) && item.Contains( "media-type" ) && item.Contains( "properties" ) && !item.Contains( "id" ) && !item.Contains( "idref" ),
                "The item attributes are wrong: " + string.Join( " ", item ) );
            Check( Offered( "<package |", opf )!.Contains( "unique-identifier" ), "A root without its namespace yet has no attributes" );
            Check( Offered( manifest + "<item media-type=\"image/|", opf )!.SequenceEqual( [ "image/gif", "image/jpeg", "image/png", "image/svg+xml", "image/webp" ] ), "Media types are not offered" );
            Check( Offered( manifest + "<item properties=\"nav co|", opf )!.SequenceEqual( [ "cover-image" ] ), "A token list does not complete its last token" );
            Check( Offered( manifest + "<item href=\"|", opf )!.SequenceEqual( [ "Images/cover.png", "Text/chapter.xhtml", "toc.ncx" ] ), "Resources are not offered relative to the package, without the package itself" );
            Check( Offered( manifest + "</manifest><spine toc=\"|\"><itemref idref=\"\"/>", opf )!.SequenceEqual( [ "chapter", "ncx" ] ), "The manifest IDs of the draft are not offered for the spine" );
            Check( Offered( manifest + "</manifest><spine><itemref idref=\"ch|\"/>", opf )!.SequenceEqual( [ "chapter" ] ) && Offered( manifest + "</manifest><spine><itemref linear='|'/>", opf )!.SequenceEqual( [ "no", "yes" ] ), "The itemref values are wrong" );
            Check( Offered( manifest + "<item unknown=\"|", opf ) is null && Offered( manifest + "<item id=\"a\" h|ref=\"x\"", opf )!.SequenceEqual( [ "href" ] ), "An unknown attribute offered values, or a name is not completed over its word" );

            // The NCX links its content to documents and their fragment targets.
            const string ncx = "<ncx xmlns=\"http://www.daisy.org/z3986/2005/ncx/\" version=\"2005-1\"><navMap><navPoint id=\"n1\">";
            Check( Offered( ncx + "<|", "OEBPS/toc.ncx" )!.SequenceEqual( [ "content", "navLabel", "navPoint" ] ), "The navPoint children are wrong" );
            Check( Offered( ncx + "<content src=\"Text/|", "OEBPS/toc.ncx" )!.SequenceEqual( [ "Text/chapter.xhtml", "Text/chapter.xhtml#start" ] ), "NCX content does not offer documents and their targets" );

            // SVG and MathML inside XHTML use their own vocabulary; XHTML around them keeps the profile's.
            const string page = "<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\"><body>";
            const string chapter = "OEBPS/Text/chapter.xhtml";
            const string svg = page + "<svg xmlns=\"http://www.w3.org/2000/svg\">";
            const string math = page + "<m:math xmlns:m=\"http://www.w3.org/1998/Math/MathML\"";
            Check( Offered( svg + "<re|", chapter )!.SequenceEqual( [ "rect" ] ), "SVG elements are not offered inside XHTML" );
            Check( Offered( svg + "<rect fill-rule=\"|", chapter )!.SequenceEqual( [ "evenodd", "nonzero" ] ), "SVG attribute values are not offered" );
            Check( Offered( svg + "<image href=\"../Im|", chapter )!.SequenceEqual( [ "../Images/cover.png" ] ), "An SVG image does not offer local resources" );
            Check( Offered( math + "><m:mf|", chapter )!.SequenceEqual( [ "m:mfrac" ] ), "MathML elements are not offered under their prefix" );
            Check( Offered( math + " dis|", chapter )!.SequenceEqual( [ "display", "displaystyle" ] ), "MathML attributes are not offered" );
            Check( Offered( page + "<p><s|", chapter ) is { } inline && inline.Contains( "span" ) && !inline.Contains( "stop" ), "XHTML completion changed" );
            Check( Offered( page + "<section epub:type=\"chapter foot|", chapter )!.SequenceEqual( [ "footnote", "footnotes" ] ), "epub:type terms are not offered as a token list" );
            Check( Offered( page + "<section type=\"|", chapter ) is null && Offered( page + "<x:y xmlns:x=\"urn:unknown\"><|", chapter ) is null, "An unknown vocabulary or attribute offered suggestions" );

            // Malformed and partial sources stay silent instead of guessing.
            Check( Offered( package + "<manifest></spine><|", opf ) is null && Offered( package + "<!-- <|", opf ) is null, "Malformed XML or a comment offered suggestions" );
            return;

            string[]? Offered( string source, string path )
            {
                var mark = source.IndexOf( '|' );
                return SourceCompletion.Suggest( catalog, source.Replace( "|", "" ), path, mark )?.Entries.Select( entry => entry.Text ).ToArray();
            }
        } ).ConfigureAwait( false );
}
