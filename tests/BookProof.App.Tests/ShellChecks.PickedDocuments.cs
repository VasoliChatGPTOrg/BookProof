namespace Vipl.BookProof.App.Tests;

// Issue #575, acceptance 3 ("File open, save and export use the platform document pickers; recovery and preferences persist across
// restarts"). The pickers of Android and iOS give documents without a usable path. The file commands took that for a cancelled choice, so
// Open, Save and Export did nothing and said nothing.
public sealed partial class ShellChecks
{
    [ AvaloniaFact( DisplayName = "On a phone a picked document opens, a project saves into its document again without asking, and an export reaches its own" ) ]
    public void PickedDocumentsOpenSaveAndExport()
    {
        var source = new MemoryDocument( "book.epub", SampleBytes( "revision.epub" ) );
        var project = new MemoryDocument( "book.bookproof" );
        var export = new MemoryDocument( "copy.epub" );
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        studio.Session.MarkSaved();
        studio.Files.Pick = async ( _, _ ) => await studio.Files.Documents.OpenAsync( source );
        var asked = 0;
        studio.Files.SavePath = async ( _, pattern ) =>
        {
            asked ++;
            return await studio.Files.Documents.PlaceAsync( pattern == FilePatterns.Epub ? export : project );
        };

        Execute( studio, "open-revision" );
        Assert.Equal( "book.epub", Path.GetFileName( studio.Session.Project.After!.SourcePath ) );
        DraftRevisionCode( studio, "phone edit" );
        Execute( studio, "save", "save" );
        Assert.True( asked == 1 && project.Writes == 2, $"The project asked {asked} times and reached its document {project.Writes} times" );
        Execute( studio, "export" );
        Assert.Contains( "phone edit", ReadBook( export ).Documents.Single( document => document.Path == "book.xhtml" ).Serialize(), StringComparison.Ordinal );
        Assert.True( source.Writes == 0, "The export changed the opened book" );
    }

    [ AvaloniaFact( DisplayName = "After a restart a phone reads a remembered document again, and a project whose document is gone asks for a place and keeps the work" ) ]
    public void PickedDocumentsSurviveRestart()
    {
        var root = Path.Combine( TempDirectory, "documents" );
        var kept = new MemoryDocument( "kept.bookproof" );
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        studio.Files.Documents = new( root );
        var path = "";
        studio.Files.SavePath = async ( _, _ ) => path = await studio.Files.Documents.PlaceAsync( kept );
        Execute( studio, "save" );
        studio.CloseTestSession();

        // The access that the system kept opens the same document, so the project saves into it without a question.
        var reopened = Restart( _ => kept );
        Pump( reopened.LoadProjectLiveAsync( path ) );
        reopened.Files.SavePath = ( _, _ ) => throw new InvalidOperationException( "The document was still there" );
        Execute( reopened, "save" );
        Assert.Equal( 2, kept.Writes );
        reopened.CloseTestSession();

        // Without the access the last copy opens, and saving names the reason and asks.
        var moved = new MemoryDocument( "moved.bookproof" );
        var lost = Restart( _ => null );
        Pump( lost.LoadProjectLiveAsync( path ) );
        Assert.NotNull( lost.Session.Project.After );
        var reason = "";
        lost.Files.SavePath = async ( _, _ ) =>
        {
            reason = lost.GlobalStatus.Text ?? "";
            return await lost.Files.Documents.PlaceAsync( moved );
        };
        Execute( lost, "save" );
        Assert.Equal( UiText.Format( UiText.DocumentAccessLost, "kept.bookproof" ), reason );
        Assert.True( kept.Writes == 2 && moved is { Writes: 1, Bytes.Length: > 0 } );
        return;

        StudioWindow Restart( Func<string, MemoryDocument?> reopen )
        {
            var started = Track( new StudioWindow( ScriptedRuntime() ) );
            started.Files.Documents = new( root )
            {
                Reopen = access => Task.FromResult<IPickedDocument?>( reopen( access ) )
            };
            started.Show();
            return started;
        }
    }

    // #721: a failed provider write left the only new bytes in an evictable copy which the next read overwrote.
    [ AvaloniaFact( DisplayName = "A refused phone save survives eviction, restart and picking again until a successful retry" ) ]
    public async Task RejectedSaveKeepsWorkingCopyAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine( TempDirectory, "pending" );
        var document = new MemoryDocument( "book.bookproof", [ 1 ] )
        {
            ReadOnly = true
        };
        var first = new PickedDocuments( root );
        var path = await first.OpenAsync( document );
        byte[] edited = [ 2, 3 ];
        await Assert.ThrowsAsync<IOException>( () => first.WriteAsync( path, File.WriteAllBytesAsync( path, edited, ct ) ) );
        Assert.Equal( [ 1 ], document.Bytes );

        var restarted = new PickedDocuments( root )
        {
            Reopen = _ => Task.FromResult<IPickedDocument?>( document )
        };
        Directory.SetLastWriteTimeUtc( Path.GetDirectoryName( path )!, DateTime.UnixEpoch );
        for ( var choice = 0; choice < 33; choice ++ )
        {
            await restarted.PlaceAsync( new MemoryDocument( $"other-{choice}.txt" ) );
        }

        await restarted.RefreshAsync( path );
        Assert.Equal( edited, await File.ReadAllBytesAsync( path, ct ) );
        Assert.Equal( path, await restarted.OpenAsync( document ) );
        document.ReadOnly = false;
        await restarted.WriteAsync( path, Task.CompletedTask );
        Assert.Equal( edited, document.Bytes );

        document.Replace( [ 4 ] );
        await restarted.OpenAsync( document );
        Assert.Equal( [ 4 ], await File.ReadAllBytesAsync( path, ct ) );
    }

    [ AvaloniaFact( DisplayName = "A working copy follows its document, keeps its last whole content and takes no name out of its folder" ) ]
    public async Task WorkingCopyFollowsDocumentAsync()
    {
        var root = Path.Combine( TempDirectory, "copies" );
        var document = new MemoryDocument( "notes.txt", [ 1, 2, 3 ] );
        var path = await new PickedDocuments( root ).OpenAsync( document );
        PickedDocuments restarted = new( root )
        {
            Reopen = _ => Task.FromResult<IPickedDocument?>( document )
        };
        document.Replace( [ 4, 5 ] );
        await restarted.RefreshAsync( path );
        Assert.Equal( [ 4, 5 ], await File.ReadAllBytesAsync( path, TestContext.Current.CancellationToken ) );
        Assert.True( restarted.CanWrite( path ) );
        // The same document has the same path, so a source stays protected from its own export.
        Assert.Equal( path, await restarted.PlaceAsync( new MemoryDocument( "notes.txt" ) ) );

        document.Unreadable = true;
        PickedDocuments refused = new( root )
        {
            Reopen = _ => Task.FromResult<IPickedDocument?>( document )
        };
        await refused.RefreshAsync( path );
        Assert.Equal( [ 4, 5 ], await File.ReadAllBytesAsync( path, TestContext.Current.CancellationToken ) );
        Assert.False( refused.CanWrite( path ) );
        await Assert.ThrowsAsync<BookOperationRefusedException>( () => refused.WriteAsync( path, Task.CompletedTask ) );

        var outside = await refused.PlaceAsync( new MemoryDocument( "../../outside.txt" ) );
        Assert.StartsWith( root + Path.DirectorySeparatorChar, Path.GetFullPath( outside ), StringComparison.Ordinal );
        Assert.True( refused.CanWrite( Path.Combine( TempDirectory, "ordinary.txt" ) ) );
    }

    private Book ReadBook( MemoryDocument document )
    {
        var path = Path.Combine( TempDirectory, Guid.NewGuid() + ".epub" );
        File.WriteAllBytes( path, document.Bytes );
        var loading = Book.LoadAsync( path );
        Pump( loading );
        return loading.Result;
    }
}
