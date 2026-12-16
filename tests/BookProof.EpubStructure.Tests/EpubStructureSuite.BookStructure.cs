using System.Collections.Immutable;
using System.Text;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.EpubStructure.Tests;

// #650 and #667. Preserve the original CoreSuite.BookStructureChecks cases and assertions with their owner.
internal sealed partial class EpubStructureSuite
{
    private async Task BookStructureChecks()
    {
        // Issue #463 ("show linked but distinct TOC/spine/manifest/DOM nodes and stable IDs; synchronize selection, exact
        // navigation ..., resource references and invalid links"; "Test ... invalid refs"): every structure is listed in
        // its own order, a node names the file and anchor it leads to, nodes of different structures are linked by that
        // file, and each broken reference is stated on the node that holds it.
        await Test( "Book structure lists contents, spine and manifest as linked nodes with stable identifiers and states each broken reference on its node",
            async () =>
            {
                var files = new Dictionary<string, string>
                {
                    [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>"
                                        + "<item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/>"
                                        + "<item id='a' href='text/a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='text/b.xhtml' media-type='application/xhtml+xml'/>"
                                        + "<item id='gone' href='text/gone.xhtml' media-type='application/xhtml+xml'/><item id='css' href='book.css' media-type='text/css'/>"
                                        + "</manifest><spine><itemref idref='b'/><itemref idref='a'/><itemref idref='ghost'/><itemref idref='a'/><itemref idref='gone'/><itemref idref='css'/></spine></package>",
                    [ "nav.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc'><ol>"
                                      + "<li><a href='text/a.xhtml'>Alpha</a><ol><li><a href='text/a.xhtml#part'>Part</a></li><li><a href='text/a.xhtml#lost'>Lost</a></li></ol></li>"
                                      + "<li><a href='text/b.xhtml'>Beta</a></li><li><a href='text/none.xhtml'>None</a></li><li><a href='text/a.xhtml'>Alpha again</a></li></ol></nav></body></html>",
                    [ "text/a.xhtml" ] = Page( "<h1>Alpha</h1><h2 id='part'>Part</h2>" ),
                    [ "text/b.xhtml" ] = Page( "<h1>Beta</h1>" ),
                    [ "book.css" ] = "p { margin: 0; }",
                    [ "stray.css" ] = "p { color: red; }"
                };
                var book = await EpubBook( "structure.epub", "package.opf", files );
                var before = ResourceBytes( book );
                var structure = BookStructure.Read( book );

                Check( structure.Contents.Select( node => ( node.Label, node.Path, node.ElementId, node.Depth ) ).SequenceEqual(
                    [
                        ( "Alpha", "text/a.xhtml", null, 0 ),
                        ( "Part", "text/a.xhtml", "part", 1 ),
                        ( "Lost", "text/a.xhtml", "lost", 1 ),
                        ( "Beta", "text/b.xhtml", null, 0 ),
                        ( "None", "text/none.xhtml", null, 0 ),
                        ( "Alpha again", "text/a.xhtml", null, 0 )
                    ] ),
                    "The contents are not listed in their own order with file, anchor and depth: " + ListedNodes( structure.Contents ) );
                Check( structure.Contents.Select( node => node.Problem is not null ).SequenceEqual( [ false, false, true, false, true, false ] ),
                    "A contents entry to a missing anchor or file is not the one that states a problem: " + ListedNodes( structure.Contents ) );
                Check( structure.Spine.Select( node => ( node.Id, node.Path ) ).SequenceEqual(
                    [ ( "spine:b", "text/b.xhtml" ), ( "spine:a", "text/a.xhtml" ), ( "spine:ghost", null ), ( "spine:a#2", "text/a.xhtml" ), ( "spine:gone", "text/gone.xhtml" ), ( "spine:css", "book.css" ) ] )
                       && structure.Spine.Select( node => node.Problem is not null ).SequenceEqual( [ false, false, true, true, true, true ] ),
                    "The spine is not listed in reading order with an unknown, repeated, missing and non-document item marked: " + ListedNodes( structure.Spine ) );
                Check( structure.Spine[ 2 ].Problem == ErrorText.Format( ErrorText.StructureSpineItemNotInManifest, "ghost" ) && structure.Spine[ 3 ].Problem == ErrorText.Format( ErrorText.StructureSpineItemRepeated, "text/a.xhtml" )
                    && structure.Spine[ 4 ].Problem == ErrorText.Format( ErrorText.StructureFileMissing, "text/gone.xhtml" ) && structure.Spine[ 5 ].Problem == ErrorText.Format( ErrorText.StructureSpineItemNotADocument, "book.css" ),
                    "A spine problem does not say what is broken" );
                Check( structure.Manifest.Select( node => node.Id ).SequenceEqual( [ "manifest:nav", "manifest:a", "manifest:b", "manifest:gone", "manifest:css", "file:stray.css" ] )
                       && structure.Manifest.Where( node => node.Problem is not null ).Select( node => node.Id ).SequenceEqual( [ "manifest:gone", "file:stray.css" ] )
                       && structure.Manifest[ ^ 1 ].Problem == ErrorText.StructureFileNotInManifest,
                    "The manifest does not list its items, the missing file and the file it does not name: " + ListedNodes( structure.Manifest ) );
                Check( structure.Nodes.Select( node => node.Id ).Distinct().Count() == structure.Nodes.Count() && structure.Problems == 8, "Node identifiers repeat, or the problems are miscounted: " + structure.Problems );

                // The nodes of one file are linked across the structures and found for the active document.
                var alpha = structure.Find( StructureNodeKind.Spine, "text/a.xhtml" )!;
                Check( alpha.Id == "spine:a" && structure.Linked( alpha ).Select( node => node.Id ).SequenceEqual( [ "toc:text/a.xhtml", "toc:text/a.xhtml#part", "toc:text/a.xhtml#lost", "toc:text/a.xhtml#2", "manifest:a" ] )
                                             && structure.Linked( structure.Manifest[ ^ 1 ] ).IsEmpty && structure.Linked( structure.Spine[ 2 ] ).IsEmpty && structure.Find( StructureNodeKind.Contents, "text/b.xhtml" )?.Label == "Beta",
                    "The nodes of one file are not linked across the structures: " + ListedNodes( structure.Linked( alpha ) ) );

                // Identifiers hold when another item moves: the same nodes are found after the spine is reordered.
                var reordered = files.ToDictionary( file => file.Key, file => file.Key == "package.opf" ? file.Value.Replace( "<itemref idref='b'/><itemref idref='a'/>", "<itemref idref='a'/><itemref idref='b'/>" ) : file.Value );
                var moved = BookStructure.Read( await EpubBook( "structure.epub", "package.opf", reordered ) );
                Check( moved.Spine.Select( node => node.Id ).SequenceEqual( [ "spine:a", "spine:b", "spine:ghost", "spine:a#2", "spine:gone", "spine:css" ] )
                       && moved.Contents.Select( node => node.Id ).SequenceEqual( structure.Contents.Select( node => node.Id ) ) && moved.Manifest.Select( node => node.Id ).SequenceEqual( structure.Manifest.Select( node => node.Id ) ),
                    "A reordered spine changed the identifiers of the nodes: " + ListedNodes( moved.Spine ) );
                Check( SameResources( book, before ), "Reading the structure changed the book" );

                var plain = await Book.LoadBytesAsync( "plain.html", Encoding.UTF8.GetBytes( Page( "<p>Plain</p>" ) ) );
                Check( BookStructure.Read( plain ) is { Problems: 0 } none && !none.Nodes.Any(), "A book without a package has structure nodes" );
                return;

                string ListedNodes( ImmutableArray<StructureNode> nodes ) => string.Join( " | ",
                    nodes.Select( node => $"{node.Id} → {node.Path}{( node.ElementId is null ? "" : "#" + node.ElementId )}{( node.Problem is null ? "" : " !" )}" ) );
            } );
        return;

        static string Page( string body ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title></head><body>{body}</body></html>";
    }
}
