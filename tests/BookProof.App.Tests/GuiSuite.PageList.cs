using System.Text;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private static string NavigationSource( StudioWindow studio ) => studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );

    /// <summary>A dialog answer that reports the request it was opened with and closes without a result.</summary>
    private static Func<TRequest, Task<TResult>> Cancelled<TRequest, TResult>( Action<TRequest> seen ) => request =>
    {
        seen( request );
        return Task.FromResult( default( TResult )! );
    };

    /// <summary>Undoes the given number of steps, checks that the package bytes are back and closes the session.</summary>
    private static void UndoRestoresPackage( StudioWindow studio, string package, byte[] original, int steps )
    {
        for ( var step = 0; step < steps; step ++ )
        {
            Execute( studio, "undo" );
        }

        Check( studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ), "Undo did not restore the package" );
        studio.CloseTestSession();
    }

    /// <summary>The contents fixture open as the revision, with its package path and package bytes as opened.</summary>
    private ( StudioWindow Studio, string Package, byte[] Original ) OpenContentsPackage()
    {
        var studio = OpenRevision( ContentsBook() );
        var package = studio.Session.Project.After!.PackagePath!;
        return ( studio, package, [ .. studio.Session.Project.After!.Resources[ package ] ] );
    }

    private void PageListChecks()
    {
        Test( "Page list offers the book's page markers, cancels without edits and applies one undoable page-list nav beside the toc",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            var original = NavigationSource( studio );
            PageListDialogRequest? offered = null;
            studio.DialogAnswers.PageList = Cancelled<PageListDialogRequest, ImmutableArray<PageListEntry>?>( request => offered = request );
            Execute( studio, "page-list" );
            Check( offered is { Entries.IsEmpty: true } && offered.Markers.SequenceEqual( [ new PageListEntry( "1", "book.xhtml#page1" ), new( "2", "book.xhtml#page2" ), new( "3", "book.xhtml#page3" ) ] ) && NavigationSource( studio ) == original,
                "The page list did not offer the marker or changed the navigation on cancel: " + ( offered is null ? studio.GlobalStatus.Text : string.Join( " ", offered.Markers ) ) );

            studio.DialogAnswers.PageList = request => Task.FromResult<ImmutableArray<PageListEntry>?>( request.Markers );
            Execute( studio, "page-list" );
            Check( NavigationSource( studio ).Contains( "<li><a href=\"book.xhtml#page3\">3</a></li>" ) && NavigationSource( studio ).Contains( "epub:type='toc'" )
                && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.PageListChanged, 3 ),
                "The page list was not applied: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( NavigationSource( studio ) == original, "Undo did not remove the page list" );
        } );

        Test( "Book cover chooses an existing image or imports a file, keeps the shared image and its text, cancels without edits and undoes",
            () =>
        {
            var book = ContentsBook();
            book.Resources[ "shared.png" ] = [ .. Convert.FromBase64String( GuiImagePng ) ];
            var studio = OpenRevision( book );
            var package = studio.Session.Project.After!.PackagePath!;
            var original = studio.Session.Project.After!.Resources[ package ].ToArray();
            BookCoverState? offered = null;
            studio.DialogAnswers.BookCover = Cancelled<BookCoverState, BookCoverChoice?>( state => offered = state );
            Execute( studio, "book-cover" );
            Check( offered is { Path: null } && offered.Candidates.Contains( "shared.png" ) && studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ),
                "Cancelling changed the package or the image was not offered" );

            studio.DialogAnswers.BookCover = _ => Task.FromResult<BookCoverChoice?>( new( "shared.png", false ) );
            Execute( studio, "book-cover" );
            Check( BookCover.Read( studio.Session.Project.After! ).Path == "shared.png" && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.BookCoverChanged, "shared.png" ),
                "The existing image did not become the cover: " + studio.GlobalStatus.Text );

            var file = Path.Combine( TempDirectory, "new-cover.png" );
            File.WriteAllBytes( file, Convert.FromBase64String( GuiImagePng ) );
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
            studio.DialogAnswers.BookCover = _ => Task.FromResult<BookCoverChoice?>( new( null, true ) );
            Execute( studio, "book-cover" );
            Check( BookCover.Read( studio.Session.Project.After! ).Path is { } imported && imported != "shared.png" && studio.Session.Project.After!.Resources.ContainsKey( "shared.png" ),
                "The imported image did not replace the cover while keeping the shared image" );
            UndoRestoresPackage( studio, package, original, 2 );
        } );

        Test( "Manifest editor renames an ID with its spine reference, cancels without edits and undoes",
            () =>
        {
            var ( studio, package, original ) = OpenContentsPackage();
            ManifestForm? offered = null;
            studio.DialogAnswers.Manifest = Cancelled<ManifestForm, ImmutableArray<ManifestItem>?>( form => offered = form );
            Execute( studio, "edit-manifest" );
            Check( offered is { Items.Length: > 0 } && studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ), "Cancelling changed the package" );

            var first = offered!.Items[ 0 ];
            studio.DialogAnswers.Manifest = form => Task.FromResult<ImmutableArray<ManifestItem>?>( [ .. form.Items.Select( ( item, index ) => index == 0 ? item with
            {
                Id = "renamed-first"
            } : item ) ] );
            Execute( studio, "edit-manifest" );
            var opf = Encoding.UTF8.GetString( [ .. studio.Session.Project.After!.Resources[ package ] ] );
            Check( opf.Contains( "\"renamed-first\"" ) && !opf.Contains( "idref=\"" + first.Id + "\"" ) && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.ManifestChanged, 1 ),
                "The renamed ID or its references were not written: " + studio.GlobalStatus.Text );
            UndoRestoresPackage( studio, package, original, 1 );
        } );
    }
}
