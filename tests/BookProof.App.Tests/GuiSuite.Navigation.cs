using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    /// <summary>Opens two navigation books with a pending draft and without the named preference file left by an earlier test.</summary>
    private protected ( StudioWindow Studio, Func<bool> BooksPreserved, string Store, string Draft ) OpenWithoutPreference( string file )
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var store = Path.Combine( Path.GetDirectoryName( studio.Appearance.SettingsPath )!, file );
        File.Delete( store );
        return ( studio, booksPreserved, store, DraftBefore( studio, "<p", " " ) );
    }

    /// <summary>Runs an export command that saves to the given file, and returns the name and pattern it suggested as "name|pattern".</summary>
    private protected static string? ExportTo( StudioWindow studio, string command, string file )
    {
        string? suggested = null;
        studio.Files.SavePath = ( name, pattern ) =>
        {
            suggested = name + "|" + pattern;
            return Task.FromResult<string?>( file );
        };
        Execute( studio, command );
        return suggested;
    }

    // #726. Layouts are reached from the task picker, not interleaved with the tasks.
    private protected static void ShowPickerLayouts( Control panel )
    {
        var layouts = panel.GetLogicalDescendants().OfType<Button>().Single( button => button.Name == "StudioShowLayouts" );
        layouts.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The rows of one kind that the layout and workspace picker lists when it opens.</summary>
    private protected static Button[] LayoutPickerRows( StudioWindow studio, string kind )
    {
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
        var panel = ( Flyout ) picker.Flyout!;
        panel.ShowAt( picker );
        Dispatcher.UIThread.RunJobs();
        if ( kind == "studio-saved-layout" )
        {
            ShowPickerLayouts( ( Control ) panel.Content! );
        }
        Button[] rows = [ .. ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Where( row => row.Classes.Contains( kind ) ) ];
        panel.Hide();
        return rows;
    }

    /// <summary>The palettes Book colors offers, closing its chooser without applying one.</summary>
    private protected static IReadOnlyList<ViewChoice<string>> OfferedPalettes( StudioWindow studio )
    {
        IReadOnlyList<ViewChoice<string>> offered = [];
        studio.DialogAnswers.BookPalette = Cancelled<IReadOnlyList<ViewChoice<string>>, string?>( palettes => offered = palettes );
        Execute( studio, "book-colors" );
        return offered;
    }

    /// <summary>Selects the Revision file <paramref name="path"/> in the Book tree, as the file commands read their target from it.</summary>
    private protected static void SelectRevisionFile( TreeView tree, string path )
    {
        tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is DocumentLocation { Side: BookSide.Revision, SourceOffset: null, ElementId: null } location && location.Path == path );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A dialog answer that reports the request it was opened with and closes without a result.</summary>
    private protected static Func<TRequest, Task<TResult>> Cancelled<TRequest, TResult>( Action<TRequest> seen ) => request =>
    {
        seen( request );
        return Task.FromResult( default( TResult )! );
    };

    /// <summary>The sample with a second chapter, a contents entry to a missing anchor and one to a missing file, and a file the manifest does not name.</summary>
    private protected static Book StructureBook() => Task.Run( async () =>
    {
        var book = await Book.LoadAsync( Path.Combine( RepositoryRoot, "samples/revision.epub" ) );
        AddSpineDocument( book, "second", "second.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Second</title></head><body>\n<h1 id='start'>Second chapter</h1>\n<h2 id='target-heading'>Target</h2>\n<p>Text.</p></body></html>" );
        book.Resources[ "stray.css" ] = [ .. "p { color: red; }"u8 ];
        return await WithNavigationAsync( book, "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc'><ol>"
                                                + "<li><a href='book.xhtml'>First chapter</a></li><li><a href='second.xhtml'>Second chapter</a><ol><li><a href='second.xhtml#target-heading'>Target</a></li><li><a href='second.xhtml#lost'>Lost</a></li></ol></li>"
                                                + "<li><a href='missing.xhtml'>Missing</a></li></ol></nav></body></html>" );
    } ).GetAwaiter().GetResult();
}
