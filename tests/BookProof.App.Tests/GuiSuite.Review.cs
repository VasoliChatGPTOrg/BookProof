using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected StudioWindow ComparisonWorkspace() => OpenComparison( Sample( "original.html" ), Sample( "revision.epub" ) );

    private protected StudioWindow OpenComparison( Book original, Book revision )
    {
        var studio = OpenBooks( original, revision );
        Execute( studio, "view-code" );
        return studio;
    }

    // #656. Verify the labels provided by the Review module on the registered Studio controls.
    private protected ( Book Original, Book Revision ) ReviewBooks( string first = "OCR mistake", string second = "Paragraph twenty:" )
    {
        var original = NavigationBook();
        var revision = Task.Run( async () =>
        {
            var book = NavigationBook();
            await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", first, StringComparison.Ordinal ) );
            await book.ReplaceDocumentSourceAsync( "second.xhtml", book.GetDocumentSource( "second.xhtml" ).Replace( "Paragraph 20:", second, StringComparison.Ordinal ) );
            return book;
        } ).GetAwaiter().GetResult();
        return ( original, revision );
    }

    /// <summary>Two navigation books open in Compare, the revision changed by replacing text in the named documents.</summary>
    private protected StudioWindow OpenNavigationComparison( params ( string Path, string Find, string Replace )[] edits )
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
        var revised = Task.Run( async () =>
        {
            var book = NavigationBook();
            foreach ( var ( path, find, replace ) in edits )
            {
                await book.ReplaceDocumentSourceAsync( path, book.GetDocumentSource( path ).Replace( find, replace ) );
            }

            return book;
        } ).GetAwaiter().GetResult();
        Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
        return studio;
    }

    /// <summary>Two navigation books whose revision changes one word in each chapter, open in Compare.</summary>
    private protected StudioWindow OpenTwoChangeComparison() => OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ) );

    // #323 and #646. Keep the cross-file order from d848807a for both selection and skip navigation.
    private protected ( StudioWindow Studio, ListBox List ) OpenThreeChangeComparison()
    {
        var studio = OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ),
            ( "second.xhtml", "Paragraph 30:", "Paragraph thirty:" ) );
        var list = Find<ListBox>( studio, "StudioChanges" );
        return ( studio, list );
    }

    /// <summary>The two-change comparison with its first change selected through Next.</summary>
    private protected ( StudioWindow Studio, ListBox List, TextChange First ) OpenFirstOfTwoChanges()
    {
        var studio = OpenTwoChangeComparison();
        var list = Find<ListBox>( studio, "StudioChanges" );
        list.SelectedIndex = - 1;
        Execute( studio, "next" );
        return ( studio, list, ( TextChange ) list.SelectedItem! );
    }

    /// <summary>
    /// Requests <paramref name="target"/>'s context menu as a right click or the menu key does, which is when a menu reads
    /// its state, and returns the menu closed again.
    /// </summary>
    private protected static ContextMenu RequestedMenu( Control target )
    {
        var menu = target.ContextMenu!;
        target.RaiseEvent( new ContextRequestedEventArgs() );
        Dispatcher.UIThread.RunJobs();
        menu.Close();
        Dispatcher.UIThread.RunJobs();
        return menu;
    }

    private protected static void SelectChange( ListBox list, TextChange change )
    {
        list.SelectedItem = list.Items.OfType<TextChange>().Single( item => item.Fingerprint == change.Fingerprint );
        Dispatcher.UIThread.RunJobs();
    }

    private protected static ( Dictionary<string, byte[]> Original, Dictionary<string, byte[]> Revision ) SnapshotBooks( StudioWindow studio ) =>
        ( Snapshot( studio.Session.Project.Before! ), Snapshot( studio.Session.Project.After! ) );

    /// <summary>Whether both books still have the snapshot bytes and no draft is pending.</summary>
    private protected static bool BooksPreserved( StudioWindow studio, Dictionary<string, byte[]> original, Dictionary<string, byte[]> revision ) =>
        Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts;
}
