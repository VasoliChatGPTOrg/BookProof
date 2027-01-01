using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

/// <summary>
/// Sources, sessions, archives and refusal readers that the Core suite and the suites of the domains moved out of Core share
/// (#649): each has one owner here, so a domain's checks move with their domain without copying their fixtures.
/// </summary>
public abstract partial class BookFixtureSuite
{
    // #667. These scenarios verify the state after two consecutive project edits have been undone.
    protected static async Task UndoTwoEditsAsync( EditingSession session, CancellationToken token )
    {
        await session.UndoAsync( ct: token );
        await session.UndoAsync( ct: token );
    }

    // #581. A reviewed command is one edit, so one Undo restores the document and leaves nothing to undo.
    protected static async Task CheckOnlyEditUndoneAsync( EditingSession session, string path, string source, CancellationToken token )
    {
        await session.UndoAsync( ct: token );
        Check( session.Project.After!.GetDocumentSource( path ) == source && !session.CanUndo, "One Undo did not restore the document" );
    }

    // #581. What a test host showed since the last call, in the order in which the command showed it.
    protected static string[] TakeShown( List<string> log )
    {
        string[] shown = [ .. log ];
        log.Clear();
        return shown;
    }

    // #654. Both editors start with the supplied XHTML as the committed revision.
    protected static async Task<( Book Book, EditingSession Session, SourceBuffer Buffer )> EditingSampleAsync( string path, string source, CancellationToken token )
    {
        var book = await LoadSourceSample( "revision.epub", token );
        await book.ReplaceDocumentSourceAsync( path, source, ct: token );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = session.Open( BookSide.Revision, path );
        return ( book, session, buffer );
    }
    // #650, #667. Core and the link and clipboard modules exercise the same source books and buffers.
    protected static string SamplesDirectory { get; } = Path.Combine( AppContext.BaseDirectory, "Samples" );

    // #667. Persistence scenarios each own a new project path, including when an assertion fails.
    protected static async Task WithTemporaryProjectAsync( Func<string, Task> scenario )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await scenario( path );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // #667. Keep the scenario's file name and cancellation token across both halves of the export round trip.
    protected static async Task<Book> ReloadExportAsync( string name, Book book, CancellationToken cancellationToken )
    {
        var bytes = await book.ExportBytesAsync( ct: cancellationToken );
        return await Book.LoadBytesAsync( name, bytes, ct: cancellationToken );
    }

    protected static Task<Book> LoadSourceSample( string name, CancellationToken ct = default ) =>
        Book.LoadAsync( Path.Combine( SamplesDirectory, name ), ct );

    protected static async Task<EditingSession> SourceSession()
    {
        var book = await LoadSourceSample( "revision.epub" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlSource( "<p id='target'>Alpha</p>" ) );
        book.Resources[ "chapters/next.xhtml" ] = [ .. Encoding.UTF8.GetBytes( XhtmlSource( "<p id='other'>Other</p>" ) ) ];
        return RevisionSession( book );
    }

    // #667, #678. Capture the original immutable resource values before edits replace them in the live book.
    protected static Dictionary<string, ImmutableArray<byte>> SnapshotResources( Book book ) =>
        book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );

    protected static async Task<( EditingSession Session, Book Book, Dictionary<string, ImmutableArray<byte>> Resources )> SourceWithBaselineAsync()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        return ( session, book, SnapshotResources( book ) );
    }

    // #715. Insertion and undo must preserve the exact drafts of both the edited and unrelated chapters.
    protected static ( SourceBuffer Main, string Source, string Pending, SourceBuffer Other, string OtherDraft ) DraftsBeforeInsertion(
        EditingSession session, string otherSuffix )
    {
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        session.UpdateDraft( buffer, source + "<!-- preceding draft -->" );
        var pending = buffer.Draft;
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( other, other.Draft + otherSuffix );
        return ( buffer, source, pending, other, other.Draft );
    }

    // #678. The same pair of open drafts exercises refusal before a multi-resource edit.
    protected static ( SourceBuffer Main, SourceBuffer Other ) OpenSourceBuffers( EditingSession session ) =>
        ( session.Open( BookSide.Revision, "book.xhtml" ), session.Open( BookSide.Revision, "chapters/next.xhtml" ) );

    // #667. Image and footnote insertion commit the pending draft and the inserted content separately.
    protected static async Task<Book> ReplayAndExportAsync( EditingSession session, string name, CancellationToken ct )
    {
        await session.RedoAsync( ct );
        await session.RedoAsync( ct );
        return await ReloadExportAsync( name, session.Project.After!, ct );
    }

    // #678. Notes, history and page markers share a registered second document.
    protected static async Task<EditingSession> NoteSession( string? markup = null )
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        var package = XDocument.Parse( Book.Decode( book.Resources[ book.PackagePath! ] ) );
        var manifest = package.Descendants().Single( element => element.Name.LocalName == "manifest" );
        manifest.Add( new XElement( manifest.Name.Namespace + "item", new XAttribute( "id", "note-fixture" ),
            new XAttribute( "href", "chapters/next.xhtml" ), new XAttribute( "media-type", "application/xhtml+xml" ) ) );
        book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
        var registered = await Book.LoadBytesAsync( "notes.epub", await book.ExportBytesAsync() );
        session.SetBook( BookSide.Revision, registered );
        if ( markup is not null )
        {
            await registered.ReplaceDocumentSourceAsync( "book.xhtml", NoteSource( markup ) );
        }
        return session;
    }

    /// <summary>A session over a chapter and a notes document with both sources open as buffers.</summary>
    protected static async Task<( EditingSession Session, SourceBuffer Chapter, SourceBuffer Notes, string ChapterSource, string NotesSource )> NotesSession( string chapter, string notes )
    {
        var session = await RevisionSession( ( "chapter.xhtml", chapter ), ( "notes.xhtml", notes ) );
        var ( chapterBuffer, notesBuffer ) = ( session.Open( BookSide.Revision, "chapter.xhtml" ), session.Open( BookSide.Revision, "notes.xhtml" ) );
        return ( session, chapterBuffer, notesBuffer, chapterBuffer.Draft, notesBuffer.Draft );
    }

    /// <summary>A session whose revision is a book of the given chapters.</summary>
    protected static async Task<EditingSession> RevisionSession( params ( string Path, string Body )[] chapters ) => new( new ReviewProject
    {
        After = await ChapterBook( chapters )
    } );


    // Shared by SourceSession and the draft and replacement preview tests: one owner for an editing session whose only
    // book is the given revision, required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    protected static EditingSession RevisionSession( Book book )
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return session;
    }

    protected static SourceBuffer ReplaceRevisionDraftText( EditingSession session, string path, string before, string after )
    {
        var buffer = session.Open( BookSide.Revision, path );
        session.UpdateDraft( buffer, buffer.Draft.Replace( before, after, StringComparison.Ordinal ) );
        return buffer;
    }

    /// <summary>
    /// The entries of an archive in their order, each with its name and content. Two exports of an unchanged book hold the same
    /// entries, while their bytes differ when a clock tick falls between them, because every entry carries the time it was written.
    /// </summary>
    private static async Task<( string Name, byte[] Content )[]> ArchiveEntries( byte[] archive )
    {
        await using var zip = await ZipArchive.CreateAsync( new MemoryStream( archive ), ZipArchiveMode.Read, false, null );
        var entries = new List<( string, byte[] )>();
        foreach ( var entry in zip.Entries )
        {
            await using var input = await entry.OpenAsync();
            using var content = new MemoryStream();
            await input.CopyToAsync( content );
            entries.Add( ( entry.FullName, content.ToArray() ) );
        }

        return [ .. entries ];
    }

    /// <summary>Whether two archives hold the same entries in the same order with the same contents.</summary>
    protected static async Task<bool> SameArchiveEntries( byte[] first, byte[] second )
    {
        var ( before, after ) = ( await ArchiveEntries( first ), await ArchiveEntries( second ) );
        return before.Length == after.Length && before.Zip( after ).All( pair => pair.First.Name == pair.Second.Name && pair.First.Content.SequenceEqual( pair.Second.Content ) );
    }

    /// <summary>Runs work with a regional format while the interface language stays fixed, then restores both.</summary>
    protected static async Task<T> UnderCulture<T>( CultureInfo culture, Func<Task<T>> work )
    {
        var ( format, language ) = ( CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture );
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            return await work();
        }
        finally
        {
            ( CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture ) = ( format, language );
        }
    }

    /// <summary>The message an operation is refused with, or an empty text when it completes.</summary>
    protected static async Task<string> TransformRefusal( Func<Task> operation )
    {
        try
        {
            await operation();
            return "";
        }
        catch ( BookOperationRefusedException refused )
        {
            return refused.Message;
        }
    }

    /// <summary>Whether two snapshots of a book's resources hold the same paths with the same bytes.</summary>
    protected static bool SameResources( IReadOnlyDictionary<string, ImmutableArray<byte>> before, IReadOnlyDictionary<string, ImmutableArray<byte>> after ) =>
        before.Count == after.Count && before.All( entry => after.TryGetValue( entry.Key, out var bytes ) && bytes.AsSpan().SequenceEqual( entry.Value.AsSpan() ) );

    /// <summary>Whether both books of a session still hold exactly the resource bytes captured earlier.</summary>
    protected static bool SameBooks( EditingSession session, IReadOnlyDictionary<string, ImmutableArray<byte>> original, IReadOnlyDictionary<string, ImmutableArray<byte>> revision ) =>
        SameResources( original, session.Project.Before!.Resources.Snapshot() ) && SameResources( revision, session.Project.After!.Resources.Snapshot() );

    /// <summary>Both books of a session as they stand, to compare with what later work leaves.</summary>
    protected static ( IReadOnlyDictionary<string, ImmutableArray<byte>> Original, IReadOnlyDictionary<string, ImmutableArray<byte>> Revision ) BookSnapshots( EditingSession session ) =>
        ( session.Project.Before!.Resources.Snapshot(), session.Project.After!.Resources.Snapshot() );

    protected static async Task<( Book Book, EditingSession Session, SourceBuffer Buffer )> RevisionDocumentSession()
    {
        var book = await LoadSourceSample( "revision.epub" );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return ( book, session, session.Open( BookSide.Revision, "book.xhtml" ) );
    }
}
