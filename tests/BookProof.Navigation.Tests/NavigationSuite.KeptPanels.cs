using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

// #62 ("Test large EPUBs/scans for responsive scrolling, memory use, and saving"). The panels are refreshed with each change of the view. In a book of 840,000 words
// (evidence on #63) attaching all their nodes again took seconds, so what did not change has to stay, and what did change has to be shown.
public sealed partial class NavigationSuite
{
    // #728. A title is not an identifier. Keep the package paths and spine order even when the titles coincide.
    [ AvaloniaFact( DisplayName = "Files distinguish identical chapter titles by path in spine order and keep the last valid title" ) ]
    public async Task DuplicateFileTitles()
    {
        const string first = "z/one.xhtml";
        const string next = "a/one.xhtml";
        EditingSession session = new();
        session.SetBook( Revision, await ChapterBook( ( first, "<p>One</p>" ), ( next, "<p>Two</p>" ) ) );
        ResourceExplorer explorer = new( () => session );
        TreeView tree = new();
        foreach ( var path in new[] { first, next } )
        {
            var draft = session.Open( Revision, path );
            draft.Update( draft.Draft.Replace( $"<title>{path}</title>", "<title>Shared long chapter title that occupies the entire first line</title>", StringComparison.Ordinal ) );
        }
        explorer.Refresh( tree, null );
        Assert.Equal( [ first, next ], Paths( tree ) );
        foreach ( var path in Paths( tree ) )
        {
            var caption = Assert.IsType<string>( FileNode( tree, path ).Header );
            Assert.Contains( "Shared", caption, StringComparison.Ordinal );
            Assert.Contains( path, caption, StringComparison.Ordinal );
            var template = FileNode( tree, path ).HeaderTemplate!;
            var stack = Assert.IsType<StackPanel>( template.Build( caption ) );
            var detail = Assert.IsType<TextBlock>( stack.Children[ 1 ] );
            Assert.Equal( path, detail.Text );
            Assert.Equal( TextWrapping.Wrap, detail.TextWrapping );
        }
        var selected = FileNode( tree, next );
        session.Open( Revision, first ).Update( "<html" );
        explorer.Refresh( tree, null );
        Assert.Contains( "Shared", Assert.IsType<string>( FileNode( tree, first ).Header ), StringComparison.Ordinal );
        Assert.Same( selected, FileNode( tree, next ) );
    }

    private const string Second = "second.xhtml";

    [ AvaloniaFact( DisplayName = "The resource tree keeps the nodes of files that did not change and shows the headings of a draft" ) ]
    public async Task ResourceTreeKeepsUnchangedFiles()
    {
        var session = await TwoFilesAsync();
        ResourceExplorer explorer = new( () => session );
        TreeView tree = new();
        explorer.Refresh( tree, null );
        var first = FileNode( tree, Chapter );
        var second = FileNode( tree, Second );
        var created = explorer.CreatedNodes;
        Assert.Equal( [ "h1 #one · One" ], Headings( first ) );
        second.IsExpanded = true;
        explorer.Refresh( tree, null );
        Assert.Equal( created, explorer.CreatedNodes );
        Assert.Same( first, FileNode( tree, Chapter ) );

        // Only the file with the draft gets new nodes: itself and its two headings. It stays open, and its neighbour stays the same control.
        var buffer = session.Open( Revision, Second );
        buffer.Update( buffer.Draft.Replace( "<h1 id='two'>Two</h1>", "<h1 id='two'>Two</h1><h2 id='more'>More</h2>", StringComparison.Ordinal ) );
        explorer.Refresh( tree, null );
        Assert.Equal( created + 3, explorer.CreatedNodes );
        Assert.Same( first, FileNode( tree, Chapter ) );
        var changed = FileNode( tree, Second );
        Assert.NotSame( second, changed );
        Assert.True( changed.IsExpanded );
        Assert.Equal( [ "h1 #two · Two", "h2 #more · More" ], Headings( changed ) );
        Assert.Equal( [ Chapter, Second ], Paths( tree ) );

        // #728 and #730. Reflect the heading in Files without renaming the package entry or rewriting its metadata.
        buffer.Update( buffer.Draft.Replace( ">Two</h1>", ">Drugo  <em>poglavlje</em></h1>", StringComparison.Ordinal ) );
        explorer.Refresh( tree, null );
        var caption = Assert.IsType<string>( FileNode( tree, Second ).Header );
        Assert.EndsWith( "Drugo poglavlje\n" + Second, caption, StringComparison.Ordinal );
        Assert.Same( first, FileNode( tree, Chapter ) );

        // #732. Missing end tags must flag the exact file without replacing its valid title or outline.
        var valid = buffer.Draft;
        var file = FileNode( tree, Second );
        buffer.Update( valid.Replace( "</h1>", "", StringComparison.Ordinal ) );
        explorer.RefreshDiagnostics( tree );
        var error = Assert.IsType<string>( buffer.Error );
        Assert.Same( file, FileNode( tree, Second ) );
        Assert.Equal( caption, file.Header );
        Assert.Equal( error, AutomationProperties.GetHelpText( file ) );
        Assert.Contains( error, Assert.IsType<string>( ToolTip.GetTip( file ) ), StringComparison.Ordinal );
        var header = Assert.IsType<StackPanel>( file.HeaderTemplate!.Build( caption ) );
        Assert.Equal( error, Assert.IsType<TextBlock>( header.Children.Last() ).Text );
        Assert.True( string.IsNullOrEmpty( AutomationProperties.GetHelpText( first ) ) );
        buffer.Update( valid );
        explorer.RefreshDiagnostics( tree );
        Assert.True( string.IsNullOrEmpty( AutomationProperties.GetHelpText( file ) ) );
        Assert.DoesNotContain( error, Assert.IsType<string>( ToolTip.GetTip( file ) ), StringComparison.Ordinal );
        var restored = Assert.IsType<StackPanel>( file.HeaderTemplate!.Build( caption ) );
        Assert.Equal( Second, Assert.IsType<TextBlock>( restored.Children.Last() ).Text );
    }

    [ AvaloniaFact( DisplayName = "The resource tree follows another book, the original beside it and the folders that the reader closed" ) ]
    public async Task ResourceTreeFollowsBooks()
    {
        var session = await TwoFilesAsync();
        ResourceExplorer explorer = new( () => session );
        TreeView tree = new();
        explorer.Refresh( tree, null );
        var root = Assert.IsType<TreeViewItem>( Assert.Single( tree.Items ) );
        var text = root.Items.OfType<TreeViewItem>().First( folder => folder.IsExpanded );
        text.IsExpanded = false;
        session.Workspace.ActivePath = null;
        tree.SelectedItem = null;

        // A file between two others takes its place in the order; those of the book before are gone.
        session.SetBook( Revision, await ChapterBook( ( Chapter, "<h1>One</h1>" ), ( "between.xhtml", "<h1>Between</h1>" ), ( Second, "<h1>Two</h1>" ) ) );
        session.SetBook( BookSide.Original, await ChapterBook( ( "old.xhtml", "<h1>Old</h1>" ) ) );
        session.Workspace.ActivePath = null;
        explorer.Refresh( tree, null );
        Assert.Equal( 2, tree.ItemCount );
        Assert.Same( root, tree.Items[ 0 ] );
        Assert.False( text.IsExpanded );
        Assert.Equal( [ Chapter, "between.xhtml", Second, "old.xhtml" ], Paths( tree ) );

        session.SetBook( Revision, await ChapterBook( ( Second, "<h1>Two</h1>" ) ) );
        explorer.Refresh( tree, null );
        Assert.Equal( [ Second, "old.xhtml" ], Paths( tree ) );
    }

    [ AvaloniaFact( DisplayName = "The resource tree keeps the chosen resource and heading over a refresh" ) ]
    public async Task ResourceTreeKeepsSelection()
    {
        var session = await TwoFilesAsync();
        session.Workspace.ActivePath = Second;
        ResourceExplorer explorer = new( () => session );
        TreeView tree = new();
        explorer.Refresh( tree, null );
        Assert.Same( FileNode( tree, Second ), tree.SelectedItem );
        var heading = FileNode( tree, Second ).Items.OfType<TreeViewItem>().Single();
        tree.SelectedItem = heading;
        explorer.Refresh( tree, null );
        Assert.Same( heading, tree.SelectedItem );

        // A resource without a document stays chosen while it is inspected, and not after that.
        var package = Nodes( tree ).First( node => node.Tag is ExplorerResource );
        tree.SelectedItem = package;
        explorer.Refresh( tree, ( ExplorerResource ) package.Tag! );
        Assert.Same( package, tree.SelectedItem );
        explorer.Refresh( tree, null );
        Assert.Same( FileNode( tree, Second ), tree.SelectedItem );
    }

    [ AvaloniaFact( DisplayName = "The notes panel keeps its rows and its selection while the notes stay the same and lists the notes of an applied change" ) ]
    public async Task NotesKeepUnchangedRows()
    {
        const string note = "<p>Text<a id='r1' epub:type='noteref' href='#n1'>1</a>.</p><aside id='n1' epub:type='footnote'><p>First note</p></aside>";
        var session = new EditingSession();
        session.SetBook( Revision, await NoteBook( note ) );
        using BookView view = new( session );
        NotesPanel panel = new( view, new( view ) );
        var list = panel.Build().Children.OfType<ListBox>().Single();
        panel.Refresh();
        var row = Assert.IsType<ListBoxItem>( Assert.Single( list.Items ) );
        list.SelectedItem = row;
        panel.Refresh();
        Assert.Same( row, Assert.Single( list.Items ) );
        Assert.Same( row, list.SelectedItem );

        // The same book object with another text: what was read before no longer counts, and the chosen note stays chosen.
        var book = session.Project.After!;
        await book.ReplaceDocumentSourceAsync( Chapter,
            book.GetDocumentSource( Chapter ).Replace( "</body>", "<p>More<a id='r2' epub:type='noteref' href='#gone'>2</a>.</p></body>", StringComparison.Ordinal ),
            TestContext.Current.CancellationToken );
        panel.Refresh();
        Assert.Equal( [ NoteProblem.None, NoteProblem.MissingNote ], list.Items.OfType<ListBoxItem>().Select( item => ( ( NoteEntry ) item.Tag! ).Problem ) );
        Assert.Equal( "1", ( ( NoteEntry ) ( ( ListBoxItem ) list.SelectedItem! ).Tag! ).Label );
    }

    private static Task<Book> NoteBook( string body ) => SpineBook( "notes.epub",
        [ ( Chapter, $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body>{body}</body></html>" ) ] );

    private static async Task<EditingSession> TwoFilesAsync()
    {
        EditingSession session = new();
        session.SetBook( Revision, await ChapterBook( ( Chapter, "<h1 id='one'>One</h1>" ), ( Second, "<h1 id='two'>Two</h1>" ) ) );
        return session;
    }

    private static IEnumerable<TreeViewItem> Nodes( ItemsControl parent ) => parent.Items.OfType<TreeViewItem>().SelectMany( node => Nodes( node ).Prepend( node ) );

    private static TreeViewItem FileNode( TreeView tree, string path ) =>
        Nodes( tree ).Single( node => node.Tag is DocumentLocation { Side: Revision } place && place.Path == path );

    private static string[] Paths( TreeView tree ) => [ .. Nodes( tree ).Select( node => node.Tag ).OfType<DocumentLocation>().Select( place => place.Path )
        .Where( path => path.EndsWith( ".xhtml", StringComparison.Ordinal ) ) ];

    private static IEnumerable<string?> Headings( TreeViewItem file ) => file.Items.OfType<TreeViewItem>().Select( heading => heading.Header as string );
}
