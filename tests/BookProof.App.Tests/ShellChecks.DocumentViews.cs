using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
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
        var first = FirstCode( studio );
        ScrollTo( studio, first, 10 );
        ChooseSecondView( studio, EditorView.Split );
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
        Assert.True( read is > 10 and < 60 && TopParagraph( SecondCode( studio ) ) == read && TopParagraph( first ) == 10,
            $"Design at {read} did not lead its Code at {TopParagraph( SecondCode( studio ) )} beside the first view at {TopParagraph( first )}" );

        // Both halves show the one draft, an invalid one is named beside the last valid page, and Undo of the document serves this view as well.
        var draft = studio.Session.Open( BookSide.Revision, LongDocument );
        var original = draft.Draft;
        Type( $"Paragraph {read}.", "Newly written. " );
        Assert.True( first.Text == draft.Draft && DesignText().Contains( "Newly written.", StringComparison.Ordinal ), "Design did not follow the second view's own Code" );
        Type( $"<p>Newly", "<broken" );
        Assert.True( draft.Error is not null && DesignText().Contains( "Newly written.", StringComparison.Ordinal ) && DesignText().Contains( LongDocument, StringComparison.Ordinal ),
            "The last valid page or the note about the draft is missing: " + DesignText() );
        Execute( studio, "undo", "undo" );
        Pump( studio.WhenIdleAsync() );
        Settle( studio );
        Assert.True( draft.Draft == original && !DesignText().Contains( "Newly written.", StringComparison.Ordinal ), "Undo did not restore both halves" );

        // The choice and the place come back with the project.
        ScrollTo( studio, SecondCode( studio ), 40 );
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
        Assert.Equal( ( 20, 22, 20, 22 ), ( TopParagraph( FirstCode( studio ) ), CaretParagraph( FirstCode( studio ) ), TopParagraph( SecondCode( studio ) ), CaretParagraph( SecondCode( studio ) ) ) );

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

    // #623 ("drag floating window/tab back to strip redocks with focus, geometry and session preserved", "Verify … native drag"): the name in the header of the window is the handle. What the window
    // covers is no target, a drop beside the strip changes nothing, and a drop on the strip gives the tab the place where it fell. The pane goes on with the caret, the place and the keyboard of the
    // window, the edit stays one step of the history, and the next window opens where this one stood.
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

        var steps = studio.Session.CaptureHistory( null ).UndoTransactions;
        PlaceCaret( view, 63 );
        view.Document.Insert( view.CaretOffset, "Newly written. " );
        ScrollTo( studio, view, 61 );
        ( window.Width, window.Height ) = ( window.MinWidth, window.MinHeight );
        window.UpdateLayout();
        SaveCapture( window, "floating-document.png" );

        // The window covers the beginning of the strip.
        var last = studio.DocumentTabs.Items.OfType<TabItem>().Last();
        var onLast = last.TranslatePoint( new( last.Bounds.Width - 4, last.Bounds.Height / 2 ), studio )!.Value;
        var strip = new Rect( studio.DocumentTabs.TranslatePoint( default, studio )!.Value, studio.DocumentTabs.Bounds.Size );
        Point covered = new( window.Bounds.Width - 4, onLast.Y );
        Assert.True( strip.Contains( covered ) && onLast.X > window.Bounds.Width && onLast.Y < window.Bounds.Height, $"The strip at {strip} does not stand partly under the window of {window.Bounds.Size}" );
        DragBack( covered, marked: false );
        DragBack( new( onLast.X, window.Bounds.Height + 200 ), marked: false );
        Assert.True( ReferenceEquals( window, studio.FloatingDocumentWindow ) && studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( [ LongDocument, "second.xhtml" ] ), "A drop beside the tabs returned the document" );
        DragBack( onLast, marked: true );
        Settle( studio );
        var pane = FirstCode( studio );
        Assert.True( studio.FloatingDocumentWindow is null && studio.State is { FloatingDocument: null, ActivePath: LongDocument } &&
            studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( [ "second.xhtml", LongDocument ] ), "The document did not return to the place in the strip where it was dropped" );
        Assert.True( TopParagraph( pane ) == 61 && CaretParagraph( pane ) == 63 && pane.TextArea.IsKeyboardFocusWithin,
            $"The pane shows {TopParagraph( pane )} with the caret in {CaretParagraph( pane )}, focus: {pane.TextArea.IsKeyboardFocusWithin}" );
        Assert.True( studio.Session.CaptureHistory( null ).UndoTransactions == steps + 1 && pane.Text.Contains( "Newly written.", StringComparison.Ordinal ), "The edit of the window is no step of the history" );
        Execute( studio, "undo" );
        Assert.True( !pane.Text.Contains( "Newly written.", StringComparison.Ordinal ) && Preserved( studio.Session.Project.After!, revision ), "Undo in the pane did not take the edit of the window back" );

        Execute( studio, "float-document" );
        Assert.True( studio.FloatingDocumentWindow is { } next && next.Bounds.Size == window.Bounds.Size, "The next window did not open with the size of the last one" );
        studio.CloseTestSession();
        return;

        void DragBack( Point to, bool marked )
        {
            Drag( window, window.GetVisualDescendants().OfType<Border>().Single( border => AutomationProperties.GetName( border ) == LongDocument ), to, () => Assert.Equal( marked, Marked() ) );
            Pump( studio.WhenIdleAsync() );
        }

        // The mark stands between the tabs where the document would go.
        bool Marked() => studio.GetVisualDescendants().OfType<Border>().Any( border => border is { IsVisible: true } && border.Classes.Contains( StudioClasses.TabDropMark ) );
    }

    /// <summary>A revision whose first document has 90 paragraphs, one in each line of its source, shown alone in the pane.</summary>
    private StudioWindow OpenLongDocument()
    {
        var studio = OpenTwoChapterRevision( Document( 90 ), Document( 2 ) );
        Execute( studio, "current-html" );
        return studio;

        static string Document( int paragraphs ) => "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>Long</title></head><body>\n" +
            string.Concat( Enumerable.Range( 1, paragraphs ).Select( number => string.Create( CultureInfo.InvariantCulture, $"<p>Paragraph {number}. The reader follows this sentence.</p>\n" ) ) ) + "</body></html>";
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
        code.ScrollToVerticalOffset( ( line - 1 ) * code.TextArea.TextView.DefaultLineHeight );
        code.UpdateLayout();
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
