using System.Xml.Linq;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Notes.Tests;

// #753 ("Edit ... two references to one note. Remove one reference. Verify navigation, surviving backlinks, valid XHTML and undo").
// The second return link uses its target alone. Its caption must stay independent of the explicitly marked first backlink.
public sealed partial class NotesSuite
{
    private const string SharedBacklinks =
        "<p>One<a id='r1' epub:type='noteref' href='#note'>[1]</a> two<a id='r2' epub:type='noteref' href='#note'>[2]</a>.</p>" +
        "<aside id='note' epub:type='footnote'><p id='body-text'>Shared text</p>" +
        "<a id='back1' epub:type='backlink' href='#r1'>Return A</a><a id='back2' href='#r2'>Return B</a></aside>";

    [ Fact( DisplayName = "Editing the second reference to a shared note offers and changes only its own backlink label" ) ]
    public async Task EditsSecondBacklinkIndependently()
    {
        var ( session, buffer, before, caret ) = await OpenSharedNote( "[2]" );
        var target = SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, caret, caret, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { Label: "[2]", Backlink: "Return B", Text: "Shared text", References: 2 } );
        await session.EditFootnoteAsync( buffer, caret, caret, new( "[II]", "Revised text", "Return II" ), ct: TestContext.Current.CancellationToken );
        var edited = CheckFirstReference( buffer.Draft, "Revised text" );
        Assert.Equal( "[II]", ListElement( edited, "r2" ).Value );
        Assert.Equal( "#note", ListElement( edited, "r2" ).Attribute( "href" )?.Value );
        Assert.Equal( "Return II", ListElement( edited, "back2" ).Value );
        Assert.Equal( "#r2", ListElement( edited, "back2" ).Attribute( "href" )?.Value );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( before, buffer.Draft );
    }

    [ Fact( DisplayName = "Removing from a plain return link deletes its own reference and keeps the other round trip intact" ) ]
    public async Task RemovesSecondReferenceFromPlainBacklink()
    {
        var ( session, buffer, before, caret ) = await OpenSharedNote( "Return B" );
        var preview = SourceFootnotes.DescribeRemoval( FootnoteCatalog.Capture( session ), buffer.Path, caret, caret, ct: TestContext.Current.CancellationToken );
        Assert.True( preview is { Label: "[2]", RemainingReferences: 1, RemovesBody: false } );
        await session.RemoveFootnoteAsync( buffer, caret, caret, ct: TestContext.Current.CancellationToken );
        var edited = CheckFirstReference( buffer.Draft, "Shared text" );
        Assert.Equal( [ "r1", "back1" ], edited.Descendants().Where( element => element.Name.LocalName == "a" ).Select( element => element.Attribute( "id" )?.Value ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( before, buffer.Draft );
    }

    private static async Task<( EditingSession Session, SourceBuffer Buffer, string Before, int Caret )> OpenSharedNote( string marker )
    {
        var session = await NoteSession( SharedBacklinks );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        return ( session, buffer, buffer.Draft, buffer.Draft.IndexOf( marker, StringComparison.Ordinal ) + 1 );
    }

    private static XDocument CheckFirstReference( string draft, string expectedBody )
    {
        var document = XDocument.Parse( draft );
        Assert.Equal( expectedBody, ListElement( document, "body-text" ).Value );
        Assert.Equal( "[1]", ListElement( document, "r1" ).Value );
        Assert.Equal( "#note", ListElement( document, "r1" ).Attribute( "href" )?.Value );
        Assert.Equal( "Return A", ListElement( document, "back1" ).Value );
        Assert.Equal( "#r1", ListElement( document, "back1" ).Attribute( "href" )?.Value );
        return document;
    }
}
