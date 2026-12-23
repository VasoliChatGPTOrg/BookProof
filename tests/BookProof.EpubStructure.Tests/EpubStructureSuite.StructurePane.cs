using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubStructure.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

// Issue #463 ("Use actual shared document session, show linked but distinct TOC/spine/manifest/DOM nodes and stable IDs; synchronize selection,
// exact navigation and effective metadata, resource references and invalid links"). The Structure pane shows them beside the text. Its checks run
// without the application, with the real commands and the real editor of the structure. The GUI suite shows the pane in the workspace.
public sealed partial class EpubStructureSuite
{
    private const string Notes = "text/notes.xhtml";
    private const string One = "text/one.xhtml";
    private const string Two = "text/two.xhtml";
    private const string Css = "book.css";
    private const string Picture = "images/pic.png";

    private const string FirstChapter = """
        <h1>One</h1>
        <p>To <a href="two.xhtml#part">the part</a> and <a href="two.xhtml">two</a>.</p>
        <p><img src="../images/pic.png" alt="A picture"/></p>
        <p>To <a href="two.xhtml#lost">a lost place</a> and <a href="none.xhtml">nowhere</a>.</p>
        """;

    private const string SecondChapter = """<h1>Two</h1><p>Before</p><h2 id="part">Part</h2><p>After the <a href="one.xhtml">first</a>.</p>""";

    /// <summary>Two chapters and notes with a stylesheet and a picture. The contents name a part of the second chapter and a file that is missing.</summary>
    private static Task<Book> LinkedBook( string language = "" )
    {
        var files = new Dictionary<string, string>
        {
            [ "package.opf" ] = """
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:language>en</dc:language></metadata><manifest>
                <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/><item id="one" href="text/one.xhtml" media-type="application/xhtml+xml"/>
                <item id="two" href="text/two.xhtml" media-type="application/xhtml+xml"/><item id="notes" href="text/notes.xhtml" media-type="application/xhtml+xml"/>
                <item id="css" href="book.css" media-type="text/css"/><item id="pic" href="images/pic.png" media-type="image/png"/>
                </manifest><spine><itemref idref="one"/><itemref idref="two"/><itemref idref="notes" linear="no"/></spine></package>
                """,
            [ "nav.xhtml" ] = """
                <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>Contents</title></head><body><nav epub:type="toc"><ol>
                <li><a href="text/one.xhtml">One</a></li><li><a href="text/two.xhtml">Two</a><ol><li><a href="text/two.xhtml#part">Part</a></li></ol></li><li><a href="text/gone.xhtml">Gone</a></li>
                </ol></nav></body></html>
                """,
            [ One ] = Chapter( "One", FirstChapter, "" ),
            [ Two ] = Chapter( "Two", SecondChapter, language ),
            [ Notes ] = Chapter( "Notes", "<p>Notes</p>", "" ),
            [ Css ] = "p { background: url(images/pic.png); }",
            [ Picture ] = "picture"
        };
        return EpubBook( "linked.epub", "package.opf", files );

        static string Chapter( string title, string body, string language ) =>
            $"""<html xmlns="http://www.w3.org/1999/xhtml"{language}><head><title>{title}</title><link rel="stylesheet" href="../book.css"/></head><body>{body}</body></html>""";
    }

    /// <summary>The pane over a session with the editor and the commands of the structure. The log keeps what the reader is shown.</summary>
    private sealed class StructureCase : IStructurePaneHost, IDisposable
    {
        private readonly FileHost _files;
        private readonly CommandRegistry<ICommandDeclaration> _router = new( () => null, () => [] );

        internal StructureCase( EditingSession session, EpubStructureSession view )
        {
            var styles = Application.Current!.Styles;
            styles.Add( new StudioMetrics() );
            styles.Add( new EpubStructureModule().CreateStyles() );
            _files = new( session, view );
            var editor = _files.Editor;
            editor.RegisterContents( _router, () => Task.CompletedTask );
            editor.RegisterPackage( _router );
            new EpubFileCommands( () => view, () => null, key => key ).Register( _router, editor.ChangeFileAsync, _ => Task.CompletedTask, editor.InsertSectionBreakAsync, editor.MoveSelectedBlocksAsync, () => null );
            Events = new( error => _files.Log.Add( "failed " + error.Message ) );
            NameScope names = new();
            Pane = new( this, editor, names );
            Window = new( Pane.Content, names, "StudioStructure", Events.WhenIdle );
        }

        internal StructurePanel Pane { get; }

        internal PaneWindow Window { get; }

        /// <summary>What the lists have chosen: the entry of the contents, the place in the reading order and the file.</summary>
        internal ( string? Contents, string? Spine, string? File ) Chosen => ( Window.Chosen( "Contents" ), Window.Chosen( "Spine" ), Window.Chosen( "Files" ) );

        public EditingSession Session
        {
            get => _files.Session;
            set => _files.Session = value;
        }

        public StructurePlace? Caret { get; private set; }

        public EventWork Events { get; }

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Task.CompletedTask;

        public bool Available( string command ) => _router.Unavailable( command ) is null;

        public void StartCommand( string id ) => Events.Start( () => _router.ExecuteAsync( id ) );

        public void Report( string message ) => _files.Log.Add( message );

        /// <summary>Answers the name dialog of the next command.</summary>
        internal string Name
        {
            set => _files.Name = _ => value;
        }

        /// <summary>Runs after the pane has opened a place.</summary>
        internal Func<DocumentLocation, Task> Opened
        {
            set => _files.Opened = value;
        }

        internal string[] Shown() => _files.Shown();

        internal Task RefreshAsync()
        {
            Pane.Refresh();
            return Events.WhenIdle();
        }

        /// <summary>Puts the caret at a text of the revision, as the editors would, and returns what the pane chooses for it.</summary>
        internal async Task<( string? Contents, string? Spine, string? File )> MoveCaretAsync( string path, string text )
        {
            var source = Session.Open( BookSide.Revision, path ).Draft;
            Caret = new( path, source, source.IndexOf( text, StringComparison.Ordinal ) );
            await RefreshAsync();
            return Chosen;
        }

        /// <summary>The focus comes to a list whose row is chosen already.</summary>
        internal void Turn( string list ) => Window.Find<ListBox>( list ).RaiseEvent( new FocusChangedEventArgs( InputElement.GotFocusEvent ) );

        public void Dispose()
        {
            Window.Dispose();
            Pane.Dispose();
        }
    }

    private static Task WithPane( Book book, Func<StructureCase, EditingSession, Task> verify ) => WithRevision( async ( view, session ) =>
    {
        session.SetBook( BookSide.Revision, book );
        using StructureCase shown = new( session, view );
        await shown.RefreshAsync();
        await verify( shown, session );
    } );

    private static string SpineRow( int number, string path ) => ControlsText.Format( EpubStructureText.StructureOverviewSpineRow, number, path );

    private static string Problem( string row, string problem ) => ControlsText.Format( EpubStructureText.StructureOverviewProblemRow, row, problem );

    private static string Broken( string file, int links ) => Problem( file, ControlsText.Format( EpubStructureText.StructureBrokenLinks, links ) );

    [ AvaloniaFact( DisplayName = "The Structure pane lists contents, reading order, files, blocks and links and follows one choice across them" ) ]
    public async Task StructurePaneFollowsOneChoice() => await WithPane( await LinkedBook( " xml:lang=\"sr\"" ),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        var version = session.ChangeVersion;
        Assert.Equal( [ "One", "Two", "Part" ], pane.Rows( "Contents" )[ .. 3 ] );
        Assert.StartsWith( "Gone", pane.Rows( "Contents" )[ 3 ], StringComparison.Ordinal );
        Assert.Equal( [ SpineRow( 1, One ), SpineRow( 2, Two ), SpineRow( 3, Notes ) ], pane.Rows( "Spine" ) );
        Assert.Equal( [ Broken( "nav.xhtml", 1 ), Broken( One, 2 ), Two, Notes, Css, Picture ], pane.Rows( "Files" ) );
        Assert.Equal( ( "One", SpineRow( 1, One ), Broken( One, 2 ) ), shown.Chosen );
        Assert.Equal( [ "h1 · One", "p · To the part and two.", "p", "p · To a lost place and nowhere." ], pane.Rows( "Blocks" ) );
        Assert.Equal( ControlsText.Format( EpubStructureText.StructureOverviewSummary, 4, 3, 6, 3 ), pane.Text( "Summary" ) );

        await pane.ChooseAsync( "Files", Two );
        Assert.Equal( ( "Two", SpineRow( 2, Two ), Two ), shown.Chosen );
        Assert.Equal( [ "h1 · Two", "p · Before", "h2#part · Part", "p · After the first." ], pane.Rows( "Blocks" ) );
        Assert.Equal( $"{Two} · two · application/xhtml+xml · {ControlsText.Format( EpubStructureText.StructureTitle, "Two" )} · {ControlsText.Format( EpubStructureText.StructureLanguage, "sr" )}", pane.Text( "Details" ) );

        // An entry of the contents leads to its own block. A file outside the reading order has no place in it.
        await pane.ChooseAsync( "Contents", "Part" );
        Assert.Equal( ( "Part", SpineRow( 2, Two ), Two ), shown.Chosen );
        Assert.Equal( "h2#part · Part", pane.Chosen( "Blocks" ) );
        await pane.ChooseAsync( "Files", Css );
        Assert.Equal( ( null, null, Css ), shown.Chosen );
        Assert.True( pane.Visible( "BlocksEmpty" ) && !pane.Visible( "Blocks" ) && !pane.Enabled( "Split" ), "A stylesheet offers blocks" );
        await pane.ChooseAsync( "Spine", SpineRow( 3, Notes ) );
        Assert.Equal( $"{Notes} · notes · application/xhtml+xml · {EpubStructureText.StructureNotLinear} · {ControlsText.Format( EpubStructureText.StructureTitle, "Notes" )} · {ControlsText.Format( EpubStructureText.StructureLanguage, "en" )}",
            pane.Text( "Details" ) );
        Assert.Equal( version, session.ChangeVersion );
    } );

    // "exact navigation", "resource references and invalid links". The broken links come first, each at its own place. The links between two
    // files share a row that opens one place after another.
    [ AvaloniaFact( DisplayName = "The Structure pane opens the exact place of a node, a block and each link" ) ]
    public async Task StructurePaneOpensExactPlaces() => await WithPane( await LinkedBook(),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        string[] links =
        [
            Problem( "two.xhtml#lost", ErrorText.Format( EpubStructureErrors.StructureElementMissing, Two, "lost" ) ),
            Problem( "none.xhtml", ErrorText.Format( EpubStructureErrors.StructureFileMissing, "text/none.xhtml" ) ),
            Uses( Css, 1 ),
            Uses( Picture, 1 ),
            Uses( Two, 2 ),
            UsedBy( "nav.xhtml", 1 ),
            UsedBy( Two, 1 )
        ];
        Assert.Equal( links, pane.Rows( "Links" ) );
        await OpensAsync( One );
        await pane.ChooseAsync( "Links", "none.xhtml" );
        await OpensAsync( One + " at none.xhtml\">nowhere" );
        await pane.ChooseAsync( "Links", links[ 4 ] );
        await OpensAsync( One + " at two.xhtml#part\">the part" );
        await OpensAsync( One + " at two.xhtml\">two" );
        await OpensAsync( One + " at two.xhtml#part\">the part" );
        await pane.ChooseAsync( "Links", links[ 6 ] );
        await OpensAsync( Two + " at one.xhtml\">first" );
        await pane.ChooseAsync( "Blocks", "p · To the part" );
        await OpensAsync( One + " at <p>To " );
        await pane.ChooseAsync( "Contents", "Part" );
        await OpensAsync( Two + "#part" );

        // The row of the reading order was chosen with the entry of the contents. Its own place is the start of the document.
        shown.Turn( "Spine" );
        await OpensAsync( Two );
        await pane.ChooseAsync( "Contents", "Gone" );
        Assert.False( pane.Enabled( "GoTo" ), "A missing file can be opened" );
        await pane.ChooseAsync( "Files", Picture );
        await pane.PressAsync( "GoTo" );
        Assert.Equal( [ $"show Revision {Picture}  True", ControlsText.Format( EpubStructureText.StructureOpened, Picture ) ], shown.Shown() );
        Assert.False( session.CanUndo );
        return;

        async Task OpensAsync( string place )
        {
            await pane.PressAsync( "GoTo" );
            Assert.Equal( [ "open " + place, ControlsText.Format( EpubStructureText.StructureOpened, place.Split( ' ', '#' )[ 0 ] ) ], shown.Shown() );
        }
    } );

    private static string Uses( string file, int links ) => ControlsText.Format( EpubStructureText.StructureUses, file, links );

    private static string UsedBy( string file, int links ) => ControlsText.Format( EpubStructureText.StructureUsedBy, file, links );
    // "synchronize selection". The caret chooses its document, its entry of the contents and its block. What the reader chose in the pane stays
    // while the caret stays, also when the pane itself takes the caret to a place.
    [ AvaloniaFact( DisplayName = "The Structure pane follows the caret and keeps a choice while the caret stays" ) ]
    public async Task StructurePaneFollowsTheCaret() => await WithPane( await LinkedBook(),
        async ( shown, _ ) =>
    {
        var pane = shown.Window;
        Assert.Equal( ( "Part", SpineRow( 2, Two ), Two ), await shown.MoveCaretAsync( Two, "After the" ) );
        Assert.Equal( "p · After the first.", pane.Chosen( "Blocks" ) );
        await shown.MoveCaretAsync( Two, "Before" );
        Assert.Equal( ( "Two", "p · Before" ), ( pane.Chosen( "Contents" ), pane.Chosen( "Blocks" ) ) );
        await pane.ChooseAsync( "Files", Picture );
        await shown.RefreshAsync();
        Assert.Equal( Picture, pane.Chosen( "Files" ) );

        // The picture is used by the first chapter and by the stylesheet. The caret goes to the first one, and the list of its users stays.
        Assert.Equal( [ UsedBy( Css, 1 ), UsedBy( One, 1 ) ], pane.Rows( "Links" ) );
        shown.Opened = location => shown.MoveCaretAsync( location.Path, "url(" );
        await pane.ChooseAsync( "Links", UsedBy( Css, 1 ) );
        await pane.PressAsync( "GoTo" );
        await shown.RefreshAsync();
        Assert.Equal( ( Picture, UsedBy( Css, 1 ) ), ( pane.Chosen( "Files" ), pane.Chosen( "Links" ) ) );
        await shown.MoveCaretAsync( Css, "images" );
        Assert.Equal( Css, pane.Chosen( "Files" ) );
    } );

    // "draft preservation". The pane reads valid drafts and says which draft has an error. An exact place in a text that has changed since is
    // refused, and the document itself opens so that the error can be mended.
    [ AvaloniaFact( DisplayName = "The Structure pane shows valid drafts, names an invalid one and opens no place that has moved" ) ]
    public async Task StructurePaneReadsDrafts() => await WithPane( await LinkedBook(),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        await pane.ChooseAsync( "Links", "none.xhtml" );
        var chapter = session.Open( BookSide.Revision, One );
        session.UpdateDraft( chapter, chapter.Draft.Replace( "none.xhtml", "notes.xhtml", StringComparison.Ordinal ).Replace( "<h1>One", "<h1>The first", StringComparison.Ordinal ) );
        await shown.RefreshAsync();
        Assert.Equal( [ Broken( One, 1 ), "h1 · The first" ], [ pane.Rows( "Files" )[ 1 ], pane.Rows( "Blocks" )[ 0 ] ] );
        Assert.Contains( Uses( Notes, 1 ), pane.Rows( "Links" ) );

        var package = session.Open( BookSide.Revision, "package.opf" );
        session.UpdateDraft( package, package.Draft.Replace( "<itemref idref=\"notes\" linear=\"no\"/>", "", StringComparison.Ordinal ) );
        await shown.RefreshAsync();
        Assert.Equal( [ SpineRow( 1, One ), SpineRow( 2, Two ) ], pane.Rows( "Spine" ) );
        Assert.False( pane.Visible( "Drafts" ), pane.Text( "Drafts" ) );

        var valid = chapter.Draft;
        session.UpdateDraft( chapter, valid.Replace( "</h1>", "", StringComparison.Ordinal ) );
        await shown.RefreshAsync();
        Assert.Equal( ControlsText.Format( EpubStructureText.StructureDraftInvalid, One ), pane.Text( "Drafts" ) );
        Assert.Equal( "h1 · The first", pane.Rows( "Blocks" )[ 0 ] );
        await pane.ChooseAsync( "Blocks", "p · To the part" );
        Assert.True( !pane.Enabled( "BlocksToNext" ) && !pane.Enabled( "Split" ), "Blocks of an invalid draft can be changed" );
        await pane.PressAsync( "GoTo" );
        Assert.Equal( [ ControlsText.Format( EpubStructureText.StructurePlaceChanged, One ) ], shown.Shown() );
        shown.Turn( "Files" );
        await pane.PressAsync( "GoTo" );
        Assert.Equal( [ "open " + One, ControlsText.Format( EpubStructureText.StructureOpened, One ) ], shown.Shown() );

        session.UpdateDraft( chapter, valid );
        await shown.RefreshAsync();
        Assert.True( !pane.Visible( "Drafts" ) && pane.Enabled( "BlocksToNext" ) && !session.CanUndo );
    } );

    // "Reorder/split/merge/rename ... through existing or individually tracked atomic operations; update nav and links safely, all relevant
    // workspaces reflect changes. Test move across chapters, ... Undo". The commands act on the chosen file and blocks, whatever is selected in
    // Book. The file stays chosen under its new name and in its new place.
    [ AvaloniaFact( DisplayName = "The Structure pane changes the chosen file and blocks in single steps and shows each change and its Undo" ) ]
    public async Task StructurePaneChangesTheBook() => await WithPane( await LinkedBook(),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        string[] before = [ SpineRow( 1, One ), SpineRow( 2, Two ), SpineRow( 3, Notes ) ];
        Assert.Equal( ( false, true, true ), Offered() );
        await pane.ChooseAsync( "Spine", before[ 1 ] );
        await PressAsync( "MoveLater" );
        Assert.Equal( [ SpineRow( 1, One ), SpineRow( 2, Notes ), SpineRow( 3, Two ) ], pane.Rows( "Spine" ) );
        Assert.Equal( ( "Two", SpineRow( 3, Two ), Two ), shown.Chosen );
        Assert.Equal( ( true, false, false ), Offered() );
        await PressAsync( "MoveEarlier" );
        Assert.Equal( before, pane.Rows( "Spine" ) );

        shown.Name = "second.xhtml";
        await PressAsync( "Rename" );
        const string renamed = "text/second.xhtml";
        Assert.Equal( ( "Two", SpineRow( 2, renamed ), renamed ), shown.Chosen );
        await ChosenAsync( One );
        Assert.Contains( Uses( renamed, 2 ), pane.Rows( "Links" ) );

        // The part moves to the notes with its paragraph. The entry of the contents and the link of the first chapter lead there.
        await pane.ChooseAsync( "Contents", "Part" );
        pane.Find<ListBox>( "Blocks" ).Selection.Select( 3 );
        await PressAsync( "BlocksToNext" );
        Assert.Equal( ( "Part", SpineRow( 3, Notes ), Notes ), await ChosenAsync( Notes ) );
        Assert.Equal( [ "h2#part · Part", "p · After the first.", "p · Notes" ], pane.Rows( "Blocks" ) );
        Assert.Equal( [ Uses( Css, 1 ), Uses( One, 1 ), UsedBy( "nav.xhtml", 1 ), UsedBy( One, 1 ) ], pane.Rows( "Links" ) );

        shown.Name = "remarks.xhtml";
        await pane.ChooseAsync( "Blocks", "p · Notes" );
        await PressAsync( "Split" );
        string[] split = [ SpineRow( 3, Notes ), SpineRow( 4, "text/remarks.xhtml" ) ];
        Assert.Equal( split, pane.Rows( "Spine" )[ 2 .. ] );
        await ChosenAsync( "text/remarks.xhtml" );
        await PressAsync( "Remove" );
        Assert.Equal( split[ .. 1 ], pane.Rows( "Spine" )[ 2 .. ] );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await shown.RefreshAsync();
        Assert.Equal( split, pane.Rows( "Spine" )[ 2 .. ] );
        await ChosenAsync( Notes );
        await PressAsync( "Merge" );
        Assert.Equal( [ "h2#part · Part", "p · After the first.", "p · Notes" ], pane.Rows( "Blocks" ) );

        // A file that others use stays, and the reader is told why.
        await ChosenAsync( Picture );
        shown.Shown();
        await PressAsync( "Remove" );
        Assert.Contains( Picture, pane.Rows( "Files" ) );
        Assert.Equal( [ "book: " + EpubStructureText.FileOperationFailed ], shown.Shown() );
        Assert.Equal( 6, session.HistoryCount );
        while ( session.CanUndo )
        {
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        }

        await shown.RefreshAsync();
        Assert.Equal( before, pane.Rows( "Spine" ) );
        await ChosenAsync( Two );
        Assert.Equal( [ "h1 · Two", "p · Before", "h2#part · Part", "p · After the first." ], pane.Rows( "Blocks" ) );
        return;

        ( bool Earlier, bool Later, bool Merge ) Offered() => ( pane.Enabled( "MoveEarlier" ), pane.Enabled( "MoveLater" ), pane.Enabled( "Merge" ) );

        async Task PressAsync( string button )
        {
            Assert.True( pane.Enabled( button ), button );
            await pane.PressAsync( button );
            await shown.RefreshAsync();
        }

        async Task<( string? Contents, string? Spine, string? File )> ChosenAsync( string file )
        {
            await pane.ChooseAsync( "Files", file );
            return shown.Chosen;
        }
    } );

    // "invalid links", "invalid refs". Each problem is found from one button: an entry or a file that is missing, and the first broken link of a
    // file that has some.
    [ AvaloniaFact( DisplayName = "The Structure pane goes from one problem to the next and starts again after the last one" ) ]
    public async Task StructurePaneWalksThroughProblems() => await WithPane( await LinkedBook(),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        for ( var round = 0; round < 2; round ++ )
        {
            await pane.PressAsync( "NextProblem" );
            Assert.StartsWith( "Gone", pane.Chosen( "Contents" ), StringComparison.Ordinal );
            Assert.Equal( [ Problem( "text/gone.xhtml in nav.xhtml", ErrorText.Format( EpubStructureErrors.StructureFileMissing, "text/gone.xhtml" ) ) ], pane.Rows( "Links" ) );
            await pane.PressAsync( "NextProblem" );
            Assert.Equal( Broken( "nav.xhtml", 1 ), pane.Chosen( "Files" ) );
            await pane.PressAsync( "NextProblem" );
            Assert.Equal( Broken( One, 2 ), pane.Chosen( "Files" ) );
        }

        await pane.PressAsync( "GoTo" );
        Assert.Equal( "open " + One + " at two.xhtml#lost\">a lost place", shown.Shown()[ 0 ] );
        Assert.False( session.CanUndo );
    } );

    [ AvaloniaFact( DisplayName = "The Structure pane says what it needs without an EPUB revision and follows a replaced book" ) ]
    public async Task StructurePaneWithoutABook() => await WithPane( await LinkedBook(),
        async ( shown, session ) =>
    {
        var pane = shown.Window;
        shown.Session = new();
        shown.Pane.Reset();
        Assert.Empty( pane.Rows( "Files" ) );
        await shown.RefreshAsync();
        Assert.True( pane.Visible( "Note" ) && !pane.Visible( "Files" ) && pane.Text( "Note" ) == EpubStructureText.OpenAnEPUBRevisionToChangeItsFiles, pane.Text( "Note" ) );
        session.SetBook( BookSide.Revision, await TwoChapters() );
        shown.Session = session;
        await shown.RefreshAsync();
        Assert.Equal( ( null, SpineRow( 1, First ), First ), shown.Chosen );
        Assert.True( pane.Visible( "ContentsEmpty" ) && !pane.Visible( "Contents" ) && !pane.Enabled( "EditContents" ) && !pane.Enabled( "NextProblem" ), "A book without a table of contents offers one" );
    } );
}
