using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string RefreshLater = "later.xhtml";

    /// <summary>Sets the project style, as Citation style (#392) does, so Add citation and Refresh render with it.</summary>
    private static void UseProjectStyle( EditingSession session, CitationStyleChoice choice ) =>
        session.ChangeCitations( session.Project.Citations, CitationStyleCatalog.Choose( session.Project.Citations, choice ) );

    private static CslStyle ProjectStyle( EditingSession session ) => CitationStyles.For( session.Project.Citations );

    /// <summary>
    /// The insertion session of the first chapter with <paramref name="first"/> and the later one with <paramref name="later"/>, with the
    /// project style set to <paramref name="choice"/>, and the records' keys.
    /// </summary>
    private static async Task<( EditingSession Session, SourceBuffer Buffer, Func<bool> OriginalPreserved, BibliographicKey[] Keys )> RefreshSession(
        CitationStyleChoice choice, string first, string later )
    {
        var ( session, buffer, originalPreserved ) = await CitationInsertionSession( ( InsertionChapter, first ), ( RefreshLater, later ) ).ConfigureAwait( false );
        UseProjectStyle( session, choice );
        return ( session, buffer, originalPreserved, RecordKeys( session ) );
    }

    /// <summary>The refresh session in IEEE, whose numbers show reordering, with a plain later chapter.</summary>
    private static Task<( EditingSession Session, SourceBuffer Buffer, Func<bool> OriginalPreserved, BibliographicKey[] Keys )> IeeeRefreshSession( string first ) =>
        RefreshSession( BundledStyle( IeeeStyleId ), first, "<p>Later claim.</p>" );

    /// <summary>Adds a generated citation of the records at the first place the marker text ends, in the project style.</summary>
    private static async Task<CitationPreview> CiteAfter( EditingSession session, SourceBuffer buffer, string marker, params BibliographicKey[] keys )
    {
        var caret = buffer.Draft.IndexOf( marker, StringComparison.Ordinal ) + marker.Length;
        var ( _, preview ) = await InsertCitation( session, buffer, caret, caret, [ .. keys.Select( key => new CitationItem( key ) ) ], style: ProjectStyle( session ) ).ConfigureAwait( false );
        return preview;
    }

    /// <summary>Inserts the generated bibliography at the end of the document's body and applies it as a draft edit.</summary>
    private static async Task InsertRefreshBibliography( EditingSession session, SourceBuffer buffer )
    {
        var library = session.Project.Citations;
        var bibliography = BibliographyGeneration.Prepare( CitationScope.Collect( library, session.Project.After! ), CitationStyles.Choice( library ), "Literatura" );
        var caret = buffer.Draft.IndexOf( "</body>", StringComparison.Ordinal );
        session.UpdateDraft( buffer, BibliographyGeneration.Insert( buffer.Draft, caret, caret, bibliography ).Text );
        await session.ApplyDraftsAsync().ConfigureAwait( false );
    }

    private static Dictionary<string, string> DocumentSources( Book book ) => book.Documents.ToDictionary( document => document.Path, document => book.GetDocumentSource( document.Path ) );

    private static bool SameSources( Book book, Dictionary<string, string> sources ) => sources.All( entry => book.GetDocumentSource( entry.Key ) == entry.Value );

    private static async Task RefreshRefused( Func<Task> refresh, string expectedMessage )
    {
        try
        {
            await refresh().ConfigureAwait( false );
        }
        catch ( BookOperationRefusedException error )
        {
            SameText( error.Message, expectedMessage );
            return;
        }
        Check( false, "The refresh should have been refused: " + expectedMessage );
    }

    private async Task CitationRefreshChecks()
    {
        // Issue #394 (recompute generated citations and bibliography in reading order using CSL; preview affected occurrences; preserve
        // linked-existing literal text; numbering changes; deleted item; idempotence; undo; commit all affected XHTML and project
        // metadata atomically): a citation added earlier in the book renumbers the generated citation and the generated bibliography
        // after it, which Refresh previews with their location and applies, once and as one Undo step, without touching linked text.
        await Test( "Refresh renumbers a generated citation and the generated bibliography after an earlier insert, keeps linked text, repeats nothing and undoes in one step",
            async () =>
            {
                var ( session, buffer, originalPreserved, keys ) = await IeeeRefreshSession( "<p id='a'>First (Kant, 1790) claim.</p>" ).ConfigureAwait( false );
                await LinkPrintedKant( session, buffer ).ConfigureAwait( false );
                var later = session.Open( BookSide.Revision, RefreshLater );
                var petrovic = await CiteAfter( session, later, "Later", keys[ 1 ] ).ConfigureAwait( false );
                await InsertRefreshBibliography( session, later ).ConfigureAwait( false );
                var zic = await CiteAfter( session, buffer, "First", keys[ 2 ] ).ConfigureAwait( false );
                Check( petrovic.Text == "[2]" && zic.Text == "[1]", $"Add citation did not number the citations where they were added: {petrovic.Text} / {zic.Text}" );

                var ( history, library, revision ) = ( session.HistoryCount, session.Project.Citations, session.Project.After! );
                var sources = DocumentSources( revision );
                var plan = CitationRefresh.Prepare( library, revision );
                Check( session.HistoryCount == history && ReferenceEquals( session.Project.Citations, library ) && SameSources( revision, sources ),
                    "Previewing the refresh changed the book, the library or the history" );
                var generated = library.Occurrences.Single( occurrence => occurrence.Items[ 0 ].Key == keys[ 1 ] );
                var citation = plan.Changes.Single( change => change.Target == CitationRefreshTarget.Citation );
                Check( citation == new CitationRefreshChange( CitationRefreshTarget.Citation, RefreshLater, generated.Anchor.ElementId, 3, "[2]", "[3]" ),
                    "The renumbered citation was not previewed with its location: " + citation );
                var entries = plan.Changes.Where( change => change.Target == CitationRefreshTarget.BibliographyEntry ).ToArray();
                // Each entry in order: the number it had (none for the added one), the number it gets and the author it names.
                ( string Before, string After, string Author )[] renumbered = [ ( "", "[1]", "Жић" ), ( "[1]", "[2]", "Kant" ), ( "[2]", "[3]", "Petrović" ) ];
                Check( entries.Length == renumbered.Length && entries.Zip( renumbered, ( entry, expected ) => ( entry, expected ) ).Select( ( pair, index ) =>
                            pair.entry.Position == index + 1 && pair.entry.Path == RefreshLater && pair.entry.After.StartsWith( pair.expected.After, StringComparison.Ordinal ) &&
                            pair.entry.After.Contains( pair.expected.Author, StringComparison.Ordinal ) &&
                            ( pair.expected.Before.Length == 0 ? pair.entry.Before.Length == 0 : pair.entry.Before.StartsWith( pair.expected.Before, StringComparison.Ordinal ) ) )
                        .All( matches => matches ),
                    "The bibliography's added and renumbered entries were not previewed: " + string.Join( " | ", entries.Select( entry => entry.Before + " → " + entry.After ) ) );
                Check( plan.Kept.Single() == new CitationRefreshKept( CitationRefreshKeptReason.LinkedText, InsertionChapter, "a", "(Kant, 1790)", "[2]" ) && plan.LeftOut == 0,
                    "The linked printed citation was not kept as written and reported" );

                await session.RefreshCitationsAsync( plan ).ConfigureAwait( false );
                var refreshed = session.Project.After!.GetDocumentSource( RefreshLater );
                var updated = session.Project.Citations.Occurrences.Single( occurrence => occurrence.Id == generated.Id );
                Check( plan.Paths.SequenceEqual( [ RefreshLater ] ) && refreshed.Contains( $"<span id=\"{generated.Anchor.ElementId}\">[3]</span>", StringComparison.Ordinal ) &&
                       refreshed.IndexOf( "Жић", StringComparison.Ordinal ) < refreshed.IndexOf( "Kant", StringComparison.Ordinal ) &&
                       session.Project.After!.GetDocumentSource( InsertionChapter ) == sources[ InsertionChapter ],
                    "The refresh did not rewrite exactly the stale citation and bibliography: " + refreshed );
                Check( updated.Anchor == generated.Anchor with
                {
                    Text = "[3]"
                } && CitationAnchors.Resolve( session.Project.After!, updated.Anchor ).Status == CitationAnchorStatus.Resolved &&
                       session.Project.Citations.Occurrences.Where( occurrence => occurrence.Id != generated.Id ).SequenceEqual( library.Occurrences.Where( occurrence => occurrence.Id != generated.Id ) ) &&
                       session.HistoryCount == history + 1 && originalPreserved(),
                    "The library, the history or the original did not record one atomic refresh" );
                Check( CitationRefresh.Prepare( session.Project.Citations, session.Project.After! ).Changes.IsEmpty, "A second refresh found changes after the first" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( SameSources( session.Project.After!, sources ) && session.Project.Citations.HasSameContent( library ), "Undo did not restore the book and the library in one step" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( RefreshLater ) == refreshed, "Redo did not restore the refresh" );

                // Unlinking the first citation leaves its text in the book and renumbers the rest; its record leaves the bibliography.
                var zicCitation = session.Project.Citations.Occurrences.Single( occurrence => occurrence.Items[ 0 ].Key == keys[ 2 ] );
                session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    Occurrences = session.Project.Citations.Occurrences.Remove( zicCitation )
                } );
                var removal = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                Check( removal.Changes.Any( change => change is { Target: CitationRefreshTarget.Citation, Before: "[3]", After: "[2]" } ) &&
                       removal.Changes.Any( change => change is { Target: CitationRefreshTarget.BibliographyEntry, After.Length: 0 } && change.Before.Contains( "Жић", StringComparison.Ordinal ) ) &&
                       removal.Kept.Single().Rendered == "[1]",
                    "Removing a citation did not renumber the others and remove its entry" );
            } ).ConfigureAwait( false );

        // Issue #394 (recompute generated citations in reading order using CSL; numbering changes; preserve linked-existing literal text):
        // a later citation of another work by the same author and year gives the earlier generated citation its year suffix (in the
        // style's bibliography order, so the second title is b), and the linked citation after it in the same paragraph keeps naming its
        // own text.
        await Test( "Refresh adds the year suffix a later citation calls for and shifts the anchor of linked text after the rewritten citation",
            async () =>
            {
                var ( session, buffer, _ ) = await CitationInsertionSession( ( InsertionChapter, "<p id='a'>First claim. Then (Kant, 1790) said.</p>" ) ).ConfigureAwait( false );
                var second = new BibliographicItem( new( "bibtex", "works.bib", "kant-b" ), new()
                {
                    Type = "book",
                    Title = "Zweite Schrift",
                    Date = "1790",
                    Creators = [ new( "author", "Kant", "A." ) ]
                } );
                session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    Items = session.Project.Citations.Items.Add( second )
                } );
                var generated = await CiteAfter( session, buffer, "First", second.Key ).ConfigureAwait( false );
                var linkStart = buffer.Draft.IndexOf( "Then (", StringComparison.Ordinal ) + "Then ".Length;
                await session.LinkExistingCitationAsync( buffer, linkStart, buffer.Draft.IndexOf( " said", StringComparison.Ordinal ),
                    [ new( session.Project.Citations.Items[ 0 ].Key ) ] ).ConfigureAwait( false );
                var linked = session.Project.Citations.Occurrences.Single( occurrence => occurrence.Ownership == CitationOwnership.LinkedExisting );

                var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                var change = plan.Changes.Single();
                Check( generated.Text == "(Kant, 1790)" && change is { Target: CitationRefreshTarget.Citation, Position: 1, Before: "(Kant, 1790)", After: "(Kant, 1790b)" } &&
                       plan.Kept.Single() is { Reason: CitationRefreshKeptReason.LinkedText, Text: "(Kant, 1790)", Rendered: "(Kant, 1790a)" },
                    "The year suffix was not previewed for the generated citation alone: " + change );
                await session.RefreshCitationsAsync( plan ).ConfigureAwait( false );
                var moved = session.Project.Citations.Occurrences.Single( occurrence => occurrence.Id == linked.Id );
                var resolved = CitationAnchors.Resolve( session.Project.After!, moved.Anchor );
                Check( moved.Anchor == linked.Anchor with
                {
                    Start = linked.Anchor.Start + 1
                } && resolved is { Status: CitationAnchorStatus.Resolved, Start: { } start } && start == moved.Anchor.Start &&
                       session.Project.After!.GetDocumentSource( InsertionChapter ).Contains( "Then (Kant, 1790) said", StringComparison.Ordinal ),
                    "The linked citation after the rewritten one lost its exact anchor or its text: " + moved.Anchor );
            } ).ConfigureAwait( false );

        // Issue #394 (recompute generated citations in reading order using CSL; numbering changes) with the #391 position support: in a
        // note style a citation added between two citations of one work turns the second from ibid into a short subsequent form.
        await Test( "Refresh turns an ibid citation into its subsequent form when another citation is added between it and its predecessor in a note style",
            async () =>
            {
                var ( session, buffer, _, keys ) = await RefreshSession( new( CitationStyleCatalog.Import( Encoding.UTF8.GetBytes( CslNoteStyleFixture ) ), null ),
                    "<p>One. Two.</p>", "<p>Three.</p>" ).ConfigureAwait( false );
                await CiteAfter( session, buffer, "One", keys[ 1 ] ).ConfigureAwait( false );
                var ibid = await CiteAfter( session, session.Open( BookSide.Revision, RefreshLater ), "Three", keys[ 1 ] ).ConfigureAwait( false );
                await CiteAfter( session, buffer, "Two", keys[ 2 ] ).ConfigureAwait( false );

                var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                var change = plan.Changes.Single();
                Check( ibid.Text == "Ibid." && change is { Path: RefreshLater, Position: 3, Before: "Ibid." } && change.After.StartsWith( "Petrović", StringComparison.Ordinal ) &&
                       plan.Kept.IsEmpty,
                    "The ibid citation was not previewed in its subsequent form: " + change );
            } ).ConfigureAwait( false );

        // Issue #394 (preserve linked-existing/manual literal text and warn on manual edits instead of silently overwriting; stale-source
        // guard; invalid drafts; cancellation; queries/preview/cancel leave dirty/history unchanged; interrupted refresh): an edited
        // generated citation is kept and reported, and a refresh whose book, library or drafts changed, or that is cancelled, changes
        // nothing, while a valid draft of another document is kept as its own step.
        await Test( "Refresh keeps an edited generated citation and refuses a stale book or library, an invalid or pending draft, cancellation and an empty book",
            async () =>
            {
                var ( session, buffer, originalPreserved, keys ) = await IeeeRefreshSession( "<p id='a'>First claim. Second claim.</p>" ).ConfigureAwait( false );
                await RefreshRefused( () => Task.FromResult( CitationRefresh.Prepare( session.Project.Citations, session.Project.After! ) ), ErrorText.CitationRefreshHasNothing ).ConfigureAwait( false );
                await CiteAfter( session, buffer, "First", keys[ 0 ] ).ConfigureAwait( false );
                await CiteAfter( session, buffer, "Second", keys[ 1 ] ).ConfigureAwait( false );
                await CiteAfter( session, buffer, "<p id='a'>", keys[ 2 ] ).ConfigureAwait( false );
                session.UpdateDraft( buffer, buffer.Draft.Replace( ">[2]</span>", ">[2], ed.</span>", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );

                var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                Check( plan.Changes.Single() is { Target: CitationRefreshTarget.Citation, Before: "[1]", After: "[2]", Position: 2 } &&
                       plan.Kept.Single() is { Reason: CitationRefreshKeptReason.ManualEdit, Text: "[2], ed.", Rendered: "[3]" },
                    "The edited generated citation was rewritten or not reported" );
                var ( history, library, sources ) = ( session.HistoryCount, session.Project.Citations, DocumentSources( session.Project.After! ) );

                using var cancelled = new CancellationTokenSource();
                await cancelled.CancelAsync().ConfigureAwait( false );
                Canceled( () => CitationRefresh.Prepare( library, session.Project.After!, cancelled.Token ) );
                Check( await InsertionRefused( () => session.RefreshCitationsAsync( plan, cancelled.Token ) ).ConfigureAwait( false ) && Unchanged(), "A cancelled refresh changed the book" );

                var later = session.Open( BookSide.Revision, RefreshLater );
                session.UpdateDraft( later, "<html><p>" );
                await RefreshRefused( () => session.RefreshCitationsAsync( plan ), ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, RefreshLater ) ).ConfigureAwait( false );
                Check( later is { Draft: "<html><p>", Error: not null } && Unchanged(), "An invalid draft was replaced or the book changed" );
                later.Discard();
                session.UpdateDraft( buffer, buffer.Draft.Replace( "Second", "Next", StringComparison.Ordinal ) );
                await RefreshRefused( () => session.RefreshCitationsAsync( plan ), ErrorText.Format( ErrorText.CitationRefreshDraftPending, InsertionChapter ) ).ConfigureAwait( false );
                Check( buffer.Draft.Contains( "Next", StringComparison.Ordinal ) && Unchanged(), "A pending draft of a rewritten document was lost or committed" );
                buffer.Discard();

                // A valid draft of a document the refresh does not rewrite becomes its own preceding step.
                session.UpdateDraft( later, later.Draft.Replace( "Later", "Afterwards", StringComparison.Ordinal ) );
                await session.RefreshCitationsAsync( plan ).ConfigureAwait( false );
                Check( session.HistoryCount == history + 2 && session.Project.After!.GetDocumentSource( RefreshLater ).Contains( "Afterwards", StringComparison.Ordinal ) &&
                       plan.Paths.SequenceEqual( [ InsertionChapter ] ) && session.Project.After!.GetDocumentSource( InsertionChapter ) != sources[ InsertionChapter ] &&
                       CitationRefresh.Prepare( session.Project.Citations, session.Project.After! ).Changes.IsEmpty,
                    "The refresh did not keep the other draft as its own step" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( InsertionChapter ) == sources[ InsertionChapter ] &&
                       session.Project.After!.GetDocumentSource( RefreshLater ).Contains( "Afterwards", StringComparison.Ordinal ) && session.Project.Citations.HasSameContent( library ),
                    "Undoing the refresh did not keep the preceding draft" );

                var stale = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                session.UpdateDraft( later, later.Draft.Replace( "Afterwards", "Then", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                await RefreshRefused( () => session.RefreshCitationsAsync( stale ), ErrorText.CitationRefreshOutOfDate ).ConfigureAwait( false );
                var current = CitationRefresh.Prepare( session.Project.Citations, session.Project.After! );
                session.ChangeCitations( session.Project.Citations, session.Project.Citations with
                {
                    StyleLocale = "sr-Latn-RS"
                } );
                await RefreshRefused( () => session.RefreshCitationsAsync( current ), ErrorText.CitationLibraryChanged ).ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( InsertionChapter ) == sources[ InsertionChapter ] && originalPreserved(),
                    "A refused stale refresh changed the chapter or the original" );
                return;

                bool Unchanged() => session.HistoryCount == history && ReferenceEquals( session.Project.Citations, library ) && SameSources( session.Project.After!, sources ) &&
                                    originalPreserved();
            } ).ConfigureAwait( false );
    }
}
