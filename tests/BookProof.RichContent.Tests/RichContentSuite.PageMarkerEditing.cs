using System.Xml.Linq;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.PageMarkerEditing cases and assertions with their owner.
public sealed partial class RichContentSuite
{
    // Issue #271: a new page marker proposes the next printed page label; this protects Arabic width, Roman case
    // and labels for which nothing is proposed.
    [ Fact( DisplayName = "The next printed page label follows the preceding marker: Arabic keeps its width, Roman its case, other labels propose nothing" ) ]
    public void NextPageLabel()
    {
        Assert.True( PageLabels.Next( "9" ) == "10"
            && PageLabels.Next( "009" ) == "010"
            && PageLabels.Next( "xiv" ) == "xv"
            && PageLabels.Next( "IX" ) == "X"
            && PageLabels.Next( "Plate" ) is null
            && PageLabels.Next( "iiii" ) is null
            && PageLabels.Next( "Xi" ) is null,
            "A next page label was wrong" );
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>P</title></head><body>";
        const string earlier = head + "<p><span epub:type='pagebreak' role='doc-pagebreak' id='p1' aria-label='xii'></span>Earlier.</p></body></html>";
        const string current = head + "<p>Start <span epub:type='pagebreak' role='doc-pagebreak' id='p2' aria-label='41'></span>then.</p></body></html>";
        var caret = current.IndexOf( "Start", StringComparison.Ordinal );
        var fromEarlier = PageLabels.Suggest( [ earlier ], current, caret, ct: TestContext.Current.CancellationToken );
        var fromCurrent = PageLabels.Suggest( [ earlier ], current, current.IndexOf( "then", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        var first = PageLabels.Suggest( [], head + "<p>None.</p></body></html>", 0, ct: TestContext.Current.CancellationToken );
        Assert.True( fromEarlier == new PageLabelSuggestion( "xii", "xiii" )
            && fromCurrent == new PageLabelSuggestion( "41", "42" )
            && first == new PageLabelSuggestion( null, "1" ),
            $"The preceding marker was not found in reading order: {fromEarlier} / {fromCurrent} / {first}" );
    }

    [ Fact( DisplayName = "Inserting a page marker inside a word leaves text tokens inline formatting and exact surrounding source unchanged" ) ]
    public async Task MarkerInsertion()
    {
        var session = await NoteSession( "<p id='paragraph'>Al<em id='word'>phač😀</em> end.</p>" );
        var book = session.Project.After!;
        var before = TextProjection.Build( book, new(), cancellationToken: TestContext.Current.CancellationToken );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var caret = source.IndexOf( "pha", StringComparison.Ordinal ) + 1;
        var target = SourcePageMarkers.Describe( source, caret, caret, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { Existing: false, Id: "bookproof-page-1" } );
        var result = await session.EditPageMarkerAsync( buffer, caret, caret, new( "xvii", target.Id ), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var marker = ListElement( xml, target.Id );
        Assert.True( marker.Value.Length == 0 && !marker.IsEmpty && marker.Attribute( "role" )?.Value == "doc-pagebreak" );
        Assert.True( marker.Attribute( XName.Get( "type", NoteNamespace ) )?.Value == "pagebreak" );
        Assert.True( ListElement( xml, "word" ).Value == "phač😀" );
        Assert.True( result.Text.StartsWith( source[ .. caret ], StringComparison.Ordinal )
            && result.Text.EndsWith( source[ caret .. ], StringComparison.Ordinal ) );
        var after = TextProjection.Build( session.Project.After!, new(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( after.Text == before.Text
            && after.Tokens.Select( token => token.Value ).SequenceEqual( before.Tokens.Select( token => token.Value ) ) );
        Assert.True( after.Pages.Single() is { Label: "xvii" }
            && after.Pages[ 0 ].Position == before.Text.IndexOf( "pha", StringComparison.Ordinal ) + 1 );
        Assert.True( SourcePageMarkers.Describe( result.Text, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken ) is { Existing: true, Label: "xvii", Id: "bookproof-page-1" } );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == source );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == result.Text );
    }

    [ Fact( DisplayName = "Editing page labels and IDs preserves marker children author attributes and reverse selections without changing body text" ) ]
    public void PageAttributes()
    {
        var source = NoteSource( "<p data-keep='q'>pre<span id='page-old' role='doc-pagebreak' title='17' class='author'><em id='child'>caption</em></span>fix</p>" );
        var start = source.IndexOf( "<span", StringComparison.Ordinal );
        var end = source.IndexOf( "</span>", StringComparison.Ordinal ) + "</span>".Length;
        var description = SourcePageMarkers.Describe( source, start, start, ct: TestContext.Current.CancellationToken );
        Assert.True( description is { Existing: true, Label: "17", Id: "page-old" } );
        var result = SourcePageMarkers.Apply( source, end, start, new( "18 & verso", "page-new" ), new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var marker = ListElement( xml, "page-new" );
        Assert.True( marker.Attribute( "aria-label" )?.Value == "18 & verso" && marker.Attribute( "title" )?.Value == "17" );
        Assert.True( marker.Attribute( "class" )?.Value == "author" && ListElement( xml, "child" ).Value == "caption" );
        Assert.True( xml.Root!.Value == XDocument.Parse( source ).Root!.Value && result.Anchor > result.Active );
        Assert.True( result.Text.StartsWith( source[ .. start ], StringComparison.Ordinal )
            && result.Text.EndsWith( source[ end .. ], StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Renaming a page ID atomically updates local XHTML and navigation XML links while preserving queries external links and unrelated resources" ) ]
    public async Task PageIdRename()
    {
        var session = await NoteSession( "<p><a href='#old-page'>Page</a>word<span id='old-page' role='doc-pagebreak' aria-label='1'></span>end</p>" );
        var book = session.Project.After!;
        await book.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p><a href='../book.xhtml?x=1&amp;y=2#old-page'>Go</a><a href='https://example.org/book.xhtml#old-page'>External</a></p>" ), ct: TestContext.Current.CancellationToken );
        book.Resources[ "navigation.xml" ] = [ .. "<nav><content src='book.xhtml#old-page'/><a xmlns:xlink='http://www.w3.org/1999/xlink' xlink:href='book.xhtml#old-page'/></nav>"u8 ];
        var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        var before = buffer.Draft;
        session.UpdateDraft( other, other.Draft + "<!-- previous draft -->" );
        var otherDraft = other.Draft;
        var caret = buffer.Draft.IndexOf( "<span", StringComparison.Ordinal );
        var result = await session.EditPageMarkerAsync( buffer, caret, caret, new( "ii", "new-page" ), ct: TestContext.Current.CancellationToken );
        Assert.Contains( "href='#new-page'", result.Text, StringComparison.Ordinal );
        Assert.Contains( "../book.xhtml?x=1&amp;y=2#new-page", other.Draft, StringComparison.Ordinal );
        Assert.Contains( "https://example.org/book.xhtml#old-page", other.Draft, StringComparison.Ordinal );
        var navigation = session.Project.After!.GetResourceSource( "navigation.xml" );
        Assert.True( XDocument.Parse( navigation ).Descendants().Attributes().Count( attribute => attribute.Value == "book.xhtml#new-page" ) == 2 );
        var reloaded = await Book.LoadBytesAsync( "pages.epub", await session.Project.After.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text && reloaded.GetResourceSource( "navigation.xml" ) == navigation );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path
            && entry.Key != other.Path
            && entry.Key != "navigation.xml" ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == before && other.Draft == otherDraft );
        Assert.True( session.Project.After!.Resources[ "navigation.xml" ].SequenceEqual( baseline[ "navigation.xml" ] ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( other.Draft != otherDraft );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == result.Text && other.Draft.Contains( "#new-page", StringComparison.Ordinal ) );
    }

    [ Fact( DisplayName = "Page marker editing rejects duplicate and invalid IDs empty labels partial entities incompatible carets and restricted profiles" ) ]
    public void DuplicatePageId()
    {
        var source = XhtmlSource( "<p id='taken'>Al&amp;pha<span id='bookproof-page-1' role='doc-pagebreak' aria-label='1'></span></p>" );
        var caret = source.IndexOf( "Al", StringComparison.Ordinal ) + 1;
        Assert.True( SourcePageMarkers.Describe( source, caret, caret, ct: TestContext.Current.CancellationToken ).Id == "bookproof-page-2" );
        foreach ( var edit in new[]
        {
            new PageMarkerEdit( "2", "taken" ),
            new( "2", "not an id" ),
            new( "", "page-new" )
        }

        )
        {
            SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret, edit, new(), ct: TestContext.Current.CancellationToken ) );
        }

        SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret + 2, new( "2", "page-new" ), new(), ct: TestContext.Current.CancellationToken ) );
        var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
        SourceRejected( () => SourcePageMarkers.Apply( source, entity, entity, new( "2", "page-new" ), new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourcePageMarkers.Apply( source, 0, 0, new( "2", "page-new" ), new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret, new( "2", "page-new" ), new()
        {
            AllowedAttributes = ValidationProfile.Set( [] )
        }, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Invalid other drafts and ambiguous base URI references leave page edits book resources and history unchanged" ) ]
    public async Task AmbiguousBase()
    {
        foreach ( var scenario in new[] { "draft", "base" }

        )
        {
            var session = await NoteSession( "<p>word<span id='page-old' role='doc-pagebreak' aria-label='1'></span>end</p>" );
            var book = session.Project.After!;
            if ( scenario == "base" )
            {
                await book.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p xml:base='../'><a href='book.xhtml#page-old'>Go</a></p>" ), ct: TestContext.Current.CancellationToken );
            }

            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
            if ( scenario == "draft" )
            {
                session.UpdateDraft( other, "<html" );
            }

            var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
            var count = session.HistoryCount;
            var caret = buffer.Draft.IndexOf( "<span", StringComparison.Ordinal );
            var rejected = false;
            try
            {
                await session.EditPageMarkerAsync( buffer, caret, caret, new( "2", "page-new" ), ct: TestContext.Current.CancellationToken );
            }
            catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
            {
                rejected = true;
            }

            Assert.True( rejected && ReferenceEquals( book, session.Project.After ) && session.HistoryCount == count );
            Assert.True( baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
        }
    }
}
