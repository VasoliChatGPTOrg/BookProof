namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string CitationChapter = "chapter.xhtml";
    private const string CitationLead = "Увод 📖 ";
    private const string CitationQuote = "(Жић, 2024)";
    private const string CitationParagraph = "<p id='ref'>" + CitationLead + "(<em>Жић</em>, 2024)</p>";

    private static CitationLibrary CitedWorks()
    {
        var first = new BibliographicKey( "zotero", "personal", "A" );
        var second = first with
        {
            Library = "shared"
        };
        var metadata = new BibliographicMetadata
        {
            Title = "О читању",
            Creators = [ new( "author", "Жић", "Ана" ) ],
            Date = "2024",
            Language = "sr-Cyrl",
            Container = "Časopis",
            Edition = "2",
            Doi = "10.1234/test",
            Isbn = "9780306406157",
            Type = "book"
        };
        var occurrence = new CitationOccurrence( Guid.NewGuid(),
            CitationOwnership.LinkedExisting,
            new( CitationChapter, "ref", CitationQuote, CitationLead.Length ),
            [ new( first, "page", "12–14", "видети ", ", таб. 2", true ), new( second ) ] );
        return new()
        {
            Style = "chicago-author-date",
            Items = [ new( first, metadata, "7" ), new( second, metadata with
            {
                Title = "Други рад"
            }, "3" ) ],
            Occurrences = [ occurrence ]
        };
    }

    private static Task<Book> CitationBook() => ChapterBook( ( CitationChapter, "<h1>Title</h1>\n" + CitationParagraph ),
        ( "appendix.xhtml", "<p>Appendix</p>" ) );

    private async Task CitationChecks()
    {
        await Test( "Offline citation metadata and readable inline text survive project and EPUB round trips", CitationRoundTrip ).ConfigureAwait( false );
        await Test( "An exported EPUB carries the readable citation text but no provider identity, record version or uncited library record",
            async () =>
            {
                var session = new EditingSession( new ReviewProject
                {
                    After = await CitationBook().ConfigureAwait( false )
                } );
                var cited = CitedWorks();
                var uncited = new BibliographicItem( new( "zotero", "group:424242", "UNCITEDKEY9" ),
                    new()
                    {
                        Title = "Private uncited manuscript",
                        Creators = [ new( "author", "Confidential" ) ]
                    },
                    "7001337" );
                session.ChangeCitations( session.Project.Citations, cited with
                {
                    Items = cited.Items.Add( uncited )
                } );

                var bytes = await session.Project.After!.ExportBytesAsync().ConfigureAwait( false );
                var exported = await Book.LoadBytesAsync( "plain.epub", bytes ).ConfigureAwait( false );
                var text = string.Concat( exported.Resources.Values.Select( Book.Decode ) ) + Encoding.Latin1.GetString( bytes );
                string[] projectOnly = [ uncited.Key.Item,
                    uncited.Key.Library,
                    uncited.Version!,
                    uncited.Metadata.Title!,
                    "Confidential",
                    .. cited.Occurrences.Select( occurrence => occurrence.Id.ToString() ) ];
                var leaked = projectOnly.Where( value => text.Contains( value, StringComparison.Ordinal ) ).ToArray();
                Check( leaked.Length == 0, "The exported EPUB carries project-only citation data: " + string.Join( ", ", leaked ) );
                Check( CitationAnchors.Resolve( exported, cited.Occurrences.Single().Anchor ).Status == CitationAnchorStatus.Resolved, "The readable citation text is not in the exported EPUB" );
            } ).ConfigureAwait( false );
        await Test( "Invalid citation updates and pending drafts keep the previous library and history", CitationValidation ).ConfigureAwait( false );
        await Test( "Citation ranges follow revision splits, renames, merged content and undo", CitationStructuralEdits ).ConfigureAwait( false );
        // Issue #383: citations keep stable document anchors; this protects reporting ambiguous and manually changed
        // ranges without changing the book.
        await Test( "Ambiguous and manually changed citation ranges are reported without changing the book", CitationUnresolved ).ConfigureAwait( false );
    }

    private async Task CitationRoundTrip()
    {
        var original = await Html( "<p>Original</p>" ).ConfigureAwait( false );
        var revision = await CitationBook().ConfigureAwait( false );
        var project = new ReviewProject
        {
            Before = original,
            After = revision,
            PdfContent = [ 10, 12, 18 ]
        };
        var session = new EditingSession( project );
        var library = CitedWorks();
        session.ChangeCitations( session.Project.Citations, library );
        Check( session is { Dirty: true, HistoryCount: 1 }, "Citation metadata did not create one transaction" );
        session.MarkSaved();
        var version = session.ChangeVersion;
        session.ChangeCitations( session.Project.Citations, library );
        Check( !session.Dirty && version == session.ChangeVersion && session.HistoryCount == 1 );
        await session.UndoAsync().ConfigureAwait( false );
        Check( project.Citations.Items.IsEmpty && project.Citations.Occurrences.IsEmpty, "Undo left citation metadata behind" );
        await session.RedoAsync().ConfigureAwait( false );

        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await project.SaveAsync( path ).ConfigureAwait( false );
            var saved = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
            var restored = saved.Citations;
            session.MarkSaved();
            var savedVersion = session.ChangeVersion;
            session.ChangeCitations( project.Citations, restored );
            Check( !session.Dirty && session.ChangeVersion == savedVersion && session.HistoryCount == 1,
                "Reapplying identical deserialized metadata created a transaction" );
            var occurrence = restored.Occurrences.Single();
            var expected = library.Occurrences.Single();
            Check( restored.SchemaVersion == library.SchemaVersion && restored.Style == library.Style );
            Check( occurrence.Id == expected.Id && occurrence.Ownership == expected.Ownership && occurrence.Anchor == expected.Anchor );
            Check( occurrence.Items.SequenceEqual( expected.Items ), "Cluster order, identity, locators or formatting flags changed" );
            Check( restored.Items.Select( item => item.Key ).SequenceEqual( library.Items.Select( item => item.Key ) ) );
            foreach ( var ( item, source ) in restored.Items.Zip( library.Items ) )
            {
                Check( item.Version == source.Version && item.Metadata.Creators.SequenceEqual( source.Metadata.Creators ) );
                Check( ( item.Metadata with
                {
                    Creators = source.Metadata.Creators
                } ) == source.Metadata );
            }
            var exported = await Book.LoadBytesAsync( "plain.epub", await saved.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
            var result = CitationAnchors.Resolve( exported, occurrence.Anchor );
            Check( result.Status == CitationAnchorStatus.Resolved && result.Start == CitationLead.Length && result.Length == CitationQuote.Length );
            Check( revision.Resources.All( entry => entry.Value.SequenceEqual( exported.Resources[ entry.Key ] ) ),
                "Recording a citation changed the exported EPUB's XHTML or its other resources" );
            Check( saved.Before!.OriginalContent.SequenceEqual( original.OriginalContent ) && saved.PdfContent.SequenceEqual( project.PdfContent ) );
        }
        finally
        {
            File.Delete( path );
        }
    }

    private async Task CitationValidation()
    {
        var session = new EditingSession( new()
        {
            After = await CitationBook().ConfigureAwait( false )
        } );
        var library = CitedWorks();
        var occurrence = library.Occurrences.Single();
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            Items = [ library.Items[ 0 ] ]
        } ) );
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            Items = [ .. library.Items, library.Items[ 0 ] ]
        } ) );
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            Occurrences = [ occurrence, occurrence ]
        } ) );
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            SchemaVersion = library.SchemaVersion + 1
        } ) );
        var incomplete = occurrence with
        {
            Items = [ new( library.Items[ 0 ].Key, LocatorType: "page" ) ]
        };
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            Occurrences = [ incomplete ]
        } ) );
        Check( session is { Dirty: false, CanUndo: false } && session.Project.Citations.Items.IsEmpty );

        var buffer = session.Open( BookSide.Revision, CitationChapter );
        const string malformed = "<html><p>";
        session.UpdateDraft( buffer, malformed );
        var version = session.ChangeVersion;
        try
        {
            session.ChangeCitations( session.Project.Citations, library );
            Check( false, "A metadata transaction accepted pending invalid XHTML" );
        }
        catch ( BookOperationRefusedException )
        {
            Check( buffer is { Draft: malformed, Error: not null } && session.ChangeVersion == version );
        }
        Check( !session.CanUndo && session.Project.Citations.Occurrences.IsEmpty && buffer.CanUndo );

        var empty = session.Project.Citations;
        var metadataOnly = library with
        {
            Occurrences = []
        };
        session.ChangeCitations( empty, metadataOnly );
        Check( session.Project.Citations.Items.Length == 2 && buffer.Draft == malformed );
        try
        {
            session.ChangeCitations( empty, library );
            Check( false, "A stale citation edit replaced newer metadata" );
        }
        catch ( BookOperationRefusedException )
        {
            Check( session.Project.Citations.Occurrences.IsEmpty && session.HistoryCount == 1 );
        }
        await session.UndoAsync().ConfigureAwait( false );
        Check( session.Project.Citations.Items.IsEmpty && buffer is { Draft: malformed, Error: not null } );
        await session.RedoAsync().ConfigureAwait( false );
        Check( session.Project.Citations.Items.Length == 2 && buffer is { Draft: malformed, CanUndo: true } );
    }

    private async Task CitationStructuralEdits()
    {
        var session = new EditingSession( new()
        {
            After = await CitationBook().ConfigureAwait( false )
        } );
        session.ChangeCitations( session.Project.Citations, CitedWorks() );
        var source = session.Project.After!.GetDocumentSource( CitationChapter );
        var split = await session.SplitDocumentAsync( CitationChapter, source, source.IndexOf( "<p ", StringComparison.Ordinal ), "part.xhtml" ).ConfigureAwait( false );
        CheckRange( split );
        var renamed = await session.RenameResourceAsync( split, "renamed.xhtml" ).ConfigureAwait( false );
        CheckRange( renamed );

        var moved = session.Open( BookSide.Revision, renamed );
        var appendix = session.Open( BookSide.Revision, "appendix.xhtml" );
        var movedXml = XDocument.Parse( moved.Draft );
        var appendixXml = XDocument.Parse( appendix.Draft );
        var citation = movedXml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "ref" );
        var chapterBody = citation.Parent!;
        citation.Remove();
        chapterBody.Add( new XElement( chapterBody.Name.Namespace + "p", "See appendix" ) );
        appendixXml.Descendants( chapterBody.Name ).Single().Add( citation );
        session.UpdateDraft( moved, movedXml.ToString() );
        session.UpdateDraft( appendix, appendixXml.ToString() );
        await session.ApplyDraftsAsync().ConfigureAwait( false );
        CheckRange( appendix.Path );
        foreach ( var path in new[] { renamed, split, CitationChapter } )
        {
            await session.UndoAsync().ConfigureAwait( false );
            CheckRange( path );
        }

        return;

        void CheckRange( string path )
        {
            var anchor = session.Project.Citations.Occurrences.Single().Anchor;
            var result = CitationAnchors.Resolve( session.Project.After!, anchor );
            Check( result.Status == CitationAnchorStatus.Resolved && result.Path == path && result.ElementId == anchor.ElementId,
                $"Expected the citation in {path}, got {result}" );
            Check( result.Start == CitationLead.Length && result.Length == CitationQuote.Length );
        }
    }

    private async Task CitationUnresolved()
    {
        var anchor = CitedWorks().Occurrences.Single().Anchor;
        const string repeated = "<p id='ref'>x" + CitationQuote + CitationQuote + "</p>";
        var book = await ChapterBook( ( CitationChapter, repeated ), ( "copy.xhtml", CitationParagraph ) ).ConfigureAwait( false );
        var resources = book.Resources.ToDictionary();
        Check( CitationAnchors.Resolve( book, anchor ).Status == CitationAnchorStatus.Ambiguous );
        var moved = anchor with
        {
            Path = "old.xhtml"
        };
        Check( CitationAnchors.Resolve( book, moved ).Status == CitationAnchorStatus.Ambiguous );
        Check( CitationAnchors.Resolve( book, anchor with
        {
            ElementId = "removed"
        } ).Status == CitationAnchorStatus.Missing );
        Check( CitationAnchors.Resolve( book, anchor with
        {
            Text = "edited away"
        } ).Status == CitationAnchorStatus.TextChanged );
        var shifted = CitationAnchors.Resolve( book, anchor with
        {
            Path = "copy.xhtml",
            Start = 0
        } );
        Check( shifted is { Status: CitationAnchorStatus.Resolved, Path: "copy.xhtml" } && shifted.Start == CitationLead.Length );
        Check( resources.All( entry => entry.Value.SequenceEqual( book.Resources[ entry.Key ] ) ) );
    }
}
