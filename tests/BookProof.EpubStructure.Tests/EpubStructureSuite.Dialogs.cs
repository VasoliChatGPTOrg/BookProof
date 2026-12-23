using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.EpubStructure.Localization;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

// #667 and #581. The package dialogs need a UI thread, not the application's window, so their checks moved here from GuiSuite.Contents,
// GuiSuite.Metadata and GuiSuite.Files with the same assertions.
public sealed partial class EpubStructureSuite
{
    // Issue #44 (EPUB-08, 4d57a3224): the table of contents is edited as a validated hierarchy.
    [ AvaloniaFact( DisplayName = "The contents dialog shows each entry's level, target and spine order, edits entries, and keeps Apply disabled while an entry has a new problem" ) ]
    public async Task EditsContentsEntries()
    {
        Application.Current!.Styles.Add( new EpubStructureModule().CreateStyles() );
        var book = await ContentsBook( """
            <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>Contents</title></head><body>
            <nav epub:type="toc"><ol><li><a href="a.xhtml">Book</a></li><li><a href="b.xhtml">Second chapter</a></li></ol></nav>
            </body></html>
            """ );
        var current = TableOfContents.Read( book );
        using TableOfContentsDialog view = new( new( current, entries => TableOfContents.Rows( book, current, entries ), TableOfContents.Targets( book, current.NavigationPath ) ) );
        var list = view.FindControl<ListBox>( "ContentsEntries" )!;
        var label = view.FindControl<TextBox>( "ContentsLabel" )!;
        var target = view.FindControl<AutoCompleteBox>( "ContentsTarget" )!;
        var problem = view.FindControl<TextBlock>( "ContentsProblem" )!;
        var apply = view.GetLogicalDescendants().OfType<Button>().Single( button => Equals( button.Content, EpubStructureText.ApplyTableOfContents ) );
        Assert.True( list is { ItemCount: 2, SelectedIndex: 0 } && label.Text == "Book" && target.Text == "a.xhtml" && apply.IsEnabled, "The dialog did not show the first entry" );
        Select( 1 );
        Click( "ContentsIndent" );
        Assert.True( view.Candidate().Entries[ 1 ].Depth == 1 && list.SelectedIndex == 1 && label.Text == "Second chapter", "Indent did not nest the selected entry" );

        Click( "ContentsAdd" );
        Assert.True( list is { ItemCount: 3, SelectedIndex: 2 } && !apply.IsEnabled && problem.Text?.Contains( EpubNavigationErrors.EnterATableOfContentsLabel, StringComparison.Ordinal ) == true,
            "A new empty entry did not block Apply: " + problem.Text );
        label.Text = "Start";
        target.Text = "b.xhtml#section";
        Dispatcher.UIThread.RunJobs();
        Assert.True( apply.IsEnabled && problem.Text == "" && view.Candidate().Entries[ 2 ] == new TocEntry( "Start", "b.xhtml#section", 1 ), "Editing the new entry did not resolve its problems" );

        Click( "ContentsUp" );
        Assert.Equal( [ "Book", "Start", "Second chapter" ], view.Candidate().Entries.Select( entry => entry.Label ) );
        Assert.Equal( 1, list.SelectedIndex );
        Select( 0 );
        Click( "ContentsRemove" );
        // The entries nested in a removed one move up a level.
        Assert.Equal( [ ( "Start", 0 ), ( "Second chapter", 0 ) ], view.Candidate().Entries.Select( entry => ( entry.Label, entry.Depth ) ) );
        return;

        void Select( int index )
        {
            list.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
        }

        void Click( string name )
        {
            view.FindControl<Button>( name )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Issue #45 (EPUB-09, eaa5fedea): package metadata is edited without removing the fields the dialog does not know.
    [ AvaloniaFact( DisplayName = "The metadata dialog shows the main fields and every other element, edits single values and keeps the rest unchanged" ) ]
    public void EditsMetadata()
    {
        MetadataForm form = new( "Title", "", "en", "urn:id", [ new( 3, "dc:publisher", "House", true ), new( 4, "link", "", false ) ] );
        using MetadataDialog view = new( form );
        Assert.True( view.Candidate().SameValues( form ) );
        Assert.Equal( "House", Field( "Metadata3" )?.Text );
        Assert.Null( Field( "Metadata4" ) );
        Assert.Equal( "en", Field( "MetadataLanguage" )?.Text );
        Field( "MetadataCreator" )!.Text = "Ana Autor";
        Field( "Metadata3" )!.Text = "New House";
        var candidate = view.Candidate();
        Assert.True( candidate.Creator == "Ana Autor" && candidate.Others[ 0 ].Value == "New House" && candidate.Others[ 1 ] == form.Others[ 1 ] && candidate.Title == "Title",
            "The dialog did not return the edited values" );
        return;

        TextBox? Field( string name ) => view.FindControl<TextBox>( name );
    }

    // Issue #275 (8c5cbcf39, "Choose or import the EPUB cover image") and #63: the command ended with an error report in a book
    // without an image, although the import of one is all that such a book needs.
    [ AvaloniaFact( DisplayName = "The cover dialog of a book without an image offers only the import of one" ) ]
    public void ImportsFirstCover()
    {
        Application.Current!.Styles.Add( new EpubStructureModule().CreateStyles() );
        using BookCoverDialog view = new( new( null, [] ) );
        Assert.True( view.FindControl<ComboBox>( "BookCoverImage" ) is { IsEnabled: false, SelectedItem: null }, "The dialog offers a choice among no images" );
        Assert.False( view.FindControl<Button>( "BookCoverApply" )!.IsEnabled );
        object? result = null;
        view.CloseRequested += chosen => result = chosen;
        view.FindControl<Button>( "BookCoverImport" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.Equal( new BookCoverChoice( null, true ), result );
    }

    // Issue #39 (EPUB-03, fe7d0cf76) and #679. Rename keeps to the file name, while Add also requests a document title.
    [ AvaloniaFact( DisplayName = "The file name dialog asks for a name, and for a new document also its title" ) ]
    public void AsksForFileName()
    {
        using FileNameDialog rename = new( new( EpubStructureText.RenameFile, "second.xhtml" ) );
        Assert.Equal( "second.xhtml", rename.FindControl<TextBox>( "FileName" )?.Text );
        Assert.Null( rename.FindControl<TextBox>( "FileDocumentTitle" ) );
        Assert.Equal( new( "second.xhtml", null ), rename.Candidate() );
        using FileNameDialog add = new( new( EpubStructureText.AddDocument, "new-document.xhtml", EpubStructureText.NewDocumentTitle ) );
        add.FindControl<TextBox>( "FileDocumentTitle" )!.Text = "Appendix";
        Assert.Equal( new( "new-document.xhtml", "Appendix" ), add.Candidate() );
    }
}
