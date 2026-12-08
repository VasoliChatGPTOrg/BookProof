using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string InsertionChapter = "insertion.xhtml";
    private const string InsertionLead = "Ђ 📖 Kant argued";
    private const string InsertionParagraph = "<p lang='sr-Latn'>" + InsertionLead + " this <em>here</em>.</p>";

    /// <summary>Three distinct works, so numeric styles number them and author-date styles need no year suffix.</summary>
    private static CitationLibrary InsertionRecords()
    {
        return new()
        {
            Items = [ InsertionRecord( "kant", "Kant", "1790", "Kritik der Urteilskraft" ), InsertionRecord( "petrovic", "Petrović", "2020", "Tipografija" ),
                InsertionRecord( "zic", "Жић", "2024", "О читању" ) ]
        };
    }

    /// <summary>A book by one author with the given initial A., as the insertion records are, so tests can add another work of an author.</summary>
    private static BibliographicItem InsertionRecord( string item, string family, string date, string title ) => new( new( "bibtex", "works.bib", item ), new()
    {
        Type = "book",
        Title = title,
        Date = date,
        Creators = [ new( "author", family, "A." ) ]
    } );

    /// <summary>A session on a revision of the given chapters, with an untouched original copy and the three works in its library.</summary>
    private static async Task<( EditingSession Session, SourceBuffer Buffer, Func<bool> OriginalPreserved )> CitationInsertionSession( params ( string Path, string Body )[] chapters )
    {
        var original = await ChapterBook( chapters );
        var bytes = original.OriginalContent;
        var session = new EditingSession( new()
        {
            Before = original,
            After = await ChapterBook( chapters )
        } );
        session.ChangeCitations( session.Project.Citations, InsertionRecords() );
        var buffer = session.Open( BookSide.Revision, chapters[ 0 ].Path );
        return ( session, buffer, () => original.OriginalContent.SequenceEqual( bytes ) && chapters.All( chapter =>
            original.GetDocumentSource( chapter.Path ) == session.Project.Before!.GetDocumentSource( chapter.Path ) ) );
    }

    private static CitationInsertionContext DescribeInsertion( EditingSession session, SourceBuffer buffer, int anchor, int active ) =>
        CitationInsertion.Describe( session.Project.Citations, session.Project.After!, buffer.Path, buffer.Draft, anchor, active );

    /// <summary>Previews, then inserts the citation as the command does, returning both so a test can compare the inserted text with the preview.</summary>
    private static async Task<( SourceStructureResult Result, CitationPreview Preview )> InsertCitation( EditingSession session, SourceBuffer buffer, int anchor, int active,
        ImmutableArray<CitationItem> items, CitationPlacement placement = CitationPlacement.AtCaret )
    {
        var preview = DescribeInsertion( session, buffer, anchor, active ).Preview( items );
        var result = await session.InsertCitationAsync( buffer, anchor, active, placement, items, session.Project.Citations );
        return ( result, preview );
    }

    /// <summary>Whether the occurrence is the chapter's first generated citation, anchored on its element with the text and resolved there.</summary>
    private static bool IsFirstGeneratedCitation( EditingSession session, CitationOccurrence occurrence, string text ) =>
        occurrence is { Ownership: CitationOwnership.Generated } && occurrence.Anchor == new CitationAnchor( InsertionChapter, "bookproof-citation-1", text ) &&
        CitationAnchors.Resolve( session.Project.After!, occurrence.Anchor ).Status == CitationAnchorStatus.Resolved;

    private static string GeneratedSpan( string id, CitationPreview preview ) => $"<span id=\"{id}\">{preview.Xhtml}</span>";

    private static BibliographicKey[] RecordKeys( EditingSession session ) => [ .. session.Project.Citations.Items.Select( record => record.Key ) ];

    /// <summary>Links the printed “(Kant, 1790)” of the buffer to the first record, as Link existing (#390) does.</summary>
    private static async Task LinkPrintedKant( EditingSession session, SourceBuffer buffer )
    {
        var ( start, end ) = RangeOf( buffer.Draft, "(Kant", "1790)" );
        await session.LinkExistingCitationAsync( buffer, start, end, [ new( session.Project.Citations.Items[ 0 ].Key ) ] );
    }

    private static async Task<bool> InsertionRefused( Func<Task> insert )
    {
        try
        {
            await insert();
            return false;
        }
        catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException or OperationCanceledException )
        {
            return true;
        }
    }

    private async Task CitationInsertionChecks()
    {
        // Issue #388 (commit at exact caret; stable occurrence identity and metadata snapshot; undo restores exact prior markup and
        // citation state; live rendered preview; inherited language): the citation must land at the caret the reader chose, render
        // as previewed in the language of its text, and leave nothing behind after one Undo.
        await Test( "Add citation inserts the previewed rendering at the exact caret as a generated citation with its own ID and undoes markup and library in one step",
            async () =>
            {
                var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, InsertionParagraph ), ( "appendix.xhtml", "<p>Appendix</p>" ) );
                var source = buffer.Draft;
                var library = session.Project.Citations;
                var ( history, dirty ) = ( session.HistoryCount, session.Dirty );
                var caret = source.IndexOf( InsertionLead, StringComparison.Ordinal ) + InsertionLead.Length;
                ImmutableArray<CitationItem> items = [ new( library.Items[ 0 ].Key, "page", "12", "see " ), new( library.Items[ 2 ].Key ) ];

                var context = DescribeInsertion( session, buffer, caret, caret );
                var preview = context.Preview( items );
                Check( context is { Language: "sr-Latn", SelectedText.Length: 0 } && preview.Text.Contains( "see Kant", StringComparison.Ordinal )
                    && preview.Text.Contains( "str. 12", StringComparison.Ordinal ) && preview.Text.Contains( "Жић", StringComparison.Ordinal ) && preview.Findings.IsEmpty,
                    "The preview did not render both records in the inherited sr-Latn language: " + preview.Text );
                Check( session.HistoryCount == history && session.Dirty == dirty && ReferenceEquals( session.Project.Citations, library ) && buffer.Draft == source,
                    "Previewing changed the history, the library or the draft" );

                var ( result, inserted ) = await InsertCitation( session, buffer, caret, caret, items );
                var span = GeneratedSpan( "bookproof-citation-1", inserted );
                var revised = Revised( InsertionChapter );
                var occurrence = session.Project.Citations.Occurrences.Single();
                Check( inserted == preview with
                {
                    Findings = inserted.Findings
                } && revised == source.Insert( caret, span ) && result == new SourceStructureResult( revised, caret + span.Length, caret + span.Length ),
                    "The citation was not inserted at the caret as previewed: " + revised );
                Check( IsFirstGeneratedCitation( session, occurrence, preview.Text ) && occurrence.Items.SequenceEqual( items ) && occurrence.Id != Guid.Empty
                       && session.Project.Citations.Items.SequenceEqual( library.Items ) && session.HistoryCount == history + 1,
                    "The generated citation was not recorded with its identity, records and anchor in one step" );
                Check( originalPreserved() && Revised( "appendix.xhtml" ).Contains( "<p>Appendix</p>", StringComparison.Ordinal ),
                    "Inserting a citation changed the original EPUB or another resource" );

                await session.UndoAsync();
                Check( Revised( InsertionChapter ) == source && session.Project.Citations.HasSameContent( library ),
                    "Undo did not restore the exact markup and citation state" );
                Check( CitationStyles.Bundled.Findings.IsEmpty && ReferenceEquals( CitationStyles.Choice( library ).Option.Style, CitationStyles.Bundled )
                                                               && await InsertionRefused( () => Task.FromResult( CitationStyles.Choice( CitationRecords() ) ) ),
                    "The bundled style did not parse cleanly, or a project style this build cannot resolve was replaced by another" );
                return;

                string Revised( string path ) => session.Project.After!.GetDocumentSource( path );
            } );

        // Issue #388 (preserve selected text unless explicit replacement; keep inline XHTML valid; test actual selection): a selection
        // keeps its text and stays selected, the citation goes to the caret end the reader left, and only an explicit choice replaces
        // a selection that holds whole inline markup.
        await Test( "Add citation keeps a forward or backward selection and its text, replaces it only on request, and refuses a replacement that splits markup",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, InsertionParagraph ) );
                var source = buffer.Draft;
                ImmutableArray<CitationItem> items = [ new( session.Project.Citations.Items[ 1 ].Key ) ];
                var ( start, end ) = RangeOf( source, "this", "this" );

                var ( forward, preview ) = await InsertCitation( session, buffer, start, end, items );
                var span = GeneratedSpan( "bookproof-citation-1", preview );
                Check( forward == new SourceStructureResult( source.Insert( end, span ), start, end ), "A forward selection did not keep its text and range: " + forward );
                await session.UndoAsync();

                var ( backward, _ ) = await InsertCitation( session, buffer, end, start, items );
                Check( backward == new SourceStructureResult( source.Insert( start, span ), end + span.Length, start + span.Length ),
                    "A backward selection did not receive the citation at its caret end and stay on its text: " + backward );
                await session.UndoAsync();

                var ( replaceStart, replaceEnd ) = RangeOf( source, "this <em>", "</em>" );
                var ( replaced, _ ) = await InsertCitation( session, buffer, replaceStart, replaceEnd, items, CitationPlacement.ReplaceSelection );
                Check( replaced.Text == source[ .. replaceStart ] + span + source[ replaceEnd .. ] && replaced.Anchor == replaceStart + span.Length && replaced.Active == replaced.Anchor,
                    "An explicit replacement of whole inline markup did not replace exactly the selection: " + replaced.Text );
                await session.UndoAsync();

                var ( splitStart, splitEnd ) = RangeOf( source, "this <em>", "here" );
                var split = DescribeInsertion( session, buffer, splitStart, splitEnd );
                Check( split.ReplaceRefusal == ErrorText.CitationReplacementRefused && split.SelectedText == "this here"
                    && await InsertionRefused( () => session.InsertCitationAsync( buffer, splitStart, splitEnd, CitationPlacement.ReplaceSelection, items, session.Project.Citations ) )
                    && session.Project.After!.GetDocumentSource( InsertionChapter ) == source && session.Project.Citations.Occurrences.IsEmpty,
                    "A replacement that splits the emphasis was offered or changed the chapter" );
            } );

        // Issue #388 (read-only/invalid draft; cancellation; stale caret/source guard; queries and cancel leave dirty/history unchanged):
        // a citation never targets the original, a link, another citation, an invalid draft or a library that changed, and a valid
        // pending draft becomes its own Undo step instead of being lost.
        await Test( "Add citation refuses a tag, link or citation caret, the original, an invalid draft, a stale library and cancellation, and keeps a valid draft as its own step",
            async () =>
            {
                var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, InsertionParagraph + "<p><a href='#x'>linked</a></p>" ) );
                var source = buffer.Draft;
                var library = session.Project.Citations;
                ImmutableArray<CitationItem> items = [ new( library.Items[ 0 ].Key ) ];
                var history = session.HistoryCount;
                var emoji = source.IndexOf( "📖", StringComparison.Ordinal ) + 1;
                var tag = source.IndexOf( "<em>", StringComparison.Ordinal ) + 2;
                var link = source.IndexOf( "linked", StringComparison.Ordinal ) + 2;
                var head = source.IndexOf( "<title>", StringComparison.Ordinal ) + "<title>".Length;
                foreach ( var caret in new[] { emoji, tag, link, head } )
                {
                    Check( await InsertionRefused( () => session.InsertCitationAsync( buffer, caret, caret, CitationPlacement.AtCaret, items, library ) ),
                        $"A citation was inserted at {caret}: " + source[ Math.Max( 0, caret - 8 ) .. ( caret + 8 ) ] );
                }

                using var cancelled = new CancellationTokenSource();
                await cancelled.CancelAsync();
                var start = source.IndexOf( "this", StringComparison.Ordinal );
                Check( await InsertionRefused( () => Task.FromResult( CitationInsertion.Describe( library, session.Project.After!, InsertionChapter, source, start, start, cancelled.Token ) ) )
                       && await InsertionRefused( () => session.InsertCitationAsync( buffer, start, start, CitationPlacement.AtCaret, items, library, cancelled.Token ) ),
                    "A cancelled description or insertion was not cancelled" );
                Check( await InsertionRefused( () => session.InsertCitationAsync( session.Open( BookSide.Original, InsertionChapter ), start, start, CitationPlacement.AtCaret, items,
                    library, CancellationToken.None ) ),
                    "A citation was inserted into the read-only original" );
                Check( session.HistoryCount == history && session.Project.After!.GetDocumentSource( InsertionChapter ) == source && session.Project.Citations.Occurrences.IsEmpty
                       && originalPreserved(), "A refused insertion changed the book, the original, the library or the history" );

                await InsertCitation( session, buffer, start, start, items );
                var inside = buffer.Draft.IndexOf( "(Kant,", StringComparison.Ordinal ) + 2;
                Check( await InsertionRefused( () => session.InsertCitationAsync( buffer, inside, inside, CitationPlacement.AtCaret, items, session.Project.Citations, CancellationToken.None ) )
                       && await InsertionRefused( () => session.InsertCitationAsync( buffer, start, start, CitationPlacement.AtCaret, items, library, CancellationToken.None ) ),
                    "A citation was inserted inside another citation or from a library that changed since it was read" );

                var committed = session.Project.After!.GetDocumentSource( InsertionChapter );
                var invalid = committed.Replace( "</em>", "", StringComparison.Ordinal );
                session.UpdateDraft( buffer, invalid );
                Check( await InsertionRefused( () => session.InsertCitationAsync( buffer, start, start, CitationPlacement.AtCaret, items, session.Project.Citations, CancellationToken.None ) )
                       && buffer.Draft == invalid && buffer.Error is not null && session.Project.After!.GetDocumentSource( InsertionChapter ) == committed,
                    "An invalid draft was replaced or committed by a citation" );

                var drafted = committed.Replace( "Appendix", "Edited", StringComparison.Ordinal ).Replace( "linked", "linked draft", StringComparison.Ordinal );
                session.UpdateDraft( buffer, drafted );
                var before = session.HistoryCount;
                await InsertCitation( session, buffer, start, start, [ new( library.Items[ 1 ].Key ) ] );
                Check( session.HistoryCount == before + 2 && session.Project.Citations.Occurrences.Length == 2
                                                          && session.Project.After!.GetDocumentSource( InsertionChapter ).Contains( "linked draft", StringComparison.Ordinal ),
                    "A valid pending draft was not kept as its own step before the citation" );
                await session.UndoAsync( CancellationToken.None );
                Check( session.Project.After!.GetDocumentSource( InsertionChapter ) == drafted && session.Project.Citations.Occurrences.Length == 1,
                    "Undoing the citation did not keep the preceding draft" );
            } );

        // Issue #388 (multi-item clusters; references spanning resources; repeated source and citation numbering; stable occurrence
        // identity): numbering and positions follow the book's reading order across spine resources, a repeated work keeps its number,
        // and a linked citation after the caret keeps resolving to its text.
        await Test( "Add citation numbers clusters in spine reading order, keeps a repeated work's number and shifts a linked citation after the caret",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, "<p id='a'>First (Kant, 1790) claim. Second claim.</p>" ),
                    ( "later.xhtml", "<p>Later claim.</p>" ) );
                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                var keys = session.Project.Citations.Items.Select( record => record.Key ).ToArray();
                var source = buffer.Draft;
                var ( linkStart, linkEnd ) = RangeOf( source, "(Kant", "1790)" );
                await session.LinkExistingCitationAsync( buffer, linkStart, linkEnd, [ new( keys[ 0 ] ) ] );
                var linked = session.Project.Citations.Occurrences.Single();

                var later = session.Open( BookSide.Revision, "later.xhtml" );
                var laterCaret = later.Draft.IndexOf( " claim", StringComparison.Ordinal );
                var ( _, second ) = await InsertCitation( session, later, laterCaret, laterCaret, [ new( keys[ 1 ] ) ] );
                var repeatCaret = later.Draft.IndexOf( "claim.", StringComparison.Ordinal ) + "claim".Length;
                var ( _, repeated ) = await InsertCitation( session, later, repeatCaret, repeatCaret, [ new( keys[ 0 ] ), new( keys[ 2 ] ) ] );
                Check( second.Text == "[2]" && repeated.Text == "[1], [3]",
                    $"Numbers did not follow the reading order of the linked citation and the later resource: {second.Text} / {repeated.Text}" );

                var firstCaret = buffer.Draft.IndexOf( "First", StringComparison.Ordinal );
                var ( _, before ) = await InsertCitation( session, buffer, firstCaret, firstCaret, [ new( keys[ 2 ] ) ] );
                var shifted = session.Project.Citations.Occurrences.Single( occurrence => occurrence.Id == linked.Id );
                var resolved = CitationAnchors.Resolve( session.Project.After!, shifted.Anchor );
                Check( before.Text == "[1]" && shifted.Anchor.Start == linked.Anchor.Start + before.Text.Length
                                            && resolved is { Status: CitationAnchorStatus.Resolved, Start: { } start } && start == shifted.Anchor.Start,
                    "A citation earlier in the spine was not numbered first, or the linked citation after it lost its anchor: " + before.Text + " " + resolved );

                var occurrences = session.Project.Citations.Occurrences;
                Check( occurrences.Length == 4 && occurrences.Select( occurrence => occurrence.Id ).Distinct().Count() == 4
                                               && occurrences.Count( occurrence => occurrence.Ownership == CitationOwnership.Generated ) == 3
                                               && occurrences.Select( occurrence => occurrence.Anchor.ElementId ).Distinct().Count() == 4,
                    "Each citation did not keep its own identity and element" );
            } );

        // Issue #525 (TD-68: one Core owner walks the book's citations in reading order and states how a document outside the spine is
        // treated; Add citation numbering and the generated bibliography use it; a Core test covers a cited document outside the spine
        // and requires the same treatment in both): a citation the reading order leaves out must neither number a new citation nor
        // appear in the bibliography, both must count it, a caret outside the spine is refused instead of creating such a citation, and
        // a citation inside the element of another reads where its text is.
        await Test( "A citation in a document outside the spine is left out and counted alike by Add citation numbering and the generated bibliography",
            async () =>
            {
                const string notes = "notes.xhtml";
                var book = await SpineBook( "outside.epub", [ ( InsertionChapter, Page( InsertionChapter, "<p id='a'>First (Kant, 1790) claim. Second claim.</p>" ) ) ],
                    ( notes, Page( notes, "<p id='n'>Note (Жић, 2024).</p>" ), null ) );
                var session = new EditingSession( new()
                {
                    After = book
                } );
                session.ChangeCitations( session.Project.Citations, InsertionRecords() );
                var buffer = session.Open( BookSide.Revision, InsertionChapter );
                var keys = RecordKeys( session );
                await LinkPrintedKant( session, buffer );
                // The book cannot link text outside the spine, so the citation stands for one a saved project or a spine edit left there.
                var outside = new CitationOccurrence( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( notes, "n", "(Жић, 2024)", 5 ), [ new( keys[ 2 ] ) ] );
                var library = session.Project.Citations with
                {
                    Occurrences = session.Project.Citations.Occurrences.Add( outside )
                };
                Check( CitationAnchors.Resolve( book, outside.Anchor ).Status == CitationAnchorStatus.Missing, "An anchor outside the spine resolved" );

                var order = CitationReadingOrder.Of( library, book );
                var scope = CitationScope.Collect( library, book );
                Check( order.LeftOut == 1 && scope.Unresolved == 1 && order.Occurrences.Select( occurrence => occurrence.Id ).SequenceEqual( scope.Occurrences.Select( occurrence => occurrence.Id ) ) &&
                       order.Occurrences.Single().Anchor.ElementId == "a",
                    "The numbering and the bibliography did not read the same citations in reading order" );
                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                library = CitationStyleCatalog.Choose( library, BundledStyle( IeeeStyleId ) );
                var caret = buffer.Draft.IndexOf( "Second", StringComparison.Ordinal );
                var context = CitationInsertion.Describe( library, book, InsertionChapter, buffer.Draft, caret, caret );
                var bibliography = BibliographyGeneration.Prepare( scope, BundledStyle( IeeeStyleId ), "Literatura" );
                Check( context.Preview( [ new( keys[ 2 ] ) ] ).Text == "[2]" && context.LeftOut == 1 && bibliography.Unresolved == 1 &&
                       bibliography.Entries.Select( entry => entry.ItemId ).SequenceEqual( [ CslItemData.IdOf( keys[ 0 ] ) ] ),
                    "The citation outside the spine numbered the new citation or was listed in the bibliography" );

                var notesBuffer = session.Open( BookSide.Revision, notes );
                var noteCaret = notesBuffer.Draft.IndexOf( "Note", StringComparison.Ordinal );
                var revised = book.GetDocumentSource( notes );
                try
                {
                    await session.InsertCitationAsync( notesBuffer, noteCaret, noteCaret, CitationPlacement.AtCaret, [ new( keys[ 1 ] ) ], session.Project.Citations );
                    Check( false, "A citation was added outside the spine" );
                }
                catch ( InvalidDataException error )
                {
                    SameText( error.Message, ErrorText.CitationOutsideReadingOrder );
                }
                Check( session.Project.After!.GetDocumentSource( notes ) == revised && session.Project.Citations.Occurrences.Length == 1,
                    "A refused citation outside the spine changed the document or the library" );

                // A citation inside the linked citation's element, before its text, reads before it in numbering and bibliography alike.
                var first = buffer.Draft.IndexOf( "First", StringComparison.Ordinal );
                await session.InsertCitationAsync( buffer, first, first, CitationPlacement.AtCaret, [ new( keys[ 1 ] ) ], session.Project.Citations );
                var nested = CitationReadingOrder.Of( session.Project.Citations, session.Project.After! );
                Check( nested.Occurrences.Select( occurrence => occurrence.Ownership ).SequenceEqual( [ CitationOwnership.Generated, CitationOwnership.LinkedExisting ] ) &&
                       CitationScope.Collect( session.Project.Citations, session.Project.After! ).Items.Select( item => item.Id ).SequenceEqual( [ CslItemData.IdOf( keys[ 1 ] ), CslItemData.IdOf( keys[ 0 ] ) ] ),
                    "A citation before the linked text in the same element did not read first" );
                return;

                static string Page( string path, string body ) =>
                    $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>{path}</title></head><body>\n{body}\n</body></html>";
            } );

        // Issue #388 (render Add citation with the saved project citation style and locale from #392; live rendered preview; the
        // inserted text is what Refresh #394 renders): a project that saved a Serbian locale must preview and insert its citations in
        // that locale even where the text around the caret is English, and a refresh right after the adds must find nothing to change.
        await Test( "Add citation previews and inserts in the saved sr-Latn-RS or sr-Cyrl-RS project locale, and a refresh right after it plans no change",
            async () =>
            {
                foreach ( var ( locale, page ) in new[] { ( "sr-Latn-RS", "str. 12" ), ( "sr-Cyrl-RS", "стр. 12" ) } )
                {
                    var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, "<p lang='en'>English claim. Later claim.</p>" ) );
                    UseProjectStyle( session, BundledStyle( CitationStyleCatalog.DefaultId, locale ) );
                    var keys = RecordKeys( session );
                    var caret = buffer.Draft.IndexOf( "English claim", StringComparison.Ordinal ) + "English claim".Length;
                    ImmutableArray<CitationItem> items = [ new( keys[ 0 ], "page", "12" ) ];
                    var context = DescribeInsertion( session, buffer, caret, caret );
                    var ( _, preview ) = await InsertCitation( session, buffer, caret, caret, items );
                    Check( context.Language == locale && preview.Text.Contains( page, StringComparison.Ordinal ) && preview.Findings.IsEmpty &&
                           session.Project.Citations.Occurrences.Single().Anchor.Text == preview.Text &&
                           buffer.Draft.Contains( GeneratedSpan( "bookproof-citation-1", preview ), StringComparison.Ordinal ),
                        $"The citation was not previewed and inserted in the saved {locale} locale: {context.Language} {preview.Text}" );

                    var later = buffer.Draft.IndexOf( "Later claim", StringComparison.Ordinal ) + "Later claim".Length;
                    var ( _, repeated ) = await InsertCitation( session, buffer, later, later, [ new( keys[ 0 ], "page", "14" ), new( keys[ 2 ] ) ] );
                    var refresh = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                    Check( refresh is { Changes.IsEmpty: true, Kept.IsEmpty: true } && refresh.Language == locale && originalPreserved(),
                        $"A refresh right after adding in {locale} planned changes: {string.Join( " | ", refresh.Changes.Select( change => change.Before + " → " + change.After ) )} ({repeated.Text})" );
                }
            } );

        // Issue #388 (inherited language; multi-item clusters; repeated source and citation numbering; the inserted text is what Refresh
        // #394 renders): without a saved locale a citation renders in the language inherited where it stands, and Refresh renders each
        // citation in that same language with the whole book as context, so the next refresh never rewrites an added citation, also
        // one in another language or one whose year suffix the book's other work by the same author makes necessary.
        await Test( "A refresh right after Add citation plans no change for the added citation in its inherited language, also when a year suffix disambiguates it",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, "<p lang='sr-Latn'>First claim. Second claim.</p>" ),
                    ( RefreshLater, "<p lang='en'>Later claim.</p>" ) );
                var library = session.Project.Citations;
                session.ChangeCitations( library,
                    library with
                    {
                        Items = library.Items.Add( InsertionRecord( "petrovic-slog", "Petrović", "2020", "Slog" ) )
                    } );
                var keys = RecordKeys( session );

                var serbian = await CiteClusterAfter( session, buffer, "First claim", [ new( keys[ 1 ], "page", "12" ) ] );
                var english = await CiteClusterAfter( session, session.Open( BookSide.Revision, RefreshLater ), "Later claim", [ new( keys[ 1 ], "page", "3" ) ] );
                Check( serbian.Text.Contains( "str. 12", StringComparison.Ordinal ) && english.Text.Contains( "p. 3", StringComparison.Ordinal ) &&
                       CitationRefresh.Prepare( session.Project.Citations, session.Project.After! ).Changes.IsEmpty,
                    $"Citations in two inherited languages were not rendered as Refresh renders them: {serbian.Text} / {english.Text}" );

                var disambiguated = await CiteAfter( session, buffer, "Second claim", keys[ 3 ] );
                var added = session.Project.Citations.Occurrences[ ^ 1 ].Anchor.ElementId;
                var refresh = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                Check( disambiguated.Text.Contains( "2020a", StringComparison.Ordinal ) && refresh.Changes.Length == 2 &&
                       refresh.Changes.All( change => change.ElementId != added && change.After.Contains( "2020b", StringComparison.Ordinal ) ),
                    $"The refresh after a disambiguated add did not rewrite only the earlier citations: {disambiguated.Text} / " +
                    string.Join( " | ", refresh.Changes.Select( change => change.ElementId + ": " + change.After ) ) );
            } );
    }
}
