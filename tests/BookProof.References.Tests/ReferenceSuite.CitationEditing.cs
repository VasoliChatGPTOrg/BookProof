namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // #659: retain the original #395 (0b246edb) and #389 (5ff078f3) scope, identity, source and Undo assertions.
    private async Task CitationEditingChecks()
    {
        // #659 and #389. A changed editor must not receive a link. A new block ID preserves a backward selection.
        await Test( "Linking keeps the selected citation and rejects a stale dialog",
            async () =>
            {
                const string path = "a.xhtml";
                const string citation = "(A, 1)";
                var book = await ChapterBook( ( path, "<p>One " + citation + "</p>" ) );
                var ( session, buffer, source ) = CitationLinkSession( path, book );
                var start = source.IndexOf( citation, StringComparison.Ordinal );
                Check( start >= 0 );
                CitationSourceRange range = new( buffer, source, start + citation.Length, start );
                var current = true;
                CitationEditWorkflow edit = new( () => current ? session : null );
                var version = session.ChangeVersion;
                var refused = await edit.LinkAsync( range,
                    ( _, records ) =>
                {
                    current = false;
                    return Task.FromResult<CitationItem[]?>( [ new( records[ 0 ].Key ) ] );
                },
                    CancellationToken.None );
                Check( refused is { Changed: false } && refused.Message == ReferenceUiText.CitationLinkContextChanged );
                Check( session.ChangeVersion == version && buffer.Draft == source );
                current = true;
                var applied = await edit.LinkAsync( range, ( _, records ) => Task.FromResult<CitationItem[]?>( [ new( records[ 0 ].Key ) ] ), CancellationToken.None );
                Check( applied?.Source is { } result && result.Active > start && result.Text[ result.Active .. result.Anchor ] == citation );
                Check( session.Project.Citations.Occurrences.Single().Anchor.Text == citation );
                await session.UndoAsync();
                Check( session.Project.After!.GetDocumentSource( path ) == source );
            } );

        await Test( "Unlinking previews the selection, document and book scopes and removes only the chosen associations, keeping text, records and Undo",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>One (A, 1)</p><p id='a2'>Two (B, 2)</p>" ), ( "b.xhtml", "<p id='b1'>Three (C, 3)</p>" ) );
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
                await session.UndoAsync();
                Check( session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ), "Undo did not restore the associations exactly" );
                Check( buffer.Draft == source, "Unlinking touched the open source" );
                return;
                CitationOccurrence Cited( string path, string id, string text, int start ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( path, id, text, start ), [ new( key ) ] );
                int Count( CitationUnlinkScope scope ) => CitationUnlinking.Select( library, session.Project.After!, scope, "a.xhtml", source, caret, caret ).Length;
            } );

        await Test( "Editing finds the one linked citation at the caret, keeps its identity and anchor, and refuses a changed anchor or a repeated record",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p id='a1'>See (A, 1) and (B, 2).</p>" ) );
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
                await session.UndoAsync();
                Check( session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ), "Undo did not restore the previous records" );
                return;
                CitationOccurrence Cited( string text, int start ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "a.xhtml", "a1", text, start ), [ new( records[ 0 ].Key ) ] );
            } );

        // #389/#395: Code selections can run backwards across an inline element following an XML entity.
        await Test( "Citation selection uses visible offsets in a backwards selection and respects cancellation",
            async () =>
        {
            const string path = "a.xhtml";
            var book = await ChapterBook( ( path, "<p id='a'>See (A, 1) &amp; <em>(B, 2)</em>.</p>" ) );
            var source = book.GetDocumentSource( path );
            var records = CitationRecords();
            var library = records with
            {
                Occurrences = [ Cited( "(A, 1)", "See " ), Cited( "(B, 2)", "See (A, 1) & " ) ]
            };
            var active = source.IndexOf( "B, 2", StringComparison.Ordinal );
            var anchor = active + "B, 2".Length;
            Check( CitationEditing.At( library, book, path, source, anchor, active ) == library.Occurrences[ 1 ],
                "An entity or inline tag shifted the selection to the wrong citation" );
            var overlapping = CitationUnlinking.Select( library, book, CitationUnlinkScope.Selection, path, source, anchor, active );
            Check( overlapping.SequenceEqual( library.Occurrences ), "Unlink lost another occurrence in the same selected element" );

            var cancelled = new CancellationToken( true );
            Check( Throws<OperationCanceledException>( () => CitationEditing.At( library, book, path, source, anchor, active, cancelled ) ) );
            Check( Throws<OperationCanceledException>( () => CitationUnlinking.Select( library, book, CitationUnlinkScope.Document, path, source, anchor, active, cancelled ) ) );
            return;

            CitationOccurrence Cited( string text, string prefix ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting,
                new( path, "a", text, prefix.Length ), [ new( records.Items[ 0 ].Key ) ] );
        } );
    }
}
