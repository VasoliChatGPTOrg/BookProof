using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.References.Tests;

// #659. Use the same EPUB note targets as the navigation panel without linking its controls.
internal sealed partial class ReferenceSuite
{
    /// <summary>The note reference a citation in a note style receives at its place, as Insert footnote writes one.</summary>
    private static string CitationNoteReference( int number, string label ) =>
        $"<a xmlns:epub=\"{XmlNamespaces.Epub}\" id=\"bookproof-ref-{number}\" href=\"#bookproof-note-{number}\" epub:type=\"noteref\" role=\"doc-noteref\">{label}</a>";

    /// <summary>The footnote that holds the generated citation's element, with the backlink to its reference.</summary>
    private static string CitationFootnote( int number, int citation, string xhtml ) =>
        CitationFootnoteStart( number, citation ) + $"{xhtml}</span></p><a href=\"#bookproof-ref-{number}\" epub:type=\"backlink\" role=\"doc-backlink\">↩</a></aside>";

    /// <summary>The start of that footnote, up to the citation's rendering.</summary>
    private static string CitationFootnoteStart( int number, int citation ) =>
        $"<aside xmlns:epub=\"{XmlNamespaces.Epub}\" id=\"bookproof-note-{number}\" epub:type=\"footnote\" role=\"doc-footnote\"><p><span id=\"bookproof-citation-{citation}\">";

    private static CitationStyleChoice NoteFixtureStyle() => new( CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( CslNoteStyleFixture ) ), null );

    private static string RevisionSource( EditingSession session, string path ) => session.Project.After!.GetDocumentSource( path );

    /// <summary>Applies the refresh as prepared now and checks that a second refresh finds nothing to change.</summary>
    private static async Task<CitationRefreshPlan> ApplyRefresh( EditingSession session )
    {
        var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
        await session.RefreshCitationsAsync( plan );
        Check( CitationRefresh.Prepare( session.Project.Citations, session.Project.After! ).Changes.IsEmpty, "A second refresh found changes after the first" );
        return plan;
    }

    private async Task CitationNoteChecks()
    {
        // Issue #394 (Opus checkpoint remainder: move note-style citations into footnotes; recompute generated citations in reading order;
        // idempotence; undo) with #388 (footnote citations; commit at exact caret; undo restores exact prior markup and citation state):
        // in Chicago notes the citation must become a linked EPUB footnote rather than inline text, and Add and Refresh must agree, so a
        // refresh right after an add plans nothing.
        await Test( "Add citation in Chicago notes writes a linked footnote at the caret that a refresh leaves as it is, and one Undo removes it",
            async () =>
            {
                var ( session, buffer, originalPreserved, keys ) = await RefreshSession( BundledStyle( ChicagoNotesStyleId ), "<p lang='sr-Latn'>One. Two.</p>", "<p>Three.</p>" );
                var ( source, library, history ) = ( buffer.Draft, session.Project.Citations, session.HistoryCount );
                var caret = source.IndexOf( "One", StringComparison.Ordinal ) + "One".Length;

                var ( result, preview ) = await InsertCitation( session, buffer, caret, caret, [ new( keys[ 0 ] ) ] );
                var reference = CitationNoteReference( 1, "1" );
                var expected = source.Insert( caret, reference );
                expected = expected.Insert( expected.IndexOf( "</body>", StringComparison.Ordinal ), CitationFootnote( 1, 1, preview.Xhtml ) );
                Check( RevisionSource( session, InsertionChapter ) == expected && result == new SourceStructureResult( expected, caret + reference.Length, caret + reference.Length ),
                    "The citation did not become a linked footnote with its reference at the caret: " + RevisionSource( session, InsertionChapter ) );
                var occurrence = session.Project.Citations.Occurrences.Single();
                Check( IsFirstGeneratedCitation( session, occurrence, preview.Text ) && session.HistoryCount == history + 1,
                    "The generated citation in the footnote was not recorded with its anchor in one step" );
                var note = BookNotes.Read( session.Project.After! ).Single();
                Check( note is { Kind: NoteKind.Footnote, Label: "1", ReferencePath: InsertionChapter, ReferenceId: "bookproof-ref-1", NotePath: InsertionChapter, NoteId: "bookproof-note-1", Problem: NoteProblem.None } &&
                       note.Text.Contains( preview.Text, StringComparison.Ordinal ),
                    "The book's notes do not list the citation's footnote as linked from its reference: " + note );
                var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                Check( plan.Changes.IsEmpty && plan.Kept.IsEmpty, "A refresh right after the add planned changes: " + string.Join( " | ", plan.Changes ) );

                // A citation added before it gets note 1 and a footnote before the first one's; the first keeps its label until Refresh.
                var start = source.IndexOf( "One", StringComparison.Ordinal );
                var ( _, earlier ) = await InsertCitation( session, buffer, start, start, [ new( keys[ 0 ] ) ] );
                var added = RevisionSource( session, InsertionChapter );
                Check( added.Contains( CitationNoteReference( 2, "1" ) + "One" + CitationNoteReference( 1, "1" ), StringComparison.Ordinal ) &&
                       added.Contains( CitationFootnote( 2, 2, earlier.Xhtml ) + CitationFootnote( 1, 1, preview.Xhtml ), StringComparison.Ordinal ),
                    "The earlier citation's footnote was not placed before the later one's: " + added );
                var renumbering = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                Check( renumbering.Changes.Select( change => ( change.Target, change.ElementId, change.Position ) )
                           .SequenceEqual( [ ( CitationRefreshTarget.Citation, "bookproof-citation-1", 2 ), ( CitationRefreshTarget.NoteNumber, "bookproof-citation-1", 2 ) ] ) &&
                       renumbering.Changes[ 1 ] is { Before: "1", After: "2" } && renumbering.Changes[ 0 ].After != preview.Text,
                    "The refresh did not renumber the later note and render its subsequent form: " + string.Join( " | ", renumbering.Changes ) );

                // An invalid draft of another document is kept and refuses the add; nothing changes.
                var later = session.Open( BookSide.Revision, RefreshLater );
                session.UpdateDraft( later, "<html><p>" );
                Check( await InsertionRefused( () => InsertCitation( session, buffer, caret, caret, [ new( keys[ 1 ] ) ] ) ) && later is { Draft: "<html><p>", Error: not null } &&
                       RevisionSource( session, InsertionChapter ) == added,
                    "An invalid draft was replaced or the add went ahead" );
                later.Discard();

                await session.UndoAsync();
                await session.UndoAsync();
                Check( RevisionSource( session, InsertionChapter ) == source && session.Project.Citations.HasSameContent( library ) && originalPreserved(),
                    "Undo did not remove each footnote, reference and citation in one step, or the original changed" );
            } );

        // Issue #394 (recompute generated citations in reading order using CSL; numbering changes; idempotence; undo) with the #391
        // position support: a refresh after another add renumbers the note references of the notes after it and turns the following
        // ibid into its subsequent form, in footnotes of two documents, as one Undo step.
        await Test( "Refresh after another add renumbers the following notes and replaces ibid in a footnote, then undoes in one step",
            async () =>
            {
                var ( session, buffer, originalPreserved, keys ) = await RefreshSession( NoteFixtureStyle(), "<p>One. Two.</p>", "<p>Three.</p>" );
                var later = session.Open( BookSide.Revision, RefreshLater );
                await CiteAfter( session, buffer, "One", keys[ 1 ] );
                var ibid = await CiteAfter( session, later, "Three", keys[ 1 ] );
                Check( ibid.Text == "Ibid." && RevisionSource( session, RefreshLater ).Contains( "Three" + CitationNoteReference( 2, "2" ), StringComparison.Ordinal ),
                    "The second citation of the work was not an ibid note numbered 2: " + RevisionSource( session, RefreshLater ) );
                await CiteAfter( session, buffer, "Two", keys[ 2 ] );
                var ( library, sources, history ) = ( session.Project.Citations, DocumentSources( session.Project.After! ), session.HistoryCount );

                var plan = await ApplyRefresh( session );
                Check( plan.Changes is [ { Target: CitationRefreshTarget.Citation, Path: RefreshLater, Position: 3, Before: "Ibid.", After: var after }, _ ] &&
                       after.StartsWith( "Petrović", StringComparison.Ordinal ) &&
                       plan.Changes[ 1 ] == new CitationRefreshChange( CitationRefreshTarget.NoteNumber, RefreshLater, "bookproof-citation-2", 3, "2", "3" ) &&
                       plan.Paths.SequenceEqual( [ RefreshLater ] ),
                    "The ibid note was not previewed with its subsequent form and new number: " + string.Join( " | ", plan.Changes ) );
                var refreshed = RevisionSource( session, RefreshLater );
                Check( refreshed.Contains( "Three" + CitationNoteReference( 2, "3" ), StringComparison.Ordinal ) &&
                       refreshed.Contains( CitationFootnote( 2, 2, plan.Changes[ 0 ].After ), StringComparison.Ordinal ) &&
                       session.Project.Citations.Occurrences.Single( occurrence => occurrence.Anchor.Path == RefreshLater ).Anchor.Text == plan.Changes[ 0 ].After &&
                       session.HistoryCount == history + 1 && originalPreserved(),
                    "The refresh did not renumber the reference and rewrite the footnote in one step: " + refreshed );

                await session.UndoAsync();
                Check( SameSources( session.Project.After!, sources ) && session.Project.Citations.HasSameContent( library ), "Undo did not restore the notes and the library in one step" );
            } );

        // Issue #394 (preserve manual literal text and warn on manual edits instead of silently overwriting; numbering changes): a footnote
        // the author edited keeps its text and is reported, while its note reference still takes its number in reading order.
        await Test( "Refresh keeps a footnote citation edited by hand and reports it while renumbering its note reference",
            async () =>
            {
                var ( session, buffer, _, keys ) = await RefreshSession( NoteFixtureStyle(), "<p>One. Two.</p>", "<p>Three.</p>" );
                await CiteAfter( session, buffer, "One", keys[ 0 ] );
                await CiteAfter( session, buffer, "Two", keys[ 1 ] );
                var edited = buffer.Draft.IndexOf( "</span>", buffer.Draft.IndexOf( "id=\"bookproof-citation-2\"", StringComparison.Ordinal ), StringComparison.Ordinal );
                session.UpdateDraft( buffer, buffer.Draft.Insert( edited, " (ed.)" ) );
                await session.ApplyDraftsAsync();
                await CiteAfter( session, buffer, "<p>", keys[ 2 ] );

                var plan = await ApplyRefresh( session );
                var kept = plan.Kept.Single();
                Check( plan.Changes.SequenceEqual( [ new CitationRefreshChange( CitationRefreshTarget.NoteNumber, InsertionChapter, "bookproof-citation-1", 2, "1", "2" ),
                    new CitationRefreshChange( CitationRefreshTarget.NoteNumber, InsertionChapter, "bookproof-citation-2", 3, "2", "3" ) ] ) &&
                       kept is { Reason: CitationRefreshKeptReason.ManualEdit, ElementId: "bookproof-citation-2" } && kept.Text.EndsWith( " (ed.)", StringComparison.Ordinal ),
                    "The edited footnote was rewritten or not reported, or the references were not renumbered: " + string.Join( " | ", plan.Changes ) );
                var refreshed = RevisionSource( session, InsertionChapter );
                Check( refreshed.Contains( "Two" + CitationNoteReference( 2, "3" ), StringComparison.Ordinal ) && refreshed.Contains( "2020. (ed.)</span>", StringComparison.Ordinal ),
                    "The edited footnote lost its text or its reference kept the old number: " + refreshed );
            } );

        // Issue #394 (recompute generated citations using CSL after a style change; commit all affected XHTML and project metadata
        // atomically; idempotence) with #392 (citation text changes when Refresh applies the style): changing to a note style moves the
        // generated citations into linked footnotes, and back to an in-text style returns exactly the earlier markup.
        await Test( "Refresh moves generated citations into footnotes for a note style and back into the text, as written before, for an in-text style",
            async () =>
            {
                var ( session, buffer, originalPreserved, keys ) = await IeeeRefreshSession( "<p id='a'>First claim. Second claim.</p>" );
                await CiteAfter( session, buffer, "First", keys[ 0 ] );
                await CiteAfter( session, buffer, "Second", keys[ 1 ] );
                var ( inline, library ) = ( RevisionSource( session, InsertionChapter ), session.Project.Citations );

                UseProjectStyle( session, NoteFixtureStyle() );
                var into = await ApplyRefresh( session );
                Check( into.Changes.Select( change => ( change.Target, change.Position, change.Before ) )
                        .SequenceEqual( [ ( CitationRefreshTarget.MovedIntoNote, 1, "[1]" ), ( CitationRefreshTarget.MovedIntoNote, 2, "[2]" ) ] ),
                    "The move into footnotes was not previewed for each citation: " + string.Join( " | ", into.Changes ) );
                var noted = RevisionSource( session, InsertionChapter );
                Check( noted.Contains( "First" + CitationNoteReference( 1, "1" ) + " claim. Second" + CitationNoteReference( 2, "2" ), StringComparison.Ordinal ) &&
                       noted.IndexOf( CitationFootnoteStart( 1, 1 ), StringComparison.Ordinal ) is > 0 and var first &&
                       noted.IndexOf( CitationFootnoteStart( 2, 2 ), StringComparison.Ordinal ) > first && noted.EndsWith( "</aside></body></html>", StringComparison.Ordinal ) &&
                       BookNotes.Read( session.Project.After! ).Count( note => note.Problem == NoteProblem.None ) == 2 &&
                       session.Project.Citations.Occurrences.All( occurrence => CitationAnchors.Resolve( session.Project.After!, occurrence.Anchor ).Status == CitationAnchorStatus.Resolved ),
                    "The citations were not moved into linked footnotes in reading order: " + noted );

                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                var back = await ApplyRefresh( session );
                Check( back.Changes.All( change => change.Target == CitationRefreshTarget.MovedIntoText ) && back.Changes.Length == 2 &&
                       RevisionSource( session, InsertionChapter ) == inline &&
                       session.Project.Citations.Occurrences.Select( occurrence => occurrence.Anchor ).SequenceEqual( library.Occurrences.Select( occurrence => occurrence.Anchor ) ) &&
                       originalPreserved(),
                    "Returning to an in-text style did not restore the citations in the text as written before: " + RevisionSource( session, InsertionChapter ) );
            } );

        // Issue #394 (mutations are validated atomic transactions; no silent mutation) with #388 (keep XHTML valid; the profile check):
        // a profile that does not allow the note markup refuses a citation in a note style, and a refresh that would move citations into
        // footnotes, instead of writing unapproved markup.
        await Test( "Add citation and Refresh in a note style are refused when the validation profile does not allow the footnote markup",
            async () =>
            {
                ( string, string )[] chapters = [ ( InsertionChapter, "<p>One. Two.</p>" ) ];
                var session = new EditingSession( new()
                {
                    Before = await ChapterBook( chapters ),
                    After = await ChapterBook( chapters ),
                    Profile = new()
                    {
                        AllowedElements = new ValidationProfile().AllowedElements.Where( tag => tag != HtmlTags.Aside ).ToHashSet( StringComparer.Ordinal )
                    }
                } );
                session.ChangeCitations( session.Project.Citations, InsertionRecords() );
                UseProjectStyle( session, BundledStyle( IeeeStyleId ) );
                var buffer = session.Open( BookSide.Revision, InsertionChapter );
                var keys = RecordKeys( session );
                await CiteAfter( session, buffer, "One", keys[ 0 ] );
                UseProjectStyle( session, NoteFixtureStyle() );
                var ( source, history, library ) = ( buffer.Draft, session.HistoryCount, session.Project.Citations );

                var caret = source.IndexOf( "Two", StringComparison.Ordinal ) + "Two".Length;
                try
                {
                    await session.InsertCitationAsync( buffer, caret, caret, CitationPlacement.AtCaret, [ new( keys[ 1 ] ) ], library );
                    Check( false, "The citation was inserted with markup the profile does not allow" );
                }
                catch ( InvalidDataException error )
                {
                    SameText( error.Message, ReferenceUiText.ActiveProfileDisallowsCitationNote );
                }
                var plan = CitationRefresh.Prepare( library, session.Project.After! );
                Check( plan.Changes.Single().Target == CitationRefreshTarget.MovedIntoNote && session.CitationRefreshRefusal( plan ) == ReferenceUiText.ActiveProfileDisallowsCitationNote,
                    "A refresh into footnotes the profile does not allow was not refused with its reason" );
                await RefreshRefused( () => session.RefreshCitationsAsync( plan ), ReferenceUiText.ActiveProfileDisallowsCitationNote );
                Check( RevisionSource( session, InsertionChapter ) == source && session.HistoryCount == history && ReferenceEquals( session.Project.Citations, library ),
                    "A refused citation or refresh changed the book, the history or the library" );
            } );
    }
}
