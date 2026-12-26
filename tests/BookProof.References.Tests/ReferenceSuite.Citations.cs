using System.Text.Json.Nodes;
using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #650 and #659. Only the installed owner validates the citation schema.
    [ Theory ]
    [ InlineData( "null" ) ]
    [ InlineData( "{}" ) ]
    [ InlineData( "{\"SchemaVersion\":999}" ) ]
    public async Task RejectInvalidCitationSection( string json )
    {
        await WithTemporaryProjectAsync( async path =>
        {
            var project = new ReviewProject
            {
                After = await CitationBook()
            };
            var token = TestContext.Current.CancellationToken;
            await project.SaveAsync( path, cancellationToken: token );
            RewriteProjectManifest( path, manifest => manifest[ "Citations" ] = JsonNode.Parse( json ) );
            await Assert.ThrowsAsync<InvalidDataException>( () => ReferenceProject.LoadAsync( path, cancellationToken: token ) );
        } );
    }

    private static async Task<ReviewProject> ReopenAtAsync( ReviewProject project, string path )
    {
        var token = TestContext.Current.CancellationToken;
        await project.SaveAsync( path, cancellationToken: token );
        return await ReferenceProject.LoadAsync( path, cancellationToken: token );
    }

    [ Fact( DisplayName = "An exported EPUB carries the readable citation text but no provider identity, record version or uncited library record" ) ]
    public async Task OfflineCitations()
    {
        var session = new EditingSession( new ReviewProject
        {
            After = await CitationBook()
        } );
        var cited = CitedWorks();
        var uncited = new BibliographicItem( new( "zotero", "group:424242", "UNCITEDKEY9" ), new()
        {
            Title = "Private uncited manuscript",
            Creators = [ new( "author", "Confidential" ) ]
        }, "7001337" );
        session.ChangeCitations( session.Project.Citations, cited with
        {
            Items = cited.Items.Add( uncited )
        } );
        var bytes = await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var exported = await Book.LoadBytesAsync( "plain.epub", bytes, ct: TestContext.Current.CancellationToken );
        var text = string.Concat( exported.Resources.Values.Select( Book.Decode ) ) + Encoding.Latin1.GetString( bytes );
        string[] projectOnly = [ uncited.Key.Item,
            uncited.Key.Library,
            uncited.Version!,
            uncited.Metadata.Title!,
            "Confidential",
            .. cited.Occurrences.Select( occurrence => occurrence.Id.ToString() ) ];
        var leaked = projectOnly.Where( value => text.Contains( value, StringComparison.Ordinal ) ).ToArray();
        Assert.True( leaked.Length == 0, "The exported EPUB carries project-only citation data: " + string.Join( ", ", leaked ) );
        Assert.True( CitationAnchors.Resolve( exported, cited.Occurrences.Single().Anchor ).Status == CitationAnchorStatus.Resolved, "The readable citation text is not in the exported EPUB" );
    }

    [ Fact( DisplayName = "Offline citation metadata and readable inline text survive project and EPUB round trips" ) ]
    public async Task CitationRoundTrip()
    {
        var original = await Html( "<p>Original</p>" );
        var revision = await CitationBook();
        var project = new ReviewProject
        {
            Before = original,
            After = revision,
            PdfContent = [ 10, 12, 18 ]
        };
        var session = new EditingSession( project );
        var library = CitedWorks();
        session.ChangeCitations( session.Project.Citations, library );
        Assert.True( session is { Dirty: true, HistoryCount: 1 }, "Citation metadata did not create one transaction" );
        session.MarkSaved();
        var version = session.ChangeVersion;
        session.ChangeCitations( session.Project.Citations, library );
        Assert.True( !session.Dirty && version == session.ChangeVersion && session.HistoryCount == 1 );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( project.Citations.Items.IsEmpty && project.Citations.Occurrences.IsEmpty, "Undo left citation metadata behind" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        await WithTemporaryProjectAsync( async path =>
        {
            var saved = await ReopenAtAsync( project, path );
            var restored = saved.Citations;
            session.MarkSaved();
            var savedVersion = session.ChangeVersion;
            session.ChangeCitations( project.Citations, restored );
            Assert.True( !session.Dirty
                && session.ChangeVersion == savedVersion
                && session.HistoryCount == 1, "Reapplying identical deserialized metadata created a transaction" );
            var occurrence = restored.Occurrences.Single();
            var expected = library.Occurrences.Single();
            Assert.True( restored.SchemaVersion == library.SchemaVersion && restored.Style == library.Style );
            Assert.True( occurrence.Id == expected.Id && occurrence.Ownership == expected.Ownership && occurrence.Anchor == expected.Anchor );
            Assert.True( occurrence.Items.SequenceEqual( expected.Items ), "Cluster order, identity, locators or formatting flags changed" );
            Assert.True( restored.Items.Select( item => item.Key ).SequenceEqual( library.Items.Select( item => item.Key ) ) );
            foreach ( var ( item, source ) in restored.Items.Zip( library.Items ) )
            {
                Assert.True( item.Version == source.Version && item.Metadata.Creators.SequenceEqual( source.Metadata.Creators ) );
                Assert.True( item.Metadata with
                {
                    Creators = source.Metadata.Creators
                } == source.Metadata );
            }

            var exported = await ReloadExportAsync( "plain.epub", saved.After!, TestContext.Current.CancellationToken );
            var result = CitationAnchors.Resolve( exported, occurrence.Anchor );
            Assert.True( result.Status == CitationAnchorStatus.Resolved && result.Start == CitationLead.Length && result.Length == CitationQuote.Length );
            Assert.True( revision.Resources.All( entry => entry.Value.SequenceEqual( exported.Resources[ entry.Key ] ) ), "Recording a citation changed the exported EPUB's XHTML or its other resources" );
            Assert.True( saved.Before!.OriginalContent.SequenceEqual( original.OriginalContent ) && saved.PdfContent.SequenceEqual( project.PdfContent ) );
        } );
    }

    [ Fact( DisplayName = "Invalid citation updates and pending drafts keep the previous library and history" ) ]
    public async Task CitationValidation()
    {
        var session = new EditingSession( new()
        {
            After = await CitationBook()
        } );
        var library = CitedWorks();
        var occurrence = library.Occurrences.Single();
        var misplaced = library with
        {
            Occurrences = [ occurrence with
            {
                Anchor = occurrence.Anchor with
                {
                    Start = occurrence.Anchor.Start + 1
                }
            } ]
        };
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
            // #428 made version 2 known; the requirement is that a version unknown here is refused.
            SchemaVersion = CitationLibrary.CurrentVersion + 1
        } ) );
        var incomplete = occurrence with
        {
            Items = [ new( library.Items[ 0 ].Key, LocatorType: "page" ) ]
        };
        SourceRejected( () => session.ChangeCitations( session.Project.Citations, library with
        {
            Occurrences = [ incomplete ]
        } ) );
        Refused( () => session.ChangeCitations( session.Project.Citations, misplaced ), ReferencesErrors.CitationAnchorChanged );
        Assert.True( session is { Dirty: false, CanUndo: false } && session.Project.Citations.Items.IsEmpty );
        var buffer = session.Open( BookSide.Revision, CitationChapter );
        const string malformed = "<html><p>";
        session.UpdateDraft( buffer, malformed );
        var version = session.ChangeVersion;
        Refused( () => session.ChangeCitations( session.Project.Citations, misplaced ), ReferencesErrors.CitationAnchorDraftPending );
        Assert.True( !session.CanUndo && session.Project.Citations.Occurrences.IsEmpty &&
            buffer is { Draft: malformed, Error: not null, CanUndo: true } && session.ChangeVersion == version );
        var empty = session.Project.Citations;
        var metadataOnly = library with
        {
            Occurrences = []
        };
        session.ChangeCitations( empty, metadataOnly );
        Assert.True( session.Project.Citations.Items.Length == 2 && buffer.Draft == malformed );
        Refused( () => session.ChangeCitations( empty, library ), ReferencesErrors.CitationLibraryChanged );
        Assert.True( session.Project.Citations.Occurrences.IsEmpty && session.HistoryCount == 1 );

        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Items.IsEmpty && buffer is { Draft: malformed, Error: not null } );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Items.Length == 2 && buffer is { Draft: malformed, CanUndo: true } );
    }

    // Issue #383: citations keep stable document anchors; this protects reporting ambiguous and manually changed
    // ranges without changing the book.
    [ Fact( DisplayName = "Ambiguous and manually changed citation ranges are reported without changing the book" ) ]
    public async Task CitationUnresolved()
    {
        var anchor = CitedWorks().Occurrences.Single().Anchor;
        const string repeated = "<p id='ref'>x" + CitationQuote + CitationQuote + "</p>";
        var book = await ChapterBook( ( CitationChapter, repeated ), ( "copy.xhtml", CitationParagraph ) );
        var resources = book.Resources.ToDictionary();
        Assert.Equal( CitationAnchorStatus.Ambiguous, CitationAnchors.Resolve( book, anchor ).Status );
        var moved = anchor with
        {
            Path = "old.xhtml"
        };
        Assert.Equal( CitationAnchorStatus.Ambiguous, CitationAnchors.Resolve( book, moved ).Status );
        Assert.Equal( CitationAnchorStatus.Missing, CitationAnchors.Resolve( book, anchor with
        {
            ElementId = "removed"
        } ).Status );
        Assert.Equal( CitationAnchorStatus.TextChanged, CitationAnchors.Resolve( book, anchor with
        {
            Text = "edited away"
        } ).Status );
        var shifted = CitationAnchors.Resolve( book, anchor with
        {
            Path = "copy.xhtml",
            Start = 0
        } );
        Assert.True( shifted is { Status: CitationAnchorStatus.Resolved, Path: "copy.xhtml" } && shifted.Start == CitationLead.Length );
        Assert.True( resources.All( entry => entry.Value.SequenceEqual( book.Resources[ entry.Key ] ) ) );
    }
}
