namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string NoteNamespace = "http://www.idpf.org/2007/ops";
    private const string ExistingNote = "<p id='paragraph'>Text <a id='ref' epub:type='noteref' href='#note'>[<em id='label'>1</em>]</a> continues.</p>" +
        "<!-- exact boundary --><aside id='note' epub:type='footnote' class='author'><p id='note-text'>Old <em id='word'>word</em></p><a id='back' epub:type='backlink' href='#ref'>back</a></aside>";

    private async Task FootnoteEditing()
    {
        await Test( "Footnote creation keeps exact surrounding source and preceding drafts as separate Undo checkpoints and exports reciprocal links",
            async () =>
            {
                var session = await NoteSession().ConfigureAwait( false );
                var original = await Sample( "original.html" ).ConfigureAwait( false );
                session.SetBook( BookSide.Original, original );
                var originalBytes = original.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var book = session.Project.After!;
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                session.UpdateDraft( buffer, source + "<!-- preceding draft -->" );
                var pending = buffer.Draft;
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, other.Draft + "<!-- unrelated draft -->" );
                var otherDraft = other.Draft;
                var caret = pending.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
                var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "[1]", "Č & 😀" ) ).ConfigureAwait( false );
                var xml = XDocument.Parse( result.Text );
                var reference = NoteElements( xml, "noteref" ).Single();
                var note = NoteElements( xml, "footnote" ).Single();
                var backlink = NoteElements( xml, "backlink" ).Single();
                Check( reference.Attribute( "href" )?.Value == "#" + note.Attribute( "id" )!.Value );
                Check( backlink.Attribute( "href" )?.Value == "#" + reference.Attribute( "id" )!.Value );
                Check( reference.Attribute( "role" )?.Value == "doc-noteref" && note.Attribute( "role" )?.Value == "doc-footnote" );
                Check( note.Elements().First().Value == "Č & 😀" && result.Text[ result.Anchor .. result.Active ] == "[1]" );
                Check( result.Text.StartsWith( pending[ .. caret ], StringComparison.Ordinal ) && result.Text.EndsWith( "</body></html><!-- preceding draft -->", StringComparison.Ordinal ) );
                Check( !session.HasDrafts && other.Draft == otherDraft && buffer.Draft == result.Text );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == pending && other.Draft == otherDraft );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == source && other.Draft == other.Baseline );
                await session.RedoAsync().ConfigureAwait( false );
                await session.RedoAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "notes.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text && reloaded.GetDocumentSource( other.Path ) == otherDraft );
                Check( baseline.Where( entry => entry.Key != buffer.Path && entry.Key != other.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
                Check( originalBytes.All( entry => original.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
            } ).ConfigureAwait( false );

        await Test( "Footnote IDs avoid collisions across all content resources and remain unique on repeated insertion",
            async () =>
            {
                var session = await NoteSession( "<p>Alpha</p><p>Beta</p>" ).ConfigureAwait( false );
                await session.Project.After!.ReplaceDocumentSourceAsync( "chapters/next.xhtml", XhtmlSource( "<p id='bookproof-note-1'>Other</p><p id='bookproof-ref-1'>Reserved</p>" ) ).ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                foreach ( var text in new[] { "Alpha", "Beta" } )
                {
                    var caret = buffer.Draft.IndexOf( text, StringComparison.Ordinal ) + 2;
                    await session.EditFootnoteAsync( buffer, caret, caret, new( text, "Note" ) ).ConfigureAwait( false );
                }
                var xml = XDocument.Parse( buffer.Draft );
                var ids = session.Project.After!.AllDocuments.SelectMany( document => XDocument.Parse( document.Serialize() ).Descendants().Attributes( "id" ).Select( attribute => attribute.Value ) ).ToArray();
                Check( ids.Distinct( StringComparer.Ordinal ).Count() == ids.Length );
                Check( NoteElements( xml, "footnote" ).Count() == 2 && NoteElements( xml, "noteref" ).Count() == 2 );
                Check( NoteElements( xml, "noteref" ).All( element => element.Attribute( "href" )?.Value != "#bookproof-note-1" ) );
            } ).ConfigureAwait( false );

        await Test( "Editing a note from its reference body or backlink preserves inline IDs author markup and directional selections",
            async () =>
            {
                foreach ( var selected in new[] { "[", "Old", ">back<" } )
                {
                    var session = await NoteSession( ExistingNote ).ConfigureAwait( false );
                    var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                    var source = buffer.Draft;
                    var start = source.IndexOf( selected, StringComparison.Ordinal ) + ( selected == ">back<" ? 1 : 0 );
                    var description = SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, start + 1, start );
                    Check( description is { Existing: true, Label: "[1]", Text: "Old word", Backlink: "back", References: 1 } );
                    var result = await session.EditFootnoteAsync( buffer, start + 1, start, new( "[2]", "New word", "return" ) ).ConfigureAwait( false );
                    var xml = XDocument.Parse( result.Text );
                    Check( ListElement( xml, "ref" ).Value == "[2]" && ListElement( xml, "label" ).Value == "2" );
                    Check( ListElement( xml, "note-text" ).Value == "New word" && ListElement( xml, "word" ).Value == "word" );
                    Check( ListElement( xml, "back" ).Value == "return" && ListElement( xml, "back" ).Attribute( "href" )?.Value == "#ref" );
                    Check( ListElement( xml, "note" ).Attribute( "class" )?.Value == "author" && result.Anchor > result.Active );
                    Check( result.Text.Contains( "<!-- exact boundary -->", StringComparison.Ordinal ) );
                    await session.UndoAsync().ConfigureAwait( false );
                    Check( buffer.Draft == source );
                    await session.RedoAsync().ConfigureAwait( false );
                    Check( buffer.Draft == result.Text );
                }
            } ).ConfigureAwait( false );

        await Test( "A backlink-only note gains body text without losing its existing link identity",
            async () =>
            {
                var session = await NoteSession( "<p><a id='ref' epub:type='noteref' href='#note'>1</a></p><aside id='note' epub:type='footnote'><a id='back' role='doc-backlink' href='#ref'>back</a></aside>" ).ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var caret = buffer.Draft.IndexOf( ">back<", StringComparison.Ordinal ) + 1;
                var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "1", "New text", "return" ) ).ConfigureAwait( false );
                var xml = XDocument.Parse( result.Text );
                Check( ListElement( xml, "back" ).Value == "return" && ListElement( xml, "back" ).Attribute( "href" )?.Value == "#ref" );
                Check( ListElement( xml, "note" ).Value.Contains( "New text", StringComparison.Ordinal ) );
                Check( SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, result.Anchor, result.Active ).Text == "New text" );
            } ).ConfigureAwait( false );

        await Test( "Shared cross-resource notes repair every reciprocal backlink and missing reference ID in one atomic edit",
            async () =>
            {
                var session = await NoteSession( "<p>Text <a epub:type='noteref' href='chapters/next.xhtml#note'>1</a></p>" ).ConfigureAwait( false );
                await session.Project.After!.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p><a id='second-ref' role='doc-noteref' href='#note'>2</a></p><aside id='note' role='doc-endnote'><p id='body-text'>Old</p></aside>" ) ).ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                var before = buffer.Draft;
                var otherBefore = other.Draft;
                var caret = before.IndexOf( ">1<", StringComparison.Ordinal ) + 1;
                var captured = FootnoteCatalog.Capture( session );
                var target = SourceFootnotes.Describe( captured, buffer.Path, caret, caret );
                Check( target is { Existing: true, NotePath: "chapters/next.xhtml", References: 2 } );
                var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "[1]", "Shared note", "return" ) ).ConfigureAwait( false );
                var reference = NoteElements( XDocument.Parse( result.Text ), "noteref" ).Single();
                var xml = XDocument.Parse( other.Draft );
                var links = NoteElements( xml, "backlink" ).ToArray();
                Check( reference.Attribute( "id" ) is not null && ListElement( xml, "second-ref" ).Value == "2" );
                Check( links.Length == 2 && links.All( element => element.Value == "return" ) );
                Check( links.Any( element => element.Attribute( "href" )?.Value == "../book.xhtml#" + reference.Attribute( "id" )!.Value ) );
                Check( links.Any( element => element.Attribute( "href" )?.Value == "#second-ref" ) );
                Check( ListElement( xml, "body-text" ).Value == "Shared note" );
                Check( SourceFootnotes.Describe( captured, buffer.Path, caret, caret ).Text == "Old", "A captured note catalog changed with the live book" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == before && other.Draft == otherBefore );
                await session.RedoAsync().ConfigureAwait( false );
                Check( NoteElements( XDocument.Parse( other.Draft ), "backlink" ).Count() == 2 );
            } ).ConfigureAwait( false );

        // Introduced by caf1dd50 "Implement reciprocal footnote editing across XHTML resources" (no issue cited): invalid
        // drafts, incompatible selections, restrictive profiles and cancellation leave footnote resources and history
        // untouched.
        await Test( "Invalid drafts incompatible selections profiles and cancellation leave footnote resources and history untouched",
            async () =>
            {
                foreach ( var refusal in new[]
                         {
                             "invalid", "profile", "selection", "cancel", "empty"
                         } )
                {
                    var session = await SourceSession().ConfigureAwait( false );
                    var book = session.Project.After!;
                    var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                    var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                    var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                    var caret = buffer.Draft.IndexOf( "Alpha", StringComparison.Ordinal );
                    if ( refusal == "invalid" )
                    {
                        session.UpdateDraft( other, "<html" );
                    }
                    if ( refusal == "profile" )
                    {
                        session.ChangeValidationProfile( session.Project.Profile with
                        {
                            AllowedAttributes = ValidationProfile.Set( [] )
                        } );
                    }
                    var history = session.HistoryCount;
                    var rejected = false;
                    using var cancellation = new CancellationTokenSource();
                    if ( refusal == "cancel" )
                    {
                        await cancellation.CancelAsync().ConfigureAwait( false );
                    }
                    try
                    {
                        await session.EditFootnoteAsync( buffer, caret, refusal == "selection" ? caret + 2 : caret,
                            new( "1", refusal == "empty" ? "" : "Note" ), cancellation.Token ).ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException or OperationCanceledException )
                    {
                        rejected = true;
                    }
                    Check( rejected && session.HistoryCount == history && ReferenceEquals( book, session.Project.After ), refusal );
                    Check( baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
                    Check( buffer.Draft == buffer.Baseline && ( refusal != "invalid" || other.Draft == "<html" ) );
                }
            } ).ConfigureAwait( false );

        await Test( "Broken duplicate remote orphan and nested note targets are refused without changing source",
            async () =>
            {
                foreach ( var markup in new[]
                         {
                             "<p><a epub:type='noteref' href='#missing'>1</a></p>",
                             "<p><a epub:type='noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>A</aside><aside id='note' role='doc-footnote'>B</aside>",
                             "<p><a epub:type='noteref' href='https://example.org/#note'>1</a></p>",
                             "<aside id='note' role='doc-footnote'>1</aside>",
                             "<p><a epub:type='noteref' href='#note'>1</a><a id='note' role='doc-footnote'>Body</a></p>"
                         } )
                {
                    var session = await NoteSession( markup ).ConfigureAwait( false );
                    var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                    var before = buffer.Draft;
                    var caret = before.IndexOf( ">1<", StringComparison.Ordinal ) + 1;
                    SourceRejected( () => SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, caret, caret ) );
                    Check( buffer.Draft == before && session.HistoryCount == 0 );
                }
            } ).ConfigureAwait( false );
    }

    private static async Task<EditingSession> NoteSession( string? markup = null )
    {
        var session = await SourceSession().ConfigureAwait( false );
        var book = session.Project.After!;
        var package = XDocument.Parse( Book.Decode( book.Resources[ book.PackagePath! ] ) );
        var manifest = package.Descendants().Single( element => element.Name.LocalName == "manifest" );
        manifest.Add( new XElement( manifest.Name.Namespace + "item", new XAttribute( "id", "note-fixture" ),
            new XAttribute( "href", "chapters/next.xhtml" ), new XAttribute( "media-type", "application/xhtml+xml" ) ) );
        book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        var registered = await Book.LoadBytesAsync( "notes.epub", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
        session.SetBook( BookSide.Revision, registered );
        if ( markup is not null )
        {
            await registered.ReplaceDocumentSourceAsync( "book.xhtml", NoteSource( markup ) ).ConfigureAwait( false );
        }
        return session;
    }

    private static string NoteSource( string body ) => XhtmlSource( body ).Replace( "<html ", "<html xmlns:epub='" + NoteNamespace + "' ", StringComparison.Ordinal );

    private static IEnumerable<XElement> NoteElements( XDocument document, string type ) => document.Descendants().Where( element =>
        ( string? ) element.Attribute( XName.Get( "type", NoteNamespace ) ) == type );
}
