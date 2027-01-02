using Avalonia.Automation;
using Avalonia.LogicalTree;
using AvaloniaEdit.Rendering;
using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.App.Tests;

// Issue #440 ("Mockup location: Reading · Dictionary, click/tap word, language dropdown, anchored popup"; "Respect drawing/link/selection/drag modes; anchored
// popup keyboard/touch, mark or note selection"). LexiconChecks.Reading checks the answers, the choices and the privacy of the module alone. These checks show
// it at the text of the application, with its commands, keys, annotations and workspaces.
public sealed partial class ProofingChecks
{
    private const string ReadersSource =
        "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>River</title></head><body><p id='a'>The river bank was <em>wo</em>rdless. See <a href='#b'>the map</a> of " +
        "the high meadow.</p><p id='b' lang='sr'>Нова реч стоји.</p></body></html>";

    private const string NextSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Sea</title></head><body><p id='c'>The river meets the sea.</p></body></html>";

    /// <summary>A reader in the Reading workspace with an English and a Serbian dictionary.</summary>
    private StudioWindow OpenReader( string source = ReadersSource )
    {
        var studio = OpenTwoChapterRevision( source, NextSource );
        var library = studio.ContentCommands.OfType<DictionaryLookupCommand>().Single().Library;
        var english = DictionaryFiles.Write( TempDirectory, "english", ( "bank", "an institution that keeps money" ), ( "bank", "the land beside a river" ), ( "river", "a large stream" ), ( "wordless", "without words" ) );
        Pump( library.AddAsync( english, "en", CancellationToken.None ) );
        Pump( library.AddAsync( DictionaryFiles.Write( TempDirectory, "srpski", ( "reč", "jedinica jezika" ) ), "sr", CancellationToken.None ) );
        Execute( studio, "view-design", "workspace-reading" );
        return studio;
    }

    /// <summary>The dictionary beside the text, whose controls are read and pressed like those of a docked pane.</summary>
    private static PaneControls? ShownDictionary( StudioWindow studio ) =>
        studio.BesideText.View is DictionaryPopupView view ? new( view.Names.Find<Control>, "DictionaryPopup", studio.WhenIdleAsync ) : null;

    private static string? ShownWord( StudioWindow studio ) => ShownDictionary( studio )?.Find<TextBox>( "Word" ).Text;

    /// <summary>Clicks a text of a paragraph and waits for the answer, if there is one.</summary>
    private static string? ClickWord( StudioWindow studio, string text, string paragraph = "a" )
    {
        ClickDesignText( studio, DesignParagraphWithId( studio, paragraph ).Display, text );
        Pump( studio.WhenIdleAsync() );
        return ShownWord( studio );
    }

    private static bool Edited( StudioWindow studio, string paragraph = "a" ) => DesignParagraphWithId( studio, paragraph ).Editor.IsVisible;

    /// <summary>Leaves the paragraph that a click opened for typing.</summary>
    private static void LeaveParagraph( StudioWindow studio )
    {
        Assert.True( Edited( studio ), "The click did not open the paragraph for typing" );
        studio.ZoomSlider.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False( Edited( studio ), "The paragraph stayed open" );
    }

    private static void Press( StudioWindow studio, Key key, PhysicalKey physical )
    {
        KeyStroke( studio, key, RawInputModifiers.None, physical, null );
        Pump( studio.WhenIdleAsync() );
    }

    [ AvaloniaFact( DisplayName = "A click on a word in Reading shows it in the dictionary, and links, selections, drawing and other workspaces keep their clicks" ) ]
    public void DictionaryClicks()
    {
        var studio = OpenReader();
        Assert.Equal( "bank", ClickWord( studio, "bank" ) );
        Assert.False( Edited( studio ), "The answered click opened the paragraph for typing" );
        RenderFrame( studio );
        var word = DesignTextPoint( studio, DesignParagraphWithId( studio, "a" ).Display, "bank" );
        var popup = studio.BesideText.View!;
        Assert.True( popup.TranslatePoint( default, studio ) is { } corner && corner.Y > word.Y && corner.Y < word.Y + 60 && Math.Abs( corner.X - word.X ) < 30,
            "The dictionary does not stand under the word" );
        Assert.False( popup.IsKeyboardFocusWithin, "A click took the focus from the text" );
        // The Serbian word has its own language and script.
        Assert.Equal( "реч", ClickWord( studio, "реч", "b" ) );
        Assert.Equal( UiText.Format( DictionaryUiText.DictionaryLookupFound, 1, "реч" ), ShownDictionary( studio )!.Text( "Status" ) );
        Assert.Equal( DictionaryUiText.DictionaryClickHelp, AutomationProperties.GetHelpText( Focused( "a" ) ) );

        // A link keeps its click. What it is for a reader who edits stays as it was.
        Assert.Null( ClickWord( studio, "map" ) );
        LeaveParagraph( studio );
        // A drag and a double click select text.
        var display = DesignParagraphWithId( studio, "a" ).Display;
        DragDesignText( studio, display, "river", display, "wo" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( ShownWord( studio ) is null && display.SelectedText == "river bank was ", "A drag did not only select: " + display.SelectedText );
        // The second press comes before the answer to the first or closes the dictionary that shows it. A machine that is too slow for the
        // latter tries the next word.
        DoubleClickAt( studio, DesignTextPoint( studio, display, "meadow" ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( ShownWord( studio ) is null && display.SelectedText == "meadow", "A double click did not only select the word" );
        string[] words = [ "river", "bank", "meadow", "river", "bank" ];
        Assert.True( words.Any( SecondPressSelects ), "The machine was too slow for a double click" );

        Execute( studio, "ink-pen" );
        Assert.Null( ClickWord( studio, "river" ) );
        Assert.True( studio.ActiveInkMode is not null && !Edited( studio ) );
        Execute( studio, "ink-pen" );

        // Without the choice, and in every other workspace, a click opens the paragraph for typing as always.
        Execute( studio, DictionaryClickChoice.CommandId );
        Assert.Null( ClickWord( studio, "bank" ) );
        LeaveParagraph( studio );
        Assert.Equal( DocumentSurfacesText.EditDesignParagraphHelp, AutomationProperties.GetHelpText( Focused( "a" ) ) );
        Execute( studio, DictionaryClickChoice.CommandId, "workspace-edit" );
        Assert.Null( ClickWord( studio, "river" ) );
        LeaveParagraph( studio );
        studio.CloseTestSession();
        return;

        SelectableTextBlock Focused( string paragraph )
        {
            var text = DesignParagraphWithId( studio, paragraph ).Display;
            text.Focus();
            Dispatcher.UIThread.RunJobs();
            return text;
        }

        // Says whether the platform took both presses as one double click.
        bool SecondPressSelects( string text )
        {
            var clicks = 0;
            studio.AddHandler( InputElement.PointerPressedEvent, Count, RoutingStrategies.Tunnel );
            Assert.Equal( text, ClickWord( studio, text ) );
            ClickWord( studio, text );
            studio.RemoveHandler( InputElement.PointerPressedEvent, Count );
            if ( clicks != 2 )
                return false;
            Assert.True( ShownWord( studio ) is null && display.SelectedText == text, "A double click left the dictionary open or did not select " + text );
            return true;

            void Count( object? sender, PointerPressedEventArgs e ) => clicks = e.ClickCount;
        }
    }

    [ AvaloniaFact( DisplayName = "F4 opens the dictionary for typing at the word of Design, of an edited paragraph and of Code, and Escape returns to the text" ) ]
    public void DictionaryKeys()
    {
        var studio = OpenReader();
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        Execute( studio, "reading-clean" );
        SelectDesignText( studio, "a", "The river b".Length, "The river b".Length );
        Press( studio, Key.F4, PhysicalKey.F4 );
        Assert.True( ShownDictionary( studio )!.Find<TextBox>( "Word" ) is { Text: "bank", IsFocused: true } );
        // Escape closes the dictionary first and the clean screen with the next press.
        Press( studio, Key.Escape, PhysicalKey.Escape );
        Assert.True( ShownWord( studio ) is null && studio.CleanReading && DesignParagraphWithId( studio, "a" ).Display.IsFocused );
        Press( studio, Key.Escape, PhysicalKey.Escape );
        Assert.False( studio.CleanReading );

        // The text box of a paragraph closes when the dictionary takes the focus, and the paragraph goes on from there.
        SelectDesignText( studio, "a", "The river b".Length, "The river b".Length );
        Press( studio, Key.F2, PhysicalKey.F2 );
        Assert.True( Edited( studio ) );
        Press( studio, Key.F4, PhysicalKey.F4 );
        Assert.Equal( "bank", ShownWord( studio ) );
        Press( studio, Key.Escape, PhysicalKey.Escape );
        Assert.True( DesignParagraphWithId( studio, "a" ).IsKeyboardFocusWithin, "The focus did not return to the paragraph" );

        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "river", 2 );
        var caret = code.CaretOffset;
        Press( studio, Key.F4, PhysicalKey.F4 );
        Assert.Equal( "river", ShownWord( studio ) );
        RenderFrame( studio );
        var line = code.TextArea.TextView;
        var place = line.TranslatePoint( line.GetVisualPosition( code.TextArea.Caret.Position, VisualYPosition.LineBottom ) - line.ScrollOffset, studio )!.Value;
        Assert.True( studio.BesideText.View!.TranslatePoint( default, studio ) is { } corner && corner.Y > place.Y && corner.Y < place.Y + 40, "The dictionary does not stand under the line of Code" );
        Press( studio, Key.Escape, PhysicalKey.Escape );
        Assert.True( code.TextArea.IsFocused && code.CaretOffset == caret && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft );
        studio.CloseTestSession();
    }

    // #440 ("mark or note selection") with #438: the marks of the dictionary are the annotations of the Reading workspace, so they are drawn, listed, undone and
    // saved like the others and never change the book.
    [ AvaloniaFact( DisplayName = "The dictionary marks its word or the selection and adds a note to it as annotations of the book" ) ]
    public void DictionaryAnnotations()
    {
        var studio = OpenReader();
        var bytes = Snapshot( studio.Session.Project.After! );
        studio.DialogAnswers.AnnotationNote = ( _, _, _ ) => Task.FromResult<AnnotationNoteChoice?>( new( "Where?", "green" ) );
        ClickWord( studio, "bank" );
        Pump( ShownDictionary( studio )!.PressAsync( "Highlight" ) );
        // The word is written with inline markup inside.
        Assert.Equal( "wordless", ClickWord( studio, "rdless" ) );
        Pump( ShownDictionary( studio )!.PressAsync( "Note" ) );
        SelectDesignText( studio, "a", "The river bank was wordless. See the map of the ".Length, "The river bank was wordless. See the map of the high meadow".Length );
        Execute( studio, DictionaryPopupCommand.CommandId );
        Assert.Equal( "high", ShownWord( studio ) );
        Pump( ShownDictionary( studio )!.PressAsync( "Highlight" ) );
        Assert.Null( ShownWord( studio ) );
        Assert.Equal( [ ( AnnotationKind.Highlight, "bank", null ), ( AnnotationKind.Note, "wordless", "Where?" ), ( AnnotationKind.Highlight, "high meadow", null ) ],
            studio.State.Annotations.Select( annotation => ( annotation.Kind, annotation.Text, annotation.Note ) ) );
        Execute( studio, "undo" );
        Assert.True( studio.State.Annotations.Length == 2 && Preserved( studio.Session.Project.After!, bytes ) );
        studio.CloseTestSession();
    }

    // #751 ("Look up a selected word, add a note and draw. Reflow, reopen and verify anchors. Undo and redo a mark without altering EPUB text.").
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A dictionary note and pen stroke stay on the selected word after reflow and reopening the project" ) ]
    public void DictionaryNoteAndInkFollowWord()
    {
        const string word = "bank";
        const string prefix = "Following a narrow path from the meadow we reached the place where the river bends and walked along the ";
        var source = ReadersSource.Replace( "The river bank", prefix + word, StringComparison.Ordinal );
        var studio = OpenReader( source );
        var bytes = Snapshot( studio.Session.Project.After! );
        var other = AppendToDraft( studio, "second.xhtml", "<!-- pending -->" );
        var pending = other.Draft;
        Execute( studio, "annotation-margin-left" );
        studio.DialogAnswers.AnnotationNote = ( _, _, _ ) => Task.FromResult<AnnotationNoteChoice?>( new( "Beside the river", "green" ) );
        SelectDesignText( studio, "a", prefix.Length, prefix.Length + word.Length );
        Execute( studio, DictionaryPopupCommand.CommandId );
        Assert.Equal( word, ShownWord( studio ) );
        SaveCapture( studio, "win19-751-selected-word-dictionary.png" );
        Pump( ShownDictionary( studio )!.PressAsync( "Note" ) );
        ReadingChecks.InkProbe ink = new( studio );
        Execute( studio, "ink-pen" );
        ink.Strike( word );
        Execute( studio, "ink-pen" );
        CheckMarks();
        Execute( studio, "undo" );
        Assert.Empty( studio.State.Ink );
        Assert.Single( studio.State.Annotations );
        Assert.True( Preserved( studio.Session.Project.After!, bytes ) );
        Execute( studio, "redo" );
        studio.ZoomSlider.Value = 160;
        Execute( studio, "zoom-active" );
        ResizeStudio( studio, 900 );
        CheckMarks();
        Assert.True( Preserved( studio.Session.Project.After!, bytes ) );
        Assert.Equal( pending, other.Draft );

        // Saving applies the draft of the other chapter. Neither mark belongs in the EPUB.
        ReopenProject( studio, "dictionary-ink.bookproof" );
        Execute( studio, "view-design", "workspace-reading" );
        CheckMarks();
        CheckTwoChapterSources( studio, source, pending );
        SaveCapture( studio, "win19-751-reopened-note-and-ink.png" );
        studio.CloseTestSession();
        return;

        void CheckMarks()
        {
            RenderFrame( studio );
            Assert.True( studio.State.Annotations is [ { Kind: AnnotationKind.Note, Path: "book.xhtml", Text: word, Note: "Beside the river" } ] );
            var block = ink.BlockOf( word );
            var mark = Assert.Single( block.Annotations );
            Assert.Equal( prefix.Length, mark.Start );
            Assert.Equal( word.Length, mark.Length );
            Assert.Equal( 1, studio.Views[ BookSide.Revision ].DesignFlow!.NotesDrawn );
            Assert.Equal( 1, ink.Page.StrokesDrawn );
            var line = Assert.Single( ink.Lines() );
            var box = ink.BoxOf( word );
            Assert.InRange( Math.Abs( line[ 0 ].X - box.Left ), 0, 2.5 );
            Assert.InRange( Math.Abs( line[ ^ 1 ].X - box.Right ), 0, 2.5 );
            Assert.All( line, point => Assert.InRange( point.Y, box.Top, box.Bottom ) );
        }
    }

    // #440 ("anchored popup"; "no automatic text transmission"): a word of a text that changed or is no longer shown has no place, and looking words up opens
    // no page.
    [ AvaloniaFact( DisplayName = "The dictionary goes when its text changes or gives way to another document or workspace" ) ]
    public void DictionaryChanges()
    {
        var studio = OpenReader();
        RewriteDraft( studio, "book.xhtml", "river bank", "river's bank" );
        Execute( studio, "apply-drafts" );
        Assert.Equal( "bank", ClickWord( studio, "bank" ) );
        Execute( studio, "undo" );
        Assert.Null( ShownWord( studio ) );
        Assert.Equal( "wordless", ClickWord( studio, "rdless" ) );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Pump( studio.WhenIdleAsync() );
        Assert.Null( ShownWord( studio ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design", "workspace-reading" );
        Assert.Equal( "bank", ClickWord( studio, "bank" ) );
        Execute( studio, "workspace-edit" );
        Assert.Null( ShownWord( studio ) );
        Assert.Empty( studio.Links.Opened );
        studio.CloseTestSession();
    }

    // #440 ("Respect drawing/link/selection/drag modes") with the reading places of #654: a click that reads leaves a caret in a paragraph that nobody opened, so
    // the chapter comes back as it was left. Only a paragraph that was open for typing opens again.
    [ AvaloniaFact( DisplayName = "A chapter that was read with clicks comes back at its place, with the focus in the text and no paragraph open for typing" ) ]
    public void DictionaryReturns()
    {
        var more = string.Concat( Enumerable.Range( 1, 120 ).Select( index => $"<p id='p{index}'>The river goes on.</p>" ) );
        var studio = OpenReader( ReadersSource.Replace( "</body>", more + "</body>", StringComparison.Ordinal ) );
        Assert.Equal( "bank", ClickWord( studio, "bank" ) );
        Press( studio, Key.Escape, PhysicalKey.Escape );
        studio.Views[ BookSide.Revision ].DesignScroll!.Offset = new( 0, 900 );
        RenderFrame( studio );
        Pump( studio.WhenIdleAsync() );
        var place = Place();
        Read( "second.xhtml" );
        Read( "book.xhtml" );
        Assert.True( !Edited( studio ) && DesignParagraphWithId( studio, "a" ).Display.IsFocused, "The paragraph of the last click opened for typing or the text has no focus" );
        // A place is a line of the text, so blocks that were measured anew may move it by a few pixels.
        Assert.True( place > 500 && Math.Abs( Place() - place ) < 10, $"The reader left the chapter at {place} and came back to {Place()}" );

        Press( studio, Key.F2, PhysicalKey.F2 );
        studio.KeyTextInput( "old " );
        Execute( studio, "undo" );
        Assert.True( Edited( studio ) && DesignParagraphWithId( studio, "a" ).Editor.IsFocused, "Undo closed the paragraph that was open for typing" );
        studio.CloseTestSession();
        return;

        void Read( string path )
        {
            Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, path ) ) );
            Pump( studio.WhenIdleAsync() );
        }

        // How far the start of the chapter has moved out of sight.
        double Place()
        {
            var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
            return Math.Round( - DesignParagraphWithId( studio, "a" ).TranslatePoint( default, scroll )!.Value.Y );
        }
    }

    // #440 ("language dropdown") with the approved Reading ribbon: the list shows the language in use and changes what a click looks up.
    [ AvaloniaFact( DisplayName = "The Dictionary group of the Reading ribbon shows and changes the language and the click choice" ) ]
    public void DictionaryRibbon()
    {
        var studio = OpenReader();
        var click = CommandControls<Button>( studio, DictionaryClickChoice.CommandId, StudioRibbonTab.Reading ).Single();
        Assert.True( CommandControls<Button>( studio, DictionaryPopupCommand.CommandId, StudioRibbonTab.Reading ).Count() == 1 && click.IsEffectivelyEnabled );
        var list = RibbonTab( studio, StudioRibbonTab.Reading ).GetLogicalDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == DictionaryUiText.DictionaryLanguage );
        Assert.Equal( [ ( "Auto", true ), ( "English", false ), ( "Serbian", false ) ], Languages() );
        Assert.Equal( "Auto", Shown() );
        Choose( "Serbian" );
        Assert.Equal( [ ( "Auto", false ), ( "English", false ), ( "Serbian", true ) ], Languages() );
        Assert.Equal( "Serbian", Shown() );
        ClickWord( studio, "bank" );
        Assert.Equal( UiText.Format( DictionaryUiText.DictionaryLookupNotFound, "bank" ), ShownDictionary( studio )!.Text( "Status" ) );
        Choose( "Auto" );
        Assert.Equal( "Auto", Shown() );
        studio.CloseTestSession();
        return;

        string? Shown() => list.GetLogicalDescendants().OfType<TextBlock>().First().Text;

        MenuItem[] Items()
        {
            var menu = ( MenuFlyout ) list.Flyout!;
            menu.ShowAt( list );
            Dispatcher.UIThread.RunJobs();
            var items = menu.Items.OfType<MenuItem>().ToArray();
            menu.Hide();
            return items;
        }

        ( string, bool )[] Languages() => [ .. Items().Select( item => ( ( string ) item.Header!, item.IsChecked ) ) ];

        void Choose( string language )
        {
            Items().Single( item => Equals( item.Header, language ) ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
        }
    }

    // Issue #440 ("real screenshots per #399"): a word with two articles beside the text, with the group of the Reading ribbon.
    internal void CaptureDictionary( GuiCaptureReport report )
    {
        var studio = OpenReader();
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            studio.BesideText.Close();
            SelectDesignText( studio, "a", "The river b".Length, "The river b".Length );
            Execute( studio, DictionaryPopupCommand.CommandId );
            RenderFrame( studio );
            report.Add( studio, "dictionary-popup-" + theme, "panel", theme );
        }
    }
}
