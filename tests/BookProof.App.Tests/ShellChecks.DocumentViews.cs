using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.EditorSurfaces;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

// Issue #623: a second view and a floating window of a document that keep their own caret and place, and the way of a window back into the pane.
public sealed partial class ShellChecks
{
    private const string LongDocument = "book.xhtml";

    // #623 ("secondary view can choose Code/Split/Design independently", "Verify independent selection/scroll, Undo across views, invalid drafts", "persistence"). In its own Split the half in use
    // leads the other one, as in the Split of the pane (#583), and the first view stays where the reader left it.
    [ AvaloniaFact( DisplayName = "The second view shows Code and Design together: the half in use leads the other, both follow the draft, and the first view does not move" ) ]
    public void SecondSplitView()
    {
        var studio = OpenLongDocument();
        Execute( studio, "view-code", "split-document-right" );
        ScrollTo( studio, FirstCode( studio ), 10 );
        ChooseSecondView( studio, EditorView.Split );
        var first = FirstCode( studio );
        Assert.True( studio.State.SplitOf( BookSide.Revision, LongDocument )?.View == EditorView.Split && SecondCode( studio ).Bounds.Height > 100 && SecondDesign( studio ).Bounds.Height > 100,
            "The second view did not show both" );

        SecondCode( studio ).TextArea.Focus();
        ScrollTo( studio, SecondCode( studio ), 60 );
        Assert.Equal( ( 60, 60, 10 ), ( TopParagraph( SecondCode( studio ) ), TopParagraph( SecondDesign( studio ) ), TopParagraph( first ) ) );
        SaveCapture( studio, "second-split-view.png" );
        var design = SecondDesign( studio );
        studio.MouseWheel( design.TranslatePoint( new( design.Bounds.Width / 2, design.Bounds.Height / 2 ), studio )!.Value, new Vector( 0, 12 ) );
        Settle( studio );
        var read = TopParagraph( design );
        // A page can begin with the last pixels of a paragraph, where Code already begins with the next line.
        Assert.True( read is > 10 and < 60 && TopParagraph( SecondCode( studio ) ) - read is 0 or 1 && TopParagraph( first ) == 10,
            $"Design at {read} did not lead its Code at {TopParagraph( SecondCode( studio ) )} beside the first view at {TopParagraph( first )}" );

        // Both halves show the one draft, an invalid one is named beside the last valid page, and Undo of the document serves this view as well.
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Type( $"Paragraph {read}.", "Newly written. " );
        Assert.True( first.Text == draft.Draft && DesignText().Contains( "Newly written.", StringComparison.Ordinal ), "Design did not follow the second view's own Code" );
        Type( "<p>Newly", "<broken" );
        Assert.True( draft.Error is not null && DesignText().Contains( "Newly written.", StringComparison.Ordinal ) && DesignText().Contains( LongDocument, StringComparison.Ordinal ),
            "The last valid page or the note about the draft is missing: " + DesignText() );
        Execute( studio, "undo", "undo" );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
        Assert.True( draft.Draft == original && !DesignText().Contains( "Newly written.", StringComparison.Ordinal ), "Undo did not restore both halves" );

        // The wheel over Design left the keyboard in Code, so a key makes Code lead again. The choice and the place come back with the project.
        SecondCode( studio ).TextArea.Focus();
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        ScrollTo( studio, SecondCode( studio ), 40 );
        Assert.Equal( 40, TopParagraph( SecondDesign( studio ) ) );
        ReopenProject( studio, "second-split-view.bookproof" );
        Settle( studio );
        Assert.Equal( ( 40, 40, 10 ), ( TopParagraph( SecondCode( studio ) ), TopParagraph( SecondDesign( studio ) ), TopParagraph( FirstCode( studio ) ) ) );
        studio.CloseTestSession();
        return;

        void Type( string before, string text )
        {
            var code = SecondCode( studio );
            code.Document.Insert( code.Text.IndexOf( before, StringComparison.Ordinal ), text );
            Pump( studio.WhenIdleAsync() );
            Settle( studio );
        }

        string DesignText() => string.Join( "\n", SecondDesign( studio ).FindAncestorOfType<Grid>()!.GetVisualDescendants().OfType<TextBlock>().Select( TextOf ) );
    }

    // #623 ("Verify independent selection/scroll"; #578: closing either view): a view that is built again shows its own selection at its own place and keeps the keyboard. Closing the view with the
    // keyboard gives it to the one that stays.
    [ AvaloniaFact( DisplayName = "The second view starts where the first one stands and keeps its selection, place and keyboard focus when the pane is built again" ) ]
    public void SecondViewKeepsItsPlace()
    {
        var studio = OpenLongDocument();
        Execute( studio, "view-code" );
        PlaceCaret( FirstCode( studio ), 22 );
        ScrollTo( studio, FirstCode( studio ), 20 );
        Execute( studio, "split-document-right" );
        Assert.Equal( ( 20, 22, 20, 22 ),
            ( TopParagraph( FirstCode( studio ) ), CaretParagraph( FirstCode( studio ) ), TopParagraph( SecondCode( studio ) ), CaretParagraph( SecondCode( studio ) ) ) );

        PlaceCaret( SecondCode( studio ), 63 );
        SecondCode( studio ).SelectionLength = 5;
        ScrollTo( studio, SecondCode( studio ), 61 );
        SecondCode( studio ).TextArea.Focus();
        foreach ( var command in new[] { "split-document-down", "split-document-right", "entire-epub", "current-html" } )
        {
            Execute( studio, command );
            Settle( studio );
            var second = SecondCode( studio );
            Assert.True( TopParagraph( second ) == 61 && CaretParagraph( second ) == 63 && second.SelectionLength == 5 && second.TextArea.IsKeyboardFocusWithin,
                $"{command}: the second view shows {TopParagraph( second )} with the caret in {CaretParagraph( second )}, focus: {second.TextArea.IsKeyboardFocusWithin}" );
            // In the scope of the whole book one viewport scrolls all documents of the pane.
            Assert.True( command == "entire-epub" || TopParagraph( FirstCode( studio ) ) == 20 && CaretParagraph( FirstCode( studio ) ) == 22, command + ": the first view moved" );
        }

        Execute( studio, "close-document-split" );
        Settle( studio );
        Assert.True( studio.SecondDocumentView is null && FirstCode( studio ).TextArea.IsKeyboardFocusWithin && CaretParagraph( FirstCode( studio ) ) == 22 && TopParagraph( FirstCode( studio ) ) == 20,
            "The first view did not go on with the keyboard" );
        studio.CloseTestSession();
    }

    // #623 ("independent selection/scroll", "session preserved") and #39 (EPUB-03, renaming a file): the places of the views named the file that was gone, so they went back to the beginning.
    [ AvaloniaTheory( DisplayName = "Renaming a document leaves its pane and its second view at their places" ), InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void RenamedDocumentStaysInPlace( string view )
    {
        const string renamed = "renamed.xhtml";
        var studio = OpenLongDocument();
        SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), LongDocument );
        Execute( studio, "view-code", "split-document-right" );
        PlaceCaret( SecondCode( studio ), 63 );
        ScrollTo( studio, SecondCode( studio ), 61 );
        ScrollTo( studio, FirstCode( studio ), 20 );
        Execute( studio, view );
        Assert.Equal( 20, PaneTop( LongDocument ) );

        studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( renamed, null ) );
        Execute( studio, "file-rename" );
        Settle( studio );
        Assert.Equal( ( renamed, 20, 61, 63 ), ( studio.State.ActivePath, PaneTop( renamed ), TopParagraph( SecondCode( studio ) ), CaretParagraph( SecondCode( studio ) ) ) );
        studio.CloseTestSession();
        return;

        int PaneTop( string path )
        {
            var pane = studio.Views[ BookSide.Revision ];
            return view == "view-code" ? TopParagraph( pane.Editors[ path ] ) : TopParagraph( pane.DesignScroll! );
        }
    }

    // #623 ("drag floating window/tab back to strip redocks with focus, geometry and session preserved", "Verify … native drag"): the name in the header of the window is the handle. What the window
    // covers is no target, a drop beside the strip changes nothing, and a drop on the strip gives the tab the place where it fell. The pane goes on with the caret, the place and the keyboard of the
    // window, the edit stays one step of the history, and the next window opens where this one stood. Line 62 begins at 60.99999999999999 line heights, which was once read as the line above it.
    [ AvaloniaFact( DisplayName = "A floating document is dragged by its name back onto the tabs and goes on in the pane with its caret, place, focus and history" ) ]
    public void FloatingDocumentReturnsByDrag()
    {
        var studio = OpenLongDocument();
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-code" );
        PlaceCaret( FirstCode( studio ), 22 );
        ScrollTo( studio, FirstCode( studio ), 20 );
        Execute( studio, "float-document" );
        var window = studio.FloatingDocumentWindow!;
        var view = studio.FloatingDocumentView!;
        Assert.True( TopParagraph( view ) == 20 && CaretParagraph( view ) == 22 && view.TextArea.IsKeyboardFocusWithin, "The window did not go on where the pane stood" );

        var original = view.Text;
        PlaceCaret( view, 63 );
        view.Document.Insert( view.CaretOffset, "Newly written. " );
        ScrollTo( studio, view, 61 );

        // The window covers the beginning of the strip, which stands after the tab of the book (#709).
        PlaceWindow( window, new( studio.DocumentTabs.PointToScreen( new( 40 - window.MinWidth, 0 ) ).X, studio.PointToScreen( new( 0, 10 ) ).Y ) );
        SaveCapture( window, "floating-document.png" );
        var last = studio.DocumentTabs.Items.OfType<TabItem>().Last();
        var onLast = last.PointToScreen( new( last.Bounds.Width - 4, last.Bounds.Height / 2 ) );
        var corner = window.PointToScreen( new( window.Bounds.Width, window.Bounds.Height ) );
        PixelPoint covered = new( corner.X - 4, onLast.Y );
        Assert.True( studio.DocumentTabs.PointToClient( covered ).X > 0 && onLast.X > corner.X && onLast.Y < corner.Y, $"The strip that ends at {onLast} does not stand partly under the window that ends at {corner}" );
        DragBack( covered, marked: false );
        DragBack( new( onLast.X, corner.Y + 200 ), marked: false );
        Assert.True( ReferenceEquals( window, studio.FloatingDocumentWindow ) && studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( [ LongDocument, "second.xhtml" ] ), "A drop beside the tabs returned the document" );
        var stood = window.CaptureBounds();
        DragBack( onLast, marked: true );
        Settle( studio );
        var pane = FirstCode( studio );
        Assert.True( studio.FloatingDocumentWindow is null && studio.State is { FloatingDocument: null, ActivePath: LongDocument } &&
            studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( [ "second.xhtml", LongDocument ] ),
            "The document did not return to the place in the strip where it was dropped" );
        Assert.True( TopParagraph( pane ) == 61 && CaretParagraph( pane ) == 63 && pane.TextArea.IsKeyboardFocusWithin,
            $"The pane shows {TopParagraph( pane )} with the caret in {CaretParagraph( pane )}, focus: {pane.TextArea.IsKeyboardFocusWithin}" );
        Assert.Contains( "Newly written.", pane.Text, StringComparison.Ordinal );
        Execute( studio, "undo" );
        Settle( studio );
        Assert.True( FirstCode( studio ).Text == original && Preserved( studio.Session.Project.After!, revision ) &&
            studio.Session.CaptureHistory( null ).Drafts.Single( draft => draft.Path == LongDocument ) is { CanUndo: false, CanRedo: true },
            "The edit of the window is not the one step of the draft that Undo takes back in the pane" );

        Execute( studio, "float-document" );
        StandsAt( stood, studio.FloatingDocumentWindow! );
        studio.CloseTestSession();
        return;

        void DragBack( PixelPoint place, bool marked )
        {
            Drag( window,
                window.GetVisualDescendants().OfType<Border>().Single( border => AutomationProperties.GetName( border ) == LongDocument ),
                place,
                () => Assert.Equal( marked, Marked() ) );
            Pump( studio.WhenIdleAsync() );
        }

        // The mark stands between the tabs where the document would go.
        bool Marked() => studio.GetVisualDescendants().OfType<Border>().Any( border => border is { IsVisible: true } && border.Classes.Contains( StudioClasses.TabDropMark ) );
    }

    // #623 ("Verify independent selection/scroll, Undo across views"): what the reader does with the keyboard happens where the keyboard is. Beside a pane in Design, the shortcuts, paste, Undo and
    // the ribbon act at the caret of the second view and leave the choice and the selection of the pane alone. After a click in the pane they act there again, and the caret of the second view stays
    // at its text. The Design of the second view is for reading, so its keys change nothing.
    [ AvaloniaFact( DisplayName = "Shortcuts, paste, Undo and the ribbon act in the view that has the keyboard, and an edit in one view leaves the caret of the other at its text" ) ]
    public void CommandsActInTheViewInUse()
    {
        var studio = OpenLongDocument();
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Pump( studio.Clipboard!.SetTextAsync( "Pasted. " ) );
        ( ( ScriptedClipboard ) studio.ClipboardService ).Content = new( "Pasted. ", null );
        studio.DialogAnswers.Paste = _ => Task.FromResult<PasteMode?>( PasteMode.PlainText );
        Execute( studio, "view-design", "split-document-right" );
        Assert.True( studio.State.Editor == EditorView.Design && SecondCode( studio ).Text == original );

        PlaceCaret( SecondCode( studio ), 12 );
        SecondCode( studio ).SelectionLength = "Paragraph".Length;
        SecondCode( studio ).TextArea.Focus();
        Press( Key.B, PhysicalKey.B, "b" );
        Assert.True( draft.Draft == original.Replace( "Paragraph 12.", "<b>Paragraph</b> 12.", StringComparison.Ordinal ) && SecondCode( studio ).SelectedText == "Paragraph",
            "Bold did not act on the word that is selected in the second view" );
        CheckPane( "bold" );
        Press( Key.Z, PhysicalKey.Z, "z" );
        Assert.True( draft.Draft == original && SecondCode( studio ).SelectedText == "Paragraph", $"Undo in the second view did not take its edit back or left \"{SecondCode( studio ).SelectedText}\" selected" );
        CheckPane( "undo" );
        PlaceCaret( SecondCode( studio ), 30 );
        Press( Key.V, PhysicalKey.V, "v" );
        Execute( studio, "paste" );
        Settle( studio );
        Assert.Equal( original.Replace( "Paragraph 30.", "Pasted. Pasted. Paragraph 30.", StringComparison.Ordinal ), draft.Draft );
        CheckPane( "paste" );

        // The pane takes the commands back with a click, and what it writes above the caret of the second view moves that caret with its text.
        PlaceCaret( SecondCode( studio ), 40 );
        ClickParagraph( 3 );
        Assert.True( studio.State.ViewBeside( BookSide.Revision, LongDocument ) is null && !SecondCode( studio ).TextArea.IsKeyboardFocusWithin, "The click did not return the keyboard to the pane" );
        Press( Key.V, PhysicalKey.V, "v" );
        Assert.True( Regex.Count( draft.Draft, "Pasted" ) == 3 && Line( 3 ).Contains( "Pasted", StringComparison.Ordinal ), "The clipboard did not go to the caret in the pane: " + Line( 3 ) );
        var code = SecondCode( studio );
        Assert.True( code.Text == draft.Draft && CaretParagraph( code ) == 40 && code.CaretOffset == code.Text.IndexOf( "Paragraph 40.", StringComparison.Ordinal ),
            $"The second caret drifted into paragraph {CaretParagraph( code )}" );

        ChooseSecondView( studio, EditorView.Design );
        var written = draft.Draft;
        var design = SecondDesign( studio );
        ClickAt( studio, design.TranslatePoint( new( design.Bounds.Width / 2, design.Bounds.Height / 2 ), studio )!.Value );
        Assert.True( design.IsKeyboardFocusWithin, "The page of the second view did not take the keyboard for copying" );
        Press( Key.B, PhysicalKey.B, "b" );
        Press( Key.V, PhysicalKey.V, "v" );
        studio.KeyTextInput( "x" );
        Settle( studio );
        Assert.True( draft.Draft == written, "A key in the page of the second view changed the draft" );
        studio.CloseTestSession();
        return;

        void Press( Key key, PhysicalKey physical, string text )
        {
            KeyStroke( studio, key, CommandKey, physical, text );
            Pump( studio.WhenIdleAsync() );
            Settle( studio );
        }

        void CheckPane( string command ) =>
            Assert.True( studio.State.Editor == EditorView.Design && studio.State.ViewBeside( BookSide.Revision, LongDocument ) is not null && SecondCode( studio ).TextArea.IsKeyboardFocusWithin,
                command + " changed the view of the pane or took the keyboard from the second view" );

        void ClickParagraph( int number )
        {
            var text = studio.Views[ BookSide.Revision ].DesignScroll!.GetVisualDescendants().OfType<SelectableTextBlock>().First( block => ParagraphNumber( TextOf( block ) ) == number );
            ClickAt( studio, text.TranslatePoint( new( text.Bounds.Width / 4, text.Bounds.Height / 2 ), studio )!.Value );
            Settle( studio );
        }

        string Line( int number ) => draft.Draft.Split( '\n' ).Single( line => ParagraphNumber( line ) == number );
    }

    // #623 (as above, for the window of #579): the window of one chapter keeps its keys beside another chapter in the pane, and text of it that is found is selected there, where the
    // commands then act.
    [ AvaloniaFact( DisplayName = "In the window of a floating document Undo steps its own draft beside another chapter, and text that is found is shown and formatted there" ) ]
    public void FloatingDocumentKeepsItsKeys()
    {
        var studio = OpenLongDocumentBesideSecond();
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Execute( studio, "view-code" );
        Settle( studio );
        var window = studio.FloatingDocumentWindow!;
        var view = studio.FloatingDocumentView!;
        view.TextArea.Focus();
        PlaceCaret( view, 30 );
        view.Document.Insert( view.CaretOffset, "Newly written. " );
        KeyStroke( window, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
        Assert.True( draft.Draft == original && ReferenceEquals( view, studio.FloatingDocumentView ), "Undo in the window did not step its draft" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.Views[ BookSide.Revision ].Editors.ContainsKey( "second.xhtml" ), "Undo in the window changed the chapter of the pane" );

        RunFind( studio, "Paragraph 70.", 1 );
        Execute( studio, "find-next" );
        Settle( studio );
        Assert.True( view.SelectedText == "Paragraph 70." && TopParagraph( view ) is > 30 and <= 70 && view.TextArea.IsKeyboardFocusWithin,
            $"The window shows {TopParagraph( view )} with \"{view.SelectedText}\" selected: {studio.GlobalStatus.Text}" );
        Execute( studio, "bold" );
        Settle( studio );
        Assert.True( draft.Draft == original.Replace( "Paragraph 70.", "<b>Paragraph 70.</b>", StringComparison.Ordinal ), "Bold did not act on the text that is selected in the window" );
        studio.CloseTestSession();
    }

    // #63 ("Exercise core workflows with keyboard", "floating-window behavior on Windows, Linux, and macOS"): in a real window system Ctrl+S did nothing in the window of a document (#579),
    // which had no key of the main window but Undo and paste. A key that belongs to no document leaves the pane at its chapter. One for a document acts on the document in the window.
    [ AvaloniaFact( DisplayName = "The window of a floating document takes the shortcuts of the workspace, and those for a document act on the one in the window" ) ]
    public void FloatingDocumentTakesShortcuts()
    {
        var studio = OpenLongDocument();
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Execute( studio, "float-document" );
        var window = studio.FloatingDocumentWindow!;
        var view = studio.FloatingDocumentView!;
        ShowOtherChapter();

        var file = Path.Combine( TempDirectory, "from-the-window.bookproof" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( file );
        Press( Key.S, PhysicalKey.S, "s" );
        Assert.True( File.Exists( file ) && studio.State.ActivePath == "second.xhtml", "Save did not write the project from the window: " + studio.GlobalStatus.Text );
        File.Delete( file );
        KeyStroke( window, Key.K, CommandKey, PhysicalKey.K, "k" );
        var palette = studio.ActiveCommandPalette;
        Assert.NotNull( palette );

        // The window waits for a dialog as the main window does, also when the reader clicks on it. The answer gives it the keyboard back.
        window.Activate();
        Dispatcher.UIThread.RunJobs();
        view.TextArea.Focus();
        window.KeyTextInput( "x" );
        KeyStroke( window, Key.S, CommandKey, PhysicalKey.S, "s" );
        KeyStroke( window, Key.K, CommandKey, PhysicalKey.K, "k" );
        Assert.True( draft.Draft == original && !File.Exists( file ) && ReferenceEquals( palette, studio.ActiveCommandPalette ), "The window took a key while a dialog was open" );
        SendKey( palette, Key.Escape );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
        Assert.True( studio.ActiveCommandPalette is null && view.TextArea.IsKeyboardFocusWithin, "The closed dialog did not give the keyboard back to the window" );

        // Paragraph 70 is the 71st line.
        studio.DialogAnswers.SourceLine = _ => Task.FromResult<SourceLineChoice?>( new( 71, 1 ) );
        Press( Key.G, PhysicalKey.G, "g" );
        Assert.Equal( ( 70, LongDocument ), ( CaretParagraph( view ), studio.State.ActivePath ) );

        ShowOtherChapter();
        PlaceCaret( view, 12 );
        view.SelectionLength = "Paragraph".Length;
        Press( Key.B, PhysicalKey.B, "b" );
        Assert.Equal( original.Replace( "Paragraph 12.", "<b>Paragraph</b> 12.", StringComparison.Ordinal ), draft.Draft );
        Assert.True( studio.Session.FindBuffer( BookSide.Revision, "second.xhtml" ) is not { Modified: true } && ReferenceEquals( view, studio.FloatingDocumentView ), "Bold reached the chapter of the pane" );

        ShowOtherChapter();
        List<string> asked = [];
        studio.Answers.CloseDocument = document =>
        {
            asked.Add( document.Path );
            return Task.FromResult( ConfirmationChoice.Discard );
        };
        // The window goes with this key, so nothing is left to release it in.
        window.KeyPress( Key.W, CommandKey, PhysicalKey.W, "w" );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
        Assert.Equal( [ LongDocument ], asked );
        Assert.True( studio.FloatingDocumentWindow is null && studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( [ "second.xhtml" ] ),
            "Close did not close the document of the window: " + string.Join( ", ", studio.State.OpenDocuments[ BookSide.Revision ] ) );
        studio.CloseTestSession();
        return;

        void ShowOtherChapter()
        {
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            Settle( studio );
            view.TextArea.Focus();
        }

        void Press( Key key, PhysicalKey physical, string text )
        {
            KeyStroke( window, key, CommandKey, physical, text );
            Pump( studio.WhenIdleAsync() );
            Settle( studio );
            Assert.True( studio.FloatingDocumentWindow is null || view.TextArea.IsKeyboardFocusWithin, $"The window lost the keyboard after {key}: " + studio.GlobalStatus.Text );
        }
    }

    // #63 ("Exercise core workflows with keyboard", "floating-window behavior on Windows, Linux, and macOS"): only the panels in their own windows waited for a running save, see
    // FloatingToolFileWriteLocksBlockLayoutMutations. Text typed meanwhile in the window of a document was in no file, although Ctrl+S followed it, because that save joins the running one.
    // A window that waits loses the keyboard, and the pane took it, so the next letters would have gone into the book.
    [ AvaloniaTheory( DisplayName = "A floating window waits for a running save as the pane does, and what is typed afterwards goes on in it" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void FloatingWindowWaitsForSave( bool panel )
    {
        var studio = OpenLongDocumentBesideSecond();
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Pump( studio.ChangeToolDockAsync( "float", "find" ) );
        var find = Find<TextBox>( studio, "StudioFind" );
        Control field = panel ? find : studio.FloatingDocumentView!.TextArea;
        var window = panel ? studio.ToolDock!.FloatingWindow( "find" )! : studio.FloatingDocumentWindow!;
        Settle( studio );
        field.Focus();

        var gate = studio.Files.HoldSaves();
        var saving = studio.SaveProjectToAsync( Path.Combine( TempDirectory, "typing-waits.bookproof" ) );
        window.KeyTextInput( "x" );
        Assert.True( !window.IsEnabled && draft.Draft == original && find.Text is null or "", "The window took text while the project was being saved" );
        gate.SetResult();
        Pump( saving );
        Settle( studio );
        Assert.True( window.IsEnabled && field.IsKeyboardFocusWithin, "The save did not give the keyboard back to the window" );
        window.KeyTextInput( "x" );
        Settle( studio );
        Assert.Equal( panel ? ( "x", original ) : ( "", "x" + original ), ( find.Text ?? "", draft.Draft ) );
        Assert.True( studio.Session.FindBuffer( BookSide.Revision, "second.xhtml" ) is not { Modified: true }, "The text went into the pane" );
    }

    // #623 ("Verify … compare/read-only boundaries"), as #583 drew them: a comparison shows the two books in its panes and nothing beside them. The original is read only and takes neither a second view
    // nor a window. The second view comes back with its choice and its place, and the window of a document stays a view of its one draft.
    [ AvaloniaFact( DisplayName = "A comparison shows the two books without the second view, which comes back with its choice and place, and offers no split or window" ) ]
    public void SecondViewRestsInComparison()
    {
        var studio = OpenLongDocument();
        var original = LinkBook();
        Pump( original.ReplaceDocumentSourceAsync( LongDocument, studio.Session.Project.After!.GetDocumentSource( LongDocument ) ) );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Execute( studio, "mode-edit", "current-html", "view-code", "split-document-right" );
        ChooseSecondView( studio, EditorView.Split );
        PlaceCaret( SecondCode( studio ), 63 );
        ScrollTo( studio, SecondCode( studio ), 61 );

        Execute( studio, "mode-compare" );
        Settle( studio );
        Assert.True( studio.SecondDocumentView is null && ShowsPane( BookSide.Original ) && ShowsPane( BookSide.Revision ) && studio.Session.Open( BookSide.Original, LongDocument ).ReadOnly,
            "The comparison does not show the two books alone" );
        Assert.All( [ "split-document-right", "split-document-down", "float-document" ], command => Assert.NotNull( studio.CommandUnavailable( command ) ) );

        Execute( studio, "mode-edit" );
        Settle( studio );
        Assert.Equal( ( EditorView.Split, 61, 63 ),
            ( studio.State.SplitOf( BookSide.Revision, LongDocument )!.View, TopParagraph( SecondCode( studio ) ), CaretParagraph( SecondCode( studio ) ) ) );

        Execute( studio, "float-document" );
        var window = studio.FloatingDocumentWindow;
        foreach ( var compared in new[] { true, false } )
        {
            Execute( studio, compared ? "mode-compare" : "mode-edit" );
            Settle( studio );
            Assert.True( window is { IsVisible: true } && ReferenceEquals( window, studio.FloatingDocumentWindow ) && ShowsPane( BookSide.Revision ) == compared,
                "The document stands in the pane beside its window: " + ShowsPane( BookSide.Revision ) );
        }

        // #63: the commands act in the two panes of a comparison, so a key in the window formats nothing there.
        Execute( studio, "mode-compare" );
        Settle( studio );
        studio.FloatingDocumentView!.TextArea.Focus();
        KeyStroke( window!, Key.B, CommandKey, PhysicalKey.B, "b" );
        Pump( studio.WhenIdleAsync() );
        Assert.False( studio.Session.Open( BookSide.Revision, LongDocument ).Modified );

        studio.CloseTestSession();
        return;

        bool ShowsPane( BookSide side ) => studio.Views[ side ].Editors.ContainsKey( LongDocument ) || studio.Views[ side ].DesignScroll is not null;
    }

    /// <summary>A revision whose first document has 120 paragraphs, one in each line of its source, shown alone in the pane. The end of the document limits no place that the checks read.</summary>
    private StudioWindow OpenLongDocument()
    {
        var studio = OpenTwoChapterRevision( Document( 120 ), Document( 2 ) );
        Execute( studio, "current-html" );
        return studio;

        static string Document( int paragraphs ) => "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>Long</title></head><body>\n" +
            string.Concat( Enumerable.Range( 1, paragraphs ).Select( number => string.Create( CultureInfo.InvariantCulture, $"<p>Paragraph {number}. The reader follows this sentence.</p>\n" ) ) ) + "</body></html>";
    }

    /// <summary>The long document in a window of its own, beside the second chapter in the pane.</summary>
    private StudioWindow OpenLongDocumentBesideSecond()
    {
        var studio = OpenLongDocument();
        Execute( studio, "view-code", "float-document" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        return studio;
    }

    private static NativeCodeEditor FirstCode( StudioWindow studio ) => studio.Views[ BookSide.Revision ].Editors[ LongDocument ];

    private static NativeCodeEditor SecondCode( StudioWindow studio ) => studio.SecondDocumentView ?? throw new InvalidOperationException( "The second view shows no Code" );

    private static ScrollViewer SecondDesign( StudioWindow studio ) => Named<ScrollViewer>( studio, "StudioSecondDesignView" );

    private static T Named<T>( StudioWindow studio, string name ) where T : Control => studio.EditorHost.GetVisualDescendants().OfType<T>().First( control => control.Name == name );

    private static void ChooseSecondView( StudioWindow studio, EditorView view )
    {
        Named<ToggleButton>( studio, "StudioSecondView" + view ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
    }

    private static void PlaceCaret( NativeCodeEditor code, int paragraph ) => code.CaretOffset = code.Text.IndexOf( $"Paragraph {paragraph}.", StringComparison.Ordinal );

    private static int CaretParagraph( NativeCodeEditor code ) => ParagraphNumber( code.Document.GetText( code.Document.GetLineByOffset( code.CaretOffset ) ) );

    /// <summary>Scrolls Code as the wheel does, so that a paragraph stands at the top.</summary>
    private static void ScrollTo( StudioWindow studio, NativeCodeEditor code, int paragraph )
    {
        var line = code.Document.GetLineByOffset( code.Text.IndexOf( $"Paragraph {paragraph}.", StringComparison.Ordinal ) ).LineNumber;
        BookPaneViews.ScrollNativeCode( code, y: ( line - 1 ) * code.TextArea.TextView.DefaultLineHeight );
        Settle( studio );
    }

    private static int TopParagraph( NativeCodeEditor code )
    {
        var line = ( int ) Math.Round( code.VerticalOffset / code.TextArea.TextView.DefaultLineHeight ) + 1;
        return ParagraphNumber( code.Document.GetText( code.Document.GetLineByNumber( line ) ) );
    }

    private static int TopParagraph( ScrollViewer design ) => design.GetVisualDescendants().OfType<TextBlock>()
        .Where( text => text.TranslatePoint( new( 0, text.Bounds.Height ), design ) is { Y: > 1 } )
        .Select( text => ParagraphNumber( TextOf( text ) ) )
        .First( number => number > 0 );

    private static string TextOf( TextBlock text ) => text.Inlines?.Text ?? text.Text ?? "";

    private static int ParagraphNumber( string text ) => ParagraphPattern().Match( text ) is { Success: true } match ? int.Parse( match.Groups[ 1 ].Value, CultureInfo.InvariantCulture ) : 0;

    [ GeneratedRegex( @"Paragraph (\d+)\." ) ]
    private static partial Regex ParagraphPattern();
}
