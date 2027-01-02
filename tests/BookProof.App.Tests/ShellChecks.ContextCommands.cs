using Avalonia.Automation;
using Xunit.Sdk;

namespace Vipl.BookProof.App.Tests;

// Issue #748 ("Select a table, link, image and footnote in turn. Change contextual controls accordingly. Cancel a dialog without losing the range. Toggle the
// mini toolbar, switch drawing tools and verify the first stroke").
public sealed partial class ShellChecks
{
    // #748, "change contextual controls accordingly" and "cancel a dialog without losing the range". Before this issue the tabs of an image, a link,
    // a note and a table started the commands that insert such an object, so a button named "Alt text" was the same command as "Insert image".
    [ AvaloniaTheory( DisplayName = "The tab of a selected object edits that object, and a canceled dialog keeps the source and the selected range" ) ]
    [ InlineData( "view-code" ), InlineData( "view-split" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void ContextCommandsEditTheSelectedObject( string view )
    {
        const string book = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Objects</title></head><body>"
            + "<table><tr><td>Cell</td></tr></table><p><img alt='Picture' src='image.png'/><a href='#end'>Local link</a> and a note<a id='ref' epub:type='noteref' role='doc-noteref' href='#note'>Seventh</a>.</p>"
            + "<aside id='note' epub:type='footnote' role='doc-footnote'><p>Note content</p></aside><p id='end'>Plain paragraph</p></body></html>";
        var studio = OpenRevisionSource( book );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain paragraph", 1, view );
        Assert.Equal( view == "view-split" ? EditorView.Split : EditorView.Code, studio.State.Editor );
        var source = code.Text;
        string[] all = [ "image-replace", "image-alt", "image-size", "table-properties", "edit-link", "footnote-edit" ];
        Assert.All( all, command => Assert.NotNull( studio.CommandUnavailable( command ) ) );

        Opens<SourceImageDialog>( "Picture", StudioRibbonTab.Image, "image-replace", RichContentText.ChooseBookImage );
        Opens<SourceImageDialog>( "Picture", StudioRibbonTab.Image, "image-alt", RichContentText.ImageAlternativeText );
        Opens<SourceImageDialog>( "Picture", StudioRibbonTab.Image, "image-size", RichContentText.ImageWidthPixels );
        Opens<SourceTableDialog>( "Cell", StudioRibbonTab.Table, "table-properties", null );
        Opens<SourceLinkDialog>( "Local link", StudioRibbonTab.Link, "edit-link", RichContentText.LinkReference );
        Opens<FootnoteDialog>( "Note content", StudioRibbonTab.Footnote, "footnote-edit", null );
        Opens<FootnoteDialog>( "Seventh", StudioRibbonTab.Footnote, "footnote-edit", null );
        studio.CloseTestSession();
        return;

        void Opens<T>( string marker, StudioRibbonTab tab, string command, string? field ) where T : DialogView
        {
            var start = source.IndexOf( marker, StringComparison.Ordinal );
            code.TextArea.Focus();
            code.Select( start, marker.Length );
            Dispatcher.UIThread.RunJobs();
            // Each of these commands is on the tab of its own object, and the commands of the other objects are off.
            SelectRibbonPage( studio, tab );
            Settle( studio );
            Assert.Contains( studio.Commands[ command ], button => button is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } );
            Assert.Null( studio.CommandUnavailable( command ) );
            Assert.Equal( command.StartsWith( "image-", StringComparison.Ordinal ) ? 3 : 1, all.Count( other => studio.CommandUnavailable( other ) is null ) );
            if ( view == "view-split" )
            {
                SaveCapture( studio, $"win19-748-{command}.png" );
            }

            var ( dialog, running ) = OpenViewDialog<T>( studio, command );
            if ( field is not null )
            {
                WaitForUi( () => dialog.GetVisualDescendants().OfType<InputElement>().Any( control => control.IsFocused && AutomationProperties.GetName( control ) == field ) );
            }
            dialog.Close();
            Pump( running );
            Assert.Equal( source, code.Text );
            Assert.Equal( ( start, marker.Length ), ( code.SelectionStart, code.SelectionLength ) );
        }
    }

    // #748, "toggle the mini toolbar".
    [ AvaloniaFact( DisplayName = "Text selected with the mouse has its commands above it in Edit and in Reading; the keyboard, a click, a canceled selection and the turned off toolbar show none" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void MiniToolbarFollowsThePointerSelection()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Selection</title></head><body><p id='before'>A line before the text.</p><p id='a'>The river bank was quiet.</p>"
            + "<p id='after'>A line after the text.</p></body></html>";
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-design" );
        Assert.Null( studio.CommandUnavailable( "mini-toolbar" ) );

        var toolbar = Select( "river", "was" );
        Assert.Equal( [ "bold", "italic", "underline", "strikethrough", "clear-formatting", "insert-link", "annotate-highlight", "annotate-note" ], ToolbarCommands( studio ) );
        Assert.Equal( DocumentSurfacesText.MiniToolbar, AutomationProperties.GetName( toolbar ) );
        Assert.False( toolbar.IsKeyboardFocusWithin, "The toolbar took the focus from the text" );
        RenderFrame( studio );
        var text = DesignTextPoint( studio, Paragraph().Display, "river" );
        var place = new Rect( toolbar.TranslatePoint( default, studio )!.Value, toolbar.Bounds.Size );
        Assert.True( place.Bottom < text.Y && text.Y - place.Bottom < 40 && Math.Abs( place.Left - text.X ) < 30,
            $"The toolbar at {place} does not stand over the text at {text}" );
        SaveCapture( studio, "win19-748-mini-toolbar.png" );

        // Escape closes only the toolbar. The selection stays, and the same range is not shown again by a press that changes nothing.
        KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Dispatcher.UIThread.RunJobs();
        Assert.Null( MiniToolbar( studio ) );
        Assert.Equal( "river bank ", Paragraph().Display.SelectedText );

        // The keyboard has the same commands in the ribbon, so its selection keeps the lines around it free.
        SelectDesignText( studio, "a", 0, 3 );
        Pump( studio.WhenIdleAsync() );
        Assert.Null( MiniToolbar( studio ) );

        // A command of the toolbar works on the selected text and closes it.
        Select( "bank", " was" );
        Press( "bold" );
        Assert.Contains( "The river <b>bank</b> was", studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!.Draft, StringComparison.Ordinal );
        Assert.Null( MiniToolbar( studio ) );

        // A click into the text elsewhere leaves no toolbar over it.
        Select( "quiet", "." );
        ClickDesignText( studio, DesignParagraphWithId( studio, "after" ).Display, "line" );
        Pump( studio.WhenIdleAsync() );
        Assert.Null( MiniToolbar( studio ) );

        // Reading offers what a reader does with a text.
        Execute( studio, "workspace-reading" );
        Select( "quiet", "." );
        Assert.Superset( new HashSet<string> { "annotate-highlight", "annotate-note" }, ToolbarCommands( studio ).ToHashSet() );
        Press( "annotate-highlight" );
        Assert.Single( studio.State.Annotations );

        // The choice is a command with a state, and the project keeps it.
        Execute( studio, "mini-toolbar" );
        Assert.True( studio.State.HideSelectionToolbar );
        DragText( "river", "was" );
        Assert.Null( MiniToolbar( studio ) );
        ReopenProject( studio, "toolbar.bookproof" );
        Assert.True( studio.State.HideSelectionToolbar, "The project did not keep the choice" );
        Execute( studio, "mini-toolbar", "workspace-edit", "view-design" );
        Assert.NotNull( Select( "river", "was" ) );
        studio.CloseTestSession();
        return;

        EditableDesignParagraph Paragraph() => DesignParagraphWithId( studio, "a" );

        void DragText( string from, string to )
        {
            DragDesignText( studio, Paragraph().Display, from, Paragraph().Display, to );
            Pump( studio.WhenIdleAsync() );
        }

        DialogView Select( string from, string to )
        {
            DragText( from, to );
            return MiniToolbar( studio ) ?? throw new XunitException( $"No toolbar for the text from \"{from}\" to \"{to}\"" );
        }

        void Press( string command )
        {
            var button = ToolbarButtons( studio ).Single( button => studio.Commands[ command ].Contains( button ) );
            button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
        }
    }

    /// <summary>The toolbar over the selected text, if it is on show.</summary>
    private static DialogView? MiniToolbar( StudioWindow studio ) => studio.BesideText.View is { } view && AutomationProperties.GetName( view ) == DocumentSurfacesText.MiniToolbar ? view : null;

    private static IEnumerable<Button> ToolbarButtons( StudioWindow studio ) => MiniToolbar( studio )!.GetVisualDescendants().OfType<Button>();

    private static string[] ToolbarCommands( StudioWindow studio ) => [ .. ToolbarButtons( studio ).Select( button => studio.Commands.Single( command => command.Value.Contains( button ) ).Key ) ];

    // #748, "switch drawing tools and verify the first stroke".
    [ AvaloniaFact( DisplayName = "The first stroke after every change of the drawing tool is drawn, and the eraser removes with its first touch" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void FirstStrokeFollowsEveryToolChange()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ink</title></head><body><p id='a'>The river bank was quiet in the evening.</p></body></html>";
        var studio = OpenRevisionSource( source );
        ReadingChecks.InkProbe ink = new( studio );
        Execute( studio, "view-design" );
        RenderFrame( studio );
        ( string Command, InkTool Tool )[] tools = [ ( "ink-pen", InkTool.Pen ), ( "ink-pencil", InkTool.Pencil ), ( "ink-marker", InkTool.Marker ) ];
        // Every ordered pair of tools, so each tool follows each other tool.
        foreach ( var ( first, second ) in tools.SelectMany( first => tools.Where( second => second != first ).Select( second => ( first, second ) ) ) )
        {
            Execute( studio, first.Command );
            ink.Underline( "river" );
            Execute( studio, second.Command );
            ink.Underline( "quiet" );
            Assert.Equal( [ first.Tool, second.Tool ], studio.State.Ink.Select( stroke => stroke.Tool ) );
            SaveCapture( studio, $"win19-748-{second.Command}-after-{first.Command}.png" );
            Execute( studio, "ink-eraser" );
            ink.Underline( "river" );
            Assert.Equal( [ second.Tool ], studio.State.Ink.Select( stroke => stroke.Tool ) );
            ink.Underline( "quiet" );
            Assert.Empty( studio.State.Ink );
            Assert.Null( MiniToolbar( studio ) );
            // The tool is off again before the next pair.
            Execute( studio, "ink-eraser" );
            Assert.Null( studio.ActiveInkMode );
        }
        studio.CloseTestSession();
    }
}
