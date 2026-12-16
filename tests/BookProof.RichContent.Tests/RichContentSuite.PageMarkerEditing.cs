using System.Xml.Linq;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.PageMarkerEditing cases and assertions with their owner.
internal sealed partial class RichContentSuite
{
    private async Task PageMarkerEditing()
    {
        // Issue #271: a new page marker proposes the next printed page label; this protects Arabic width, Roman case
        // and labels for which nothing is proposed.
        await Test( "The next printed page label follows the preceding marker: Arabic keeps its width, Roman its case, other labels propose nothing",
            () =>
            {
                Check( PageLabels.Next( "9" ) == "10" && PageLabels.Next( "009" ) == "010" && PageLabels.Next( "xiv" ) == "xv" && PageLabels.Next( "IX" ) == "X"
                       && PageLabels.Next( "Plate" ) is null && PageLabels.Next( "iiii" ) is null && PageLabels.Next( "Xi" ) is null,
                    "A next page label was wrong" );
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>P</title></head><body>";
                const string earlier = head + "<p><span epub:type='pagebreak' role='doc-pagebreak' id='p1' aria-label='xii'></span>Earlier.</p></body></html>";
                const string current = head + "<p>Start <span epub:type='pagebreak' role='doc-pagebreak' id='p2' aria-label='41'></span>then.</p></body></html>";
                var caret = current.IndexOf( "Start", StringComparison.Ordinal );
                var fromEarlier = PageLabels.Suggest( [ earlier ], current, caret );
                var fromCurrent = PageLabels.Suggest( [ earlier ], current, current.IndexOf( "then", StringComparison.Ordinal ) );
                var first = PageLabels.Suggest( [], head + "<p>None.</p></body></html>", 0 );
                Check( fromEarlier == new PageLabelSuggestion( "xii", "xiii" ) && fromCurrent == new PageLabelSuggestion( "41", "42" ) && first == new PageLabelSuggestion( null, "1" ),
                    $"The preceding marker was not found in reading order: {fromEarlier} / {fromCurrent} / {first}" );
                return Task.CompletedTask;
            } );

        await Test( "Inserting a page marker inside a word leaves text tokens inline formatting and exact surrounding source unchanged",
            async () =>
            {
                var session = await NoteSession( "<p id='paragraph'>Al<em id='word'>phač😀</em> end.</p>" );
                var book = session.Project.After!;
                var before = TextProjection.Build( book, new() );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                var caret = source.IndexOf( "pha", StringComparison.Ordinal ) + 1;
                var target = SourcePageMarkers.Describe( source, caret, caret );
                Check( target is { Existing: false, Id: "bookproof-page-1" } );
                var result = await session.EditPageMarkerAsync( buffer, caret, caret, new( "xvii", target.Id ) );
                var xml = XDocument.Parse( result.Text );
                var marker = ListElement( xml, target.Id );
                Check( marker.Value.Length == 0 && !marker.IsEmpty && marker.Attribute( "role" )?.Value == "doc-pagebreak" );
                Check( marker.Attribute( XName.Get( "type", NoteNamespace ) )?.Value == "pagebreak" );
                Check( ListElement( xml, "word" ).Value == "phač😀" );
                Check( result.Text.StartsWith( source[ .. caret ], StringComparison.Ordinal ) && result.Text.EndsWith( source[ caret .. ], StringComparison.Ordinal ) );
                var after = TextProjection.Build( session.Project.After!, new() );
                Check( after.Text == before.Text && after.Tokens.Select( token => token.Value ).SequenceEqual( before.Tokens.Select( token => token.Value ) ) );
                Check( after.Pages.Single() is { Label: "xvii" } && after.Pages[ 0 ].Position == before.Text.IndexOf( "pha", StringComparison.Ordinal ) + 1 );
                Check( SourcePageMarkers.Describe( result.Text, result.Anchor, result.Active ) is { Existing: true, Label: "xvii", Id: "bookproof-page-1" } );
                await session.UndoAsync();
                Check( buffer.Draft == source );
                await session.RedoAsync();
                Check( buffer.Draft == result.Text );
            } );

        await Test( "Editing page labels and IDs preserves marker children author attributes and reverse selections without changing body text",
            () =>
            {
                var source = NoteSource( "<p data-keep='q'>pre<span id='page-old' role='doc-pagebreak' title='17' class='author'><em id='child'>caption</em></span>fix</p>" );
                var start = source.IndexOf( "<span", StringComparison.Ordinal );
                var end = source.IndexOf( "</span>", StringComparison.Ordinal ) + "</span>".Length;
                var description = SourcePageMarkers.Describe( source, start, start );
                Check( description is { Existing: true, Label: "17", Id: "page-old" } );
                var result = SourcePageMarkers.Apply( source, end, start, new( "18 & verso", "page-new" ), new() );
                var xml = XDocument.Parse( result.Text );
                var marker = ListElement( xml, "page-new" );
                Check( marker.Attribute( "aria-label" )?.Value == "18 & verso" && marker.Attribute( "title" )?.Value == "17" );
                Check( marker.Attribute( "class" )?.Value == "author" && ListElement( xml, "child" ).Value == "caption" );
                Check( xml.Root!.Value == XDocument.Parse( source ).Root!.Value && result.Anchor > result.Active );
                Check( result.Text.StartsWith( source[ .. start ], StringComparison.Ordinal ) && result.Text.EndsWith( source[ end .. ], StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } );

        await Test( "Renaming a page ID atomically updates local XHTML and navigation XML links while preserving queries external links and unrelated resources",
            async () =>
            {
                var session = await NoteSession( "<p><a href='#old-page'>Page</a>word<span id='old-page' role='doc-pagebreak' aria-label='1'></span>end</p>" );
                var book = session.Project.After!;
                await book.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p><a href='../book.xhtml?x=1&amp;y=2#old-page'>Go</a><a href='https://example.org/book.xhtml#old-page'>External</a></p>" ) );
                book.Resources[ "navigation.xml" ] = [ .. "<nav><content src='book.xhtml#old-page'/><a xmlns:xlink='http://www.w3.org/1999/xlink' xlink:href='book.xhtml#old-page'/></nav>"u8 ];
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                var before = buffer.Draft;
                session.UpdateDraft( other, other.Draft + "<!-- previous draft -->" );
                var otherDraft = other.Draft;
                var caret = buffer.Draft.IndexOf( "<span", StringComparison.Ordinal );
                var result = await session.EditPageMarkerAsync( buffer, caret, caret, new( "ii", "new-page" ) );
                Check( result.Text.Contains( "href='#new-page'", StringComparison.Ordinal ) );
                Check( other.Draft.Contains( "../book.xhtml?x=1&amp;y=2#new-page", StringComparison.Ordinal ) );
                Check( other.Draft.Contains( "https://example.org/book.xhtml#old-page", StringComparison.Ordinal ) );
                var navigation = session.Project.After!.GetResourceSource( "navigation.xml" );
                Check( XDocument.Parse( navigation ).Descendants().Attributes().Count( attribute => attribute.Value == "book.xhtml#new-page" ) == 2 );
                var reloaded = await Book.LoadBytesAsync( "pages.epub", await session.Project.After.ExportBytesAsync() );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text && reloaded.GetResourceSource( "navigation.xml" ) == navigation );
                Check( baseline.Where( entry => entry.Key != buffer.Path && entry.Key != other.Path && entry.Key != "navigation.xml" ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
                await session.UndoAsync();
                Check( buffer.Draft == before && other.Draft == otherDraft );
                Check( session.Project.After!.Resources[ "navigation.xml" ].SequenceEqual( baseline[ "navigation.xml" ] ) );
                await session.UndoAsync();
                Check( other.Draft != otherDraft );
                await session.RedoAsync();
                await session.RedoAsync();
                Check( buffer.Draft == result.Text && other.Draft.Contains( "#new-page", StringComparison.Ordinal ) );
            } );

        await Test( "Page marker editing rejects duplicate and invalid IDs empty labels partial entities incompatible carets and restricted profiles",
            () =>
            {
                var source = XhtmlSource( "<p id='taken'>Al&amp;pha<span id='bookproof-page-1' role='doc-pagebreak' aria-label='1'></span></p>" );
                var caret = source.IndexOf( "Al", StringComparison.Ordinal ) + 1;
                Check( SourcePageMarkers.Describe( source, caret, caret ).Id == "bookproof-page-2" );
                foreach ( var edit in new[]
                         {
                             new PageMarkerEdit( "2", "taken" ), new( "2", "not an id" ), new( "", "page-new" )
                         } )
                {
                    SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret, edit, new() ) );
                }
                SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret + 2, new( "2", "page-new" ), new() ) );
                var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
                SourceRejected( () => SourcePageMarkers.Apply( source, entity, entity, new( "2", "page-new" ), new() ) );
                SourceRejected( () => SourcePageMarkers.Apply( source, 0, 0, new( "2", "page-new" ), new() ) );
                SourceRejected( () => SourcePageMarkers.Apply( source, caret, caret, new( "2", "page-new" ), new()
                {
                    AllowedAttributes = ValidationProfile.Set( [] )
                } ) );
                return Task.CompletedTask;
            } );

        await Test( "Invalid other drafts and ambiguous base URI references leave page edits book resources and history unchanged",
            async () =>
            {
                foreach ( var scenario in new[] { "draft", "base" } )
                {
                    var session = await NoteSession( "<p>word<span id='page-old' role='doc-pagebreak' aria-label='1'></span>end</p>" );
                    var book = session.Project.After!;
                    if ( scenario == "base" )
                    {
                        await book.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p xml:base='../'><a href='book.xhtml#page-old'>Go</a></p>" ) );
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
                        await session.EditPageMarkerAsync( buffer, caret, caret, new( "2", "page-new" ) );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
                    {
                        rejected = true;
                    }
                    Check( rejected && ReferenceEquals( book, session.Project.After ) && session.HistoryCount == count );
                    Check( baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
                }
            } );
    }
}
