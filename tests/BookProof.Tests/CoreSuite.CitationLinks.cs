namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string UnmarkedCitationChapter = "kant.xhtml";
    private const string UnmarkedCitation = "(Kant, 1790)";

    /// <summary>The cited works without occurrences, as a project holds them right after an import.</summary>
    private static CitationLibrary CitationRecords() => CitedWorks() with
    {
        Occurrences = []
    };

    /// <summary>A citation session whose library holds the records and whose chapter source is open for selection.</summary>
    private static ( EditingSession Session, SourceBuffer Buffer, string Source ) CitationLinkSession( string path, Book book )
    {
        var session = new EditingSession( new()
        {
            After = book
        } );
        session.ChangeCitations( session.Project.Citations, CitationRecords() );
        var buffer = session.Open( BookSide.Revision, path );
        return ( session, buffer, buffer.Draft );
    }

    private static ( int Start, int End ) RangeOf( string source, string from, string through )
    {
        var start = source.IndexOf( from, StringComparison.Ordinal );
        return ( start, source.IndexOf( through, start, StringComparison.Ordinal ) + through.Length );
    }

    private async Task CitationLinkChecks()
    {
        await Test( "Linking selected citation text across inline markup records the exact visible range without changing the book, and Undo removes only the link",
            async () =>
            {
                var ( session, buffer, source ) = CitationLinkSession( CitationChapter, await CitationBook().ConfigureAwait( false ) );
                var history = session.HistoryCount;
                var ( start, end ) = RangeOf( source, "(<em>", "2024)" );
                var records = session.Project.Citations.Items;
                var target = await session.LinkExistingCitationAsync( buffer, end, start, [ new( records[ 0 ].Key, "page", "12" ) ] ).ConfigureAwait( false );
                var occurrence = session.Project.Citations.Occurrences.Single();
                Check( target.NewId is null && occurrence.Ownership == CitationOwnership.LinkedExisting
                                            && occurrence.Anchor == new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length )
                                            && occurrence.Items.Single() == new CitationItem( records[ 0 ].Key, "page", "12" ),
                    "The link did not record the visible citation text where it stands: " + occurrence.Anchor );
                Check( session.Project.After!.GetDocumentSource( CitationChapter ) == source && session.HistoryCount == history + 1,
                    "Linking changed the chapter or did not make one Undo step" );

                await session.LinkExistingCitationAsync( buffer, start, end, [ new( records[ 1 ].Key ) ] ).ConfigureAwait( false );
                Check( session.Project.Citations.Occurrences.Length == 2, "The same text could not also cite a second record" );
                var refused = false;
                try
                {
                    await session.LinkExistingCitationAsync( buffer, start, end, [ new( records[ 0 ].Key ) ] ).ConfigureAwait( false );
                }
                catch ( BookOperationRefusedException )
                {
                    refused = true;
                }

                Check( refused && session.Project.Citations.Occurrences.Length == 2, "The same records were linked to the same text twice" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Citations.Occurrences.IsEmpty && session.Project.Citations.Items.Length == 2 && session.Project.After!.GetDocumentSource( CitationChapter ) == source,
                    "Undo did not remove exactly the links" );
            } ).ConfigureAwait( false );

        await Test( "Linking text in a paragraph without an ID gives only that paragraph a new ID in the same Undo step and survives saving and export",
            async () =>
            {
                var book = await ChapterBook( ( UnmarkedCitationChapter, $"<p>Kant wrote {UnmarkedCitation} on judgment.</p><p id='bookproof-citation-1'>Taken</p>" ) ).ConfigureAwait( false );
                var ( session, buffer, source ) = CitationLinkSession( UnmarkedCitationChapter, book );
                var history = session.HistoryCount;
                var ( start, end ) = RangeOf( source, UnmarkedCitation, UnmarkedCitation );
                var target = await session.LinkExistingCitationAsync( buffer, start, end, [ new( session.Project.Citations.Items[ 0 ].Key ) ] ).ConfigureAwait( false );
                var linked = session.Project.After!.GetDocumentSource( UnmarkedCitationChapter );
                Check( target.NewId == "bookproof-citation-2" && linked == source.Replace( "<p>Kant", "<p id=\"bookproof-citation-2\">Kant", StringComparison.Ordinal )
                                                              && session.HistoryCount == history + 1,
                    "Only the paragraph should have received a new, unused ID in one step: " + linked );
                var resolved = CitationAnchors.Resolve( session.Project.After!, session.Project.Citations.Occurrences.Single().Anchor );
                Check( resolved is { Status: CitationAnchorStatus.Resolved, Start: 11, Length: 12 }, "The new anchor does not resolve to the citation: " + resolved );

                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
                try
                {
                    await session.Project.SaveAsync( path ).ConfigureAwait( false );
                    var saved = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    var exported = await Book.LoadBytesAsync( "linked.epub", await saved.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                    var ( restored, current ) = ( saved.Citations.Occurrences.Single(), session.Project.Citations.Occurrences.Single() );
                    Check( restored.Id == current.Id && restored.Anchor == current.Anchor && restored.Items.SequenceEqual( current.Items )
                           && CitationAnchors.Resolve( exported, saved.Citations.Occurrences.Single().Anchor ).Status == CitationAnchorStatus.Resolved
                           && exported.GetDocumentSource( UnmarkedCitationChapter ).Contains( UnmarkedCitation, StringComparison.Ordinal ),
                        "The link did not survive saving or the exported EPUB lost the citation text" );
                }
                finally
                {
                    File.Delete( path );
                }

                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( UnmarkedCitationChapter ) == source && session.Project.Citations.Occurrences.IsEmpty,
                    "Undo did not restore the paragraph and the library together" );
            } ).ConfigureAwait( false );

        await Test( "Linking refuses an empty or tag-splitting selection, a pending draft and a record outside the library without changing anything",
            async () =>
            {
                var ( session, buffer, source ) = CitationLinkSession( CitationChapter, await CitationBook().ConfigureAwait( false ) );
                var history = session.HistoryCount;
                var key = session.Project.Citations.Items[ 0 ].Key;
                var caret = source.IndexOf( "2024", StringComparison.Ordinal );
                var tag = source.IndexOf( "<em>", StringComparison.Ordinal ) + 2;
                foreach ( var ( anchor, active, items ) in new ( int, int, ImmutableArray<CitationItem> )[]
                         {
                             ( caret, caret, [ new( key ) ] ),
                             ( tag, caret, [ new( key ) ] ),
                             ( caret, caret + 4, [ new( key with
                             {
                                 Item = "missing"
                             } ) ] ),
                             ( caret, caret + 4, [] )
                         } )
                {
                    var refused = false;
                    try
                    {
                        await session.LinkExistingCitationAsync( buffer, anchor, active, items ).ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
                    {
                        refused = true;
                    }

                    Check( refused, $"Linking {anchor}–{active} with {items.Length} records was not refused" );
                }

                session.UpdateDraft( buffer, source.Replace( "Title", "Edited title", StringComparison.Ordinal ) );
                var draftRefused = false;
                try
                {
                    await session.LinkExistingCitationAsync( buffer, caret, caret + 4, [ new( key ) ] ).ConfigureAwait( false );
                }
                catch ( BookOperationRefusedException )
                {
                    draftRefused = true;
                }

                Check( draftRefused && session.HistoryCount == history && session.Project.Citations.Occurrences.IsEmpty && session.Project.After!.GetDocumentSource( CitationChapter ) == source,
                    "A refused link changed the library, the book or the history" );
            } ).ConfigureAwait( false );

        await Test( "Unlinking previews the selection, document and book scopes and removes only the chosen associations, keeping text, records and Undo",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>One (A, 1)</p><p id='a2'>Two (B, 2)</p>" ), ( "b.xhtml", "<p id='b1'>Three (C, 3)</p>" ) ).ConfigureAwait( false );
                var ( session, buffer, source ) = CitationLinkSession( "a.xhtml", book );
                var key = session.Project.Citations.Items[ 0 ].Key;
                var library = session.Project.Citations with
                {
                    Occurrences = [ Cited( "a.xhtml", "a1", "(A, 1)", 4 ), Cited( "a.xhtml", "a2", "(B, 2)", 4 ), Cited( "b.xhtml", "b1", "(C, 3)", 6 ) ]
                };
                session.ChangeCitations( session.Project.Citations, library );
                var bytes = session.Project.After!.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
                var caret = source.IndexOf( "(A, 1)", StringComparison.Ordinal );
                Check( Count( CitationUnlinkScope.Selection ) == 1 && Count( CitationUnlinkScope.Document ) == 2 && Count( CitationUnlinkScope.Book ) == 3,
                    "The unlink scopes did not hold the selection's, the document's and the book's citations" );

                var history = session.HistoryCount;
                var chosen = CitationUnlinking.Select( library, session.Project.After!, CitationUnlinkScope.Document, "a.xhtml", source, caret, caret );
                session.ChangeCitations( library, CitationUnlinking.Without( library, chosen ) );
                Check( session.Project.Citations.Occurrences.Single() == library.Occurrences[ 2 ] && session.Project.Citations.Items.Length == library.Items.Length
                    && session.Project.After!.Resources.All( entry => entry.Value.SequenceEqual( bytes[ entry.Key ] ) ) && session.HistoryCount == history + 1,
                    "Unlinking removed more than the document's associations or changed the book" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ), "Undo did not restore the associations exactly" );
                Check( buffer.Draft == source, "Unlinking touched the open source" );
                return;
                CitationOccurrence Cited( string path, string id, string text, int start ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, id, text, start ), [ new( key ) ] );
                int Count( CitationUnlinkScope scope ) => CitationUnlinking.Select( library, session.Project.After!, scope, "a.xhtml", source, caret, caret ).Length;
            } ).ConfigureAwait( false );

        await Test( "Editing finds the one linked citation at the caret, keeps its identity and anchor, and refuses a changed anchor or a repeated record",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>See (A, 1) and (B, 2).</p>" ) ).ConfigureAwait( false );
                var ( session, _, source ) = CitationLinkSession( "a.xhtml", book );
                var records = session.Project.Citations.Items;
                var library = session.Project.Citations with
                {
                    Occurrences = [ Cited( "(A, 1)", 4 ), Cited( "(B, 2)", 15 ) ]
                };
                session.ChangeCitations( session.Project.Citations, library );
                var revision = session.Project.After!;
                var caret = source.IndexOf( "(B, 2)", StringComparison.Ordinal ) + 2;
                var found = CitationEditing.At( library, revision, "a.xhtml", source, caret, caret );
                Check( found == library.Occurrences[ 1 ], "The citation at the caret was not the one found" );
                var paragraphStart = source.IndexOf( "See", StringComparison.Ordinal );
                Check( CitationEditing.At( library, revision, "a.xhtml", source, paragraphStart, paragraphStart ) is null, "A caret outside both citations guessed one" );

                ImmutableArray<CitationItem> edited = [ new( records[ 1 ].Key, Prefix: "see " ), new( records[ 0 ].Key, "page", "5", SuppressAuthor: true ) ];
                var updated = CitationEditing.Replace( library, revision, found!.Id, edited );
                var occurrence = updated.Occurrences[ 1 ];
                Check( occurrence.Id == found.Id && occurrence.Anchor == found.Anchor && occurrence.Items.SequenceEqual( edited ) && updated.Occurrences[ 0 ] == library.Occurrences[ 0 ],
                    "Editing changed the identity, the anchor or another citation" );
                session.ChangeCitations( library, updated );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == source, "Editing a citation changed the text" );

                var repeated = false;
                try
                {
                    CitationEditing.Replace( updated, revision, found.Id, [ new( records[ 0 ].Key ), new( records[ 0 ].Key ) ] );
                }
                catch ( InvalidDataException )
                {
                    repeated = true;
                }

                var moved = updated with
                {
                    Occurrences = updated.Occurrences.SetItem( 1, occurrence with
                    {
                        Anchor = occurrence.Anchor with
                        {
                            Text = "(Z, 9)"
                        }
                    } )
                };
                var stale = false;
                try
                {
                    CitationEditing.Replace( moved, revision, found.Id, edited );
                }
                catch ( BookOperationRefusedException )
                {
                    stale = true;
                }

                Check( repeated && stale, "A repeated record or a changed anchor was accepted" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ), "Undo did not restore the previous records" );
                return;
                CitationOccurrence Cited( string text, int start ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "a.xhtml", "a1", text, start ), [ new( records[ 0 ].Key ) ] );
            } ).ConfigureAwait( false );
    }
}
