using Xunit;

namespace Vipl.BookProof.DocumentModel.Tests;

public sealed partial class DocumentSuite
{

    // Issue #109 (EPUB-02): selecting a heading or ID navigates to its actual location; this protects duplicate
    // headings, inline IDs and containers without inventing hidden blocks.
    [ Fact( DisplayName = "Design anchors resolve exact duplicate headings, inline IDs and containers without inventing hidden blocks" ) ]
    public void DesignAnchors()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Anchors</title></head><body><section id='chapter'><h1 id='duplicate'>Title</h1><p>Inline <span id='inline'>anchor</span>.</p><h2 id='duplicate'>Title</h2><div hidden='hidden'><p id='hidden'>Hidden</p></div></section></body></html>";
        using var model = new DesignDocument( source );
        Assert.Equal( 2, model.BlockAtAnchor( "duplicate", source.IndexOf( "<h2", StringComparison.Ordinal ) ) );
        Assert.True( model.BlockAtAnchor( "inline", null ) == 1 && model.BlockAtAnchor( "chapter", null ) == 0 );
        Assert.True( model.BlockAtAnchor( "hidden", null ) is null && model.BlockAtAnchor( "missing", null ) is null );
    }

    // #414 ("Exact fragment navigation even when two headings are visible in the same screen") and #436 ("missing anchors"). Protects where a reader arrives: an entry without
    // an anchor means the beginning of its chapter, an anchor between two paragraphs the text after it, and a missing one no block at all, so that the view can say so.
    [ Fact( DisplayName = "A reader finds a place in the block that holds it or in the text after its anchor, and a missing element in no block" ) ]
    public void BlockToRead()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Reading</title></head><body><h1>Title</h1><p>First.</p><a id='between'></a><p>Second <span id='inside'>place</span>.</p><hr id='end'/></body></html>";
        using var model = new DesignDocument( source );
        Assert.Equal( 0, model.BlockToRead( Place ) );
        Assert.Equal( 2, Named( "inside" ) );
        Assert.Equal( 2, Named( "between" ) );
        Assert.Equal( 2, Named( "end" ) );
        Assert.Null( Named( "missing" ) );
        Assert.Equal( 1, At( "First" ) );
        Assert.Equal( 2, At( "<a id='between'" ) );
        Assert.Equal( 1, model.BlockToRead( Place with
        {
            BlockIndex = 1
        } ) );
        Assert.Equal( 2, model.BlockToRead( Place with
        {
            BlockIndex = 7,
            ElementId = "inside"
        } ) );

        using var pictures = new DesignDocument( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Plate</title></head><body><img src='plate.png' alt=''/></body></html>" );
        Assert.Null( pictures.BlockToRead( Place ) );
        return;

        int? Named( string id ) => model.BlockToRead( Place with
        {
            ElementId = id
        } );

        int? At( string text ) => model.BlockToRead( Place with
        {
            SourceOffset = source.IndexOf( text, StringComparison.Ordinal )
        } );
    }

    private static DocumentLocation Place { get; } = new( BookSide.Revision, "text.xhtml" );

    // Issue #686 ("inline Design/Code markers"; review of cb7ac93e7, findings 6 and 7): Design draws a module's label at a source
    // offset. Protects the two questions it asks the document: a place that lies in no block, such as the start of a section's
    // content, stands before the block that follows it (and after the last block before none), and offsets are trusted only in a
    // document read from the very text they were measured in.
    [ Fact( DisplayName = "A place between blocks stands before the block that follows it, and a document knows the source it was read from" ) ]
    public void BlockFollowingSourcePlace()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Places</title></head><body><section id='s'>\n<h1>Title</h1><p>First.</p></section>\n<p>Last.</p>\n</body></html>";
        using var model = new DesignDocument( source );
        var content = source.IndexOf( "<section id='s'>", StringComparison.Ordinal ) + "<section id='s'>".Length;
        Assert.Null( model.LocationAtSource( BookSide.Revision, "text.xhtml", content ).BlockIndex );
        Assert.Equal( 0, model.BlockStartingFrom( content ) );
        Assert.Equal( 0, model.BlockStartingFrom( 0 ) );
        Assert.Equal( 1, model.BlockStartingFrom( source.IndexOf( "Title", StringComparison.Ordinal ) ) );
        Assert.Equal( 2, model.BlockStartingFrom( source.IndexOf( "</section>", StringComparison.Ordinal ) ) );
        Assert.Null( model.BlockStartingFrom( source.IndexOf( "Last.", StringComparison.Ordinal ) ) );

        Assert.True( model.ReadFrom( source ) && model.ReadFrom( new string( source.AsSpan() ) ), "The document did not know its own source" );
        Assert.False( model.ReadFrom( source.Replace( "First", "Erste", StringComparison.Ordinal ) ), "A document vouched for offsets in another text" );
    }

    // Issue #112 (MODE-05): a location holds the source, resource, element and text offset and the selection
    // direction; this protects those parts instead of lines or pixels.
    [ Fact( DisplayName = "Document locations retain semantic offsets, source positions and directional selection" ) ]
    public void DocumentLocationMapping()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Positions</title></head><body><p id='p'>A &amp; <em>😀 Ж</em> tail.</p><p>Second.</p></body></html>";
        using var model = new DesignDocument( source );
        var offset = source.IndexOf( "Ж", StringComparison.Ordinal ) + 1;
        var active = model.LocationAtSource( BookSide.Original, "text.xhtml", offset );
        Assert.True( active is { Side: BookSide.Original, Path: "text.xhtml", ElementId: "p", BlockIndex: 0 }
            && active.SourceOffset == offset
            && active.TextOffset == "A & 😀 Ж".Length );
        var anchor = model.LocationAtSource( BookSide.Original, "text.xhtml", source.IndexOf( "tail", StringComparison.Ordinal ) + 4 );
        Assert.True( new DocumentSelection( anchor, active ).Direction == SelectionDirection.Backward
            && new DocumentSelection( active, anchor ).Direction == SelectionDirection.Forward );
        Assert.Equal( SelectionDirection.None, new DocumentSelection( active, active ).Direction );
        var second = model.LocationAtSource( BookSide.Revision, "text.xhtml", source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
        Assert.True( second is { BlockIndex: 1, ElementId: null, TextOffset: 3 } );
        Assert.True( model.LocationAtSource( BookSide.Original, "text.xhtml", 0 ) is { SourceOffset: 0, BlockIndex: null } );
    }

    // Issue #113 (MODE-06): changing views keeps the selection and reading location; this protects semantic
    // locations that resolve back to entity-aware source boundaries, including in original HTML.
    [ Fact( DisplayName = "Semantic locations resolve back to entity-aware source boundaries including original HTML" ) ]
    public void SemanticLocations()
    {
        const string source = "<html><head><title>Positions</title></head><body><p id='p'>A &amp; <em data-x='a>b'>😀 Ж</em> tail.<br>End.</p></body></html>";
        using var model = new DesignDocument( source );
        foreach ( var textOffset in new[] { 0, 4, 6, 8 }

        )
        {
            var location = new DocumentLocation( BookSide.Original, "original.html", "p", textOffset )
            {
                BlockIndex = 0
            };
            var resolved = model.SourceOffsetAtLocation( location );
            Assert.True( resolved is not null && model.LocationAtSource( BookSide.Original, "original.html", resolved.Value ).TextOffset == textOffset );
        }

        var raw = source.IndexOf( "a>b", StringComparison.Ordinal ) + 1;
        var exact = model.LocationAtSource( BookSide.Original, "original.html", raw );
        Assert.True( model.SourceOffsetAtLocation( exact ) == raw
            && model.SourceOffsetAtLocation( new( BookSide.Original, "original.html", "missing" ) ) is null );
    }

    // Issue #120 (CODE-12): a source element selection maps to its Design element and DOM inspection; this protects
    // inline IDs and the exact enclosing tag ranges.
    [ Fact( DisplayName = "Source element inspection resolves inline IDs and exact enclosing tag ranges" ) ]
    public void ElementIdentity()
    {
        const string source = "<html><head><title>Elements</title></head><body><p id='p'>A <span id='inline' style='color:blue'>word <em>inside</em></span> tail.</p></body></html>";
        using var model = new DesignDocument( source );
        Assert.Equal( "inline", model.ElementAtSourceOffset( source.IndexOf( "word", StringComparison.Ordinal ) )?.Id );
        Assert.Equal( "em", model.ElementAtSourceOffset( source.IndexOf( "inside", StringComparison.Ordinal ) )?.LocalName );
        Assert.True( model.ElementAtSourceOffset( source.IndexOf( "tail", StringComparison.Ordinal ) )?.Id == "p" && model.ElementAtSourceOffset( - 1 ) is null );
    }

    // Issue #120 (CODE-12): element selection links source and Design; this protects duplicate block IDs, which use
    // an explicit structural location instead of a guessed ID.
    [ Fact( DisplayName = "Duplicate block IDs use an explicit structural location and never guess an ambiguous ID" ) ]
    public void DuplicateBlocks()
    {
        const string source = "<html><head><title>Duplicates</title></head><body><p id='same'>First</p><p id='same'>Second</p></body></html>";
        using var model = new DesignDocument( source );
        Assert.True( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 )
        {
            BlockIndex = 1
        } ) == source.IndexOf( "Second", StringComparison.Ordinal ) + 3 );
        Assert.True( model.SourceOffsetAtLocation( new( BookSide.Revision, "text.xhtml", "same", 3 ) ) is null );
    }
}
