using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #650 and #667. Preserve the original CoreSuite.FileOperations cases and assertions with their owner.
public sealed partial class EpubNavigationSuite
{
    [ Fact( DisplayName = "File operations rename with every link, source and CSS URL, remove only unreferenced files with their manifest entries, reorder the spine, add linked documents, and undo each step" ) ]
    public async Task RenamesLinkedResources()
    {
        var book = await ContentsBook( ContentsNavigation );
        book.Resources[ "style.css" ] = [ .. "@import 'base.css';\np { background: url(\"pic.png\"); }"u8 ];
        book.Resources[ "base.css" ] = [ .. "p { margin: 0; }"u8 ];
        book.Resources[ "pic.png" ] = [ .. Convert.FromBase64String( "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" ) ];
        await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' href='style.css'/></head><body><h1>A</h1><p id='detail'>See <a href='b.xhtml#section'>B</a>.</p></body></html>", ct: TestContext.Current.CancellationToken );
        var original = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        Assert.True( await session.RenameResourceAsync( "b.xhtml", "chapter-two.xhtml", ct: TestContext.Current.CancellationToken ) == "chapter-two.xhtml" && !session.Project.After!.Resources.ContainsKey( "b.xhtml" ) && Spine().SequenceEqual( new[] { "a.xhtml", "chapter-two.xhtml" } ) && Source( "nav.xhtml" ).Contains( "<a href=\"chapter-two.xhtml\">Second chapter</a>", StringComparison.Ordinal ) && Source( "a.xhtml" ).Contains( "href='chapter-two.xhtml#section'", StringComparison.Ordinal ) && Source( "package.opf" ).Contains( "href='chapter-two.xhtml'", StringComparison.Ordinal ) && TableOfContents.Rows( session.Project.After!, TableOfContents.Read( session.Project.After! ), TableOfContents.Read( session.Project.After! ).Entries ).All( row => row.Problem is null ),
            "Renaming a document did not move it and every link, the manifest and the table of contents with it" );
        await session.RenameResourceAsync( "pic.png", "picture.png", ct: TestContext.Current.CancellationToken );
        Assert.True( Source( "style.css" ).Contains( "url(\"picture.png\")", StringComparison.Ordinal ) && Source( "style.css" ).StartsWith( "@import 'base.css';", StringComparison.Ordinal ), "Renaming an image did not rewrite its CSS URL" );
        foreach ( var ( operation, message ) in new ( Func<Task>, string )[]
        {
            ( () => session.RenameResourceAsync( "chapter-two.xhtml", "a.xhtml",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.AFileWithThatNameExists, "a.xhtml" ) ),
            ( () => session.RenameResourceAsync( "chapter-two.xhtml", "texts/two.xhtml",ct:TestContext.Current.CancellationToken ), EpubNavigationErrors.EnterAFileName ),
            ( () => session.RenameResourceAsync( "chapter-two.xhtml", "two.html",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.KeepTheFileExtension, ".xhtml" ) ),
            ( () => session.RenameResourceAsync( "package.opf", "book.opf",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.TheFileBelongsToTheContainer, "package.opf" ) ),
            ( () => session.RemoveResourceAsync( "a.xhtml",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.TheFileIsStillReferenced, "a.xhtml", 3, "nav.xhtml" ) ),
            ( () => session.RemoveResourceAsync( "nav.xhtml",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.TheNavigationDocumentCannotBeRemoved, "nav.xhtml" ) ),
            ( () => session.MoveInSpineAsync( "a.xhtml", - 1,ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.TheDocumentCannotMoveFurther, "a.xhtml" ) ),
            ( () => session.MoveInSpineAsync( "extra.xhtml", 1,ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.TheDocumentIsNotInTheSpine, "extra.xhtml" ) ),
            ( () => session.AddDocumentAsync( "notes.css", "Notes", "a.xhtml",ct:TestContext.Current.CancellationToken ), EpubNavigationErrors.ANewDocumentMustBeXhtml ),
            ( () => session.AddDocumentAsync( "a.xhtml", "Again", "a.xhtml",ct:TestContext.Current.CancellationToken ), ErrorText.Format( EpubNavigationErrors.AFileWithThatNameExists, "a.xhtml" ) ),
            ( () => session.AddDocumentAsync( "notes.xhtml", " ", "a.xhtml",ct:TestContext.Current.CancellationToken ), EpubNavigationErrors.EnterADocumentTitle )
        }

        )
        {
            var refusal = await FileOperationRefusal( operation );
            Assert.True( refusal == message, $"Expected the refusal '{message}' but got '{refusal}'" );
        }

        await session.RemoveResourceAsync( "extra.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.True( !session.Project.After!.Resources.ContainsKey( "extra.xhtml" ) && !Source( "package.opf" ).Contains( "extra.xhtml", StringComparison.Ordinal ), "An unreferenced file was not removed with its manifest item" );
        await session.MoveInSpineAsync( "chapter-two.xhtml", - 1, ct: TestContext.Current.CancellationToken );
        Assert.True( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "a.xhtml" } ), "The spine was not reordered" );
        Assert.True( await session.AddDocumentAsync( "appendix.xhtml", "Appendix & notes", "a.xhtml", ct: TestContext.Current.CancellationToken ) == "appendix.xhtml" && Spine().SequenceEqual( new[] { "chapter-two.xhtml", "a.xhtml", "appendix.xhtml" } ) && Source( "appendix.xhtml" ).Contains( "<h1>Appendix &amp; notes</h1>", StringComparison.Ordinal ) && Source( "appendix.xhtml" ).Contains( "href=\"style.css\"", StringComparison.Ordinal ),
            "A new document was not added after the selected one with its title and stylesheet" );
        for ( var step = 0; step < 5; step ++ )
        {
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        }

        var restored = session.Project.After!.Resources;
        Assert.True( restored.Count == original.Count && original.All( pair => restored.TryGetValue( pair.Key, out var bytes ) && bytes.AsSpan().SequenceEqual( pair.Value ) ),
            "Undo did not restore every file byte for byte" );
        return;
        string Source( string path ) => session.Project.After!.GetResourceSource( path );
        string[] Spine() => [ .. session.Project.After!.Documents.Select( document => document.Path ) ];
        async Task<string?> FileOperationRefusal( Func<Task> operation )
        {
            var version = session.ChangeVersion;
            try
            {
                await operation();
            }
            catch ( InvalidDataException error )
            {
                Assert.True( session.ChangeVersion == version, "A refused file operation changed the book" );
                return error.Message;
            }

            return null;
        }
    }
}
