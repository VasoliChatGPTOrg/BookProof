using Avalonia.Controls.Primitives;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.UI.Controls;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// Issue #573, criterion 3: the presses, moves and releases that a platform reports for a finger select, edit and scroll the documents of the shared workspace.
internal sealed partial class SingleViewSuite
{
    private const string StartHandle = ":start";
    private const string EndHandle = ":end";

    internal async Task CodeByTouch()
    {
        var ( view, _, studio ) = Open( 1280, 800, true );
        var code = OpenLongCode( view, studio );
        var line = code.Document.GetLineByNumber( 6 ).Offset;
        var word = code.Text.IndexOf( "holds", line, StringComparison.Ordinal );
        var some = word + "holds some".Length;

        await HoldAsync( view, At( word + 2 ) );
        Assert.True( code.SelectedText == "holds" && code.ContextMenu is { IsOpen: true }, "Holding a word selected '" + code.SelectedText + "' or did not open the menu" );
        code.ContextMenu!.Close();
        Settle( view );
        Slide( view, Handle( view, EndHandle ), At( some ) - At( word + "holds".Length ) );
        Assert.Equal( "holds some", code.SelectedText );
        Slide( view, Handle( view, StartHandle ), At( line + "<p>".Length ) - At( word ) );
        Assert.Equal( "Line 5 holds some", code.SelectedText );
        var remembered = studio.State.ViewFor( BookSide.Revision, studio.State.ActivePath! );
        Assert.True( ( remembered.SelectionStart, remembered.SelectionEnd ) == ( code.SelectionStart, some ), "The workspace does not remember the selection of the handles" );
        CheckReport( view );
        report?.Add( view, "single-view-tablet-code-selection", "single-view", "light" );
        // A handle that passes the other one takes its place.
        Slide( view, Handle( view, StartHandle ), At( some + " words".Length ) - At( code.SelectionStart ) );
        Assert.Equal( " words", code.SelectedText );

        // #573, #675 run 2743. The handle press can still be inside the platform's double-tap window.
        var doubleTapTime = Application.Current!.PlatformSettings!.GetDoubleTapTime( PointerType.Touch );
        await Task.Delay( doubleTapTime, TestContext.Current.CancellationToken );
        Tap( view, At( word ) );
        Assert.True( code is { SelectionLength: 0 } && code.CaretOffset == word, "A tap did not place the caret but selected '" + code.SelectedText + "'" );
        Slide( view, Handle( view ), At( some ) - At( word ) );
        Assert.True( code.CaretOffset == some, "The handle of the caret left it at " + code.CaretOffset + " instead of " + some );
        // #675, run 52213261138. As in DesignByTouch, stop with the finger so the next gesture has a stable target.
        ScrollViewer.SetIsScrollInertiaEnabled( code.TextArea.FindAncestorOfType<ScrollViewer>()!, false );
        Slide( view, At( word ), new( 0, - 60 ), FastMoves );
        Assert.True( code is { VerticalOffset: > 0, SelectionLength: 0 } && code.CaretOffset == some, "A swipe in Code did not only scroll it" );
        view.KeyTextInput( "x" );
        Settle( view );
        Assert.True( code.Text.IndexOf( "holds somex words", line, StringComparison.Ordinal ) == word && Handles( view ) is [], "Typing kept the handles or lost the caret" );

        var target = At( word + 1 );
        var textView = code.TextArea.TextView;
        Assert.True( new Rect( textView.Bounds.Size ).Contains( view.TranslatePoint( target, textView )!.Value ), "The double tap would miss the text after scrolling" );
        DoubleTap( view, target );
        Assert.Equal( "holds", code.SelectedText );
        view.KeyTextInput( "has" );
        Settle( view );
        Assert.True( code.Text.IndexOf( "Line 5 has somex", line, StringComparison.Ordinal ) > 0, "Typing did not replace the word of a double tap" );
        view.Close();
        return;

        Point At( int offset )
        {
            var text = code.TextArea.TextView;
            var middle = text.GetVisualPosition( new( code.Document.GetLocation( offset ) ), VisualYPosition.LineMiddle ) - text.ScrollOffset;
            return text.TranslatePoint( middle, view )!.Value;
        }
    }

    internal async Task DesignByTouch()
    {
        var ( view, _, studio ) = Open( 390, 844, true );
        var design = studio.Views[ BookSide.Revision ].DesignScroll!;
        // After a swipe the page glides on for as long as the clock says, so on a busy machine the way back would be too short. It stops with the finger here.
        ScrollViewer.SetIsScrollInertiaEnabled( design, false );
        var ( focused, offset ) = ( Focused( view ), design.Offset.Y );
        var middle = design.TranslatePoint( new( design.Bounds.Width / 2, design.Bounds.Height / 2 ), view )!.Value;
        Slide( view, middle, new( 0, - 60 ), FastMoves );
        Assert.True( design.Offset.Y > offset && ReferenceEquals( Focused( view ), focused ), "A swipe in Design did not only scroll it" );
        // The page opens at its very beginning (#414), so the way back ends where it started.
        var scrolled = design.Offset.Y;
        Slide( view, middle, new( 0, 120 ), FastMoves );
        Assert.True( design.Offset.Y < scrolled && design.Offset.Y <= offset && ReferenceEquals( Focused( view ), focused ), "A swipe back in Design did not only scroll it" );

        var paragraph = Paragraph( design, "A small editorial test" );
        // A tap on the held word itself could come soon enough to be the second one of a double tap.
        var ( held, tapped ) = ( PointIn( view, paragraph.Display, "editorial" ), PointIn( view, paragraph.Display, "small" ) );
        await HoldAsync( view, held );
        Assert.True( paragraph.Editor is { IsEffectivelyVisible: true, SelectedText: "editorial" }, "Holding a word did not open its paragraph with the word selected" );
        Assert.True( view.GetVisualDescendants().OfType<TextSelectionHandle>().Count( handle => handle.IsEffectivelyVisible ) == 2, "The selected word has no handles" );
        CheckReport( view );
        report?.Add( view, "single-view-phone-design-selection", "single-view", "light" );
        Tap( view, tapped );
        var caret = paragraph.Editor.CaretIndex;
        Assert.True( paragraph.Editor.SelectedText is "" && caret > "A ".Length && caret < "A small".Length, "A tap left the caret at " + caret + " with '" + paragraph.Editor.SelectedText + "'" );
        await HoldAsync( view, held, tapped - held );
        Assert.Equal( "small editorial", paragraph.Editor.SelectedText.Trim() );
        Tap( view, tapped );
        // The platform's text box would drag its caret along with the finger, so nobody could scroll a paragraph that fills a phone.
        ( caret, offset ) = ( paragraph.Editor.CaretIndex, design.Offset.Y );
        Slide( view, tapped, new( 0, - 60 ), FastMoves );
        Assert.True( design.Offset.Y > offset && paragraph.Editor.CaretIndex == caret && ReferenceEquals( Focused( view ), paragraph.Editor ), "A swipe over the open paragraph did not only scroll it" );
        view.Close();
    }

    internal async Task OriginalByTouch()
    {
        var ( view, _, studio ) = Open( 1280, 800, true );
        Wait( () => studio.ExecuteAsync( "mode-compare" ) );
        Settle( view );
        var text = studio.Views[ BookSide.Original ].DesignScroll!.GetVisualDescendants().OfType<DesignTextBlock>().First( block => Shown( block ).Contains( "This paragraph", StringComparison.Ordinal ) );
        text.BringIntoView();
        Settle( view );

        await HoldAsync( view, PointIn( view, text, "contains" ) );
        var copy = text.ContextMenu!.Items.OfType<MenuItem>().First();
        Assert.True( text.SelectedText == "contains" && text.ContextMenu.IsOpen && copy.IsEffectivelyEnabled, "Holding a word selected '" + text.SelectedText + "' or offered no copy" );
        Assert.True( studio.State.ActiveSide == BookSide.Original, "Holding a word of the original did not make it the active document" );
        text.ContextMenu.Close();
        Settle( view );
        var width = EdgeOf( view, text, "contains a word", true ) - EdgeOf( view, text, "contains", true );
        Slide( view, Handle( view, EndHandle ), width );
        Assert.Equal( "contains a word", text.SelectedText );
        Slide( view, Handle( view, StartHandle ), EdgeOf( view, text, "paragraph", false ) - EdgeOf( view, text, "contains", false ) );
        Assert.Equal( "paragraph contains a word", text.SelectedText );
        CheckReport( view );
        report?.Add( view, "single-view-tablet-original-selection", "single-view", "light" );
        Tap( view, PointIn( view, text, "split" ) );
        Assert.True( text.SelectedText is "" && Handles( view ) is [], "A tap kept the selection '" + text.SelectedText + "'" );
        view.Close();
    }

    internal async Task RowMenuByTouch()
    {
        var ( view, _, studio ) = Open( 1280, 800, true );
        // The two rows lie at the same height, so a finger that held them in the middle would give the platform a double tap instead of the second hold.
        await HoldRowAsync<TreeViewItem>( "focus-book", studio.FindControl<TreeView>( "StudioBookTree" )!, 0.25 );
        await HoldRowAsync<ListBoxItem>( "focus-changes", studio.FindControl<ListBox>( "StudioChanges" )!, 0.75 );
        view.Close();
        return;

        async Task HoldRowAsync<T>( string show, ItemsControl list, double across ) where T : Control, ISelectable
        {
            Wait( () => studio.ExecuteAsync( show ) );
            Settle( view );
            Rows()[ 0 ].IsSelected = true;
            Settle( view );
            var held = Rows()[ ^ 1 ];
            Assert.False( held.IsSelected );
            T[] actedOn = [];
            list.ContextMenu!.Opening += ( _, _ ) => actedOn = [ .. Rows().Where( row => row.IsSelected ) ];
            await HoldAsync( view, held.TranslatePoint( new( held.Bounds.Width * across, held.Bounds.Height / 2 ), view )!.Value );
            Assert.True( list.ContextMenu.IsOpen, "A held row opened no menu" );
            Assert.Equal( [ held ], actedOn );
            list.ContextMenu.Close();
            Settle( view );
            return;

            // The rows that the pane shows in full, so the finger reaches them.
            T[] Rows() => [ .. list.GetVisualDescendants().OfType<T>().Where( row => row.IsEffectivelyVisible && row.TranslatePoint( new( 0, row.Bounds.Height ), list )!.Value.Y <= list.Bounds.Height ) ];
        }
    }

    /// <summary>Opens the book in Code with a file that is longer than the editor.</summary>
    private static TextEditor OpenLongCode( Avalonia.Controls.Window view, StudioWindow studio )
    {
        Wait( () => studio.ExecuteAsync( "view-code" ) );
        Settle( view );
        var code = studio.Views[ BookSide.Revision ].Editors.Values.Single();
        code.Document.Text = "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>Lines</title></head><body>\n"
            + string.Concat( Enumerable.Range( 1, 200 ).Select( line => "<p>Line " + line + " holds some words</p>\n" ) ) + "</body></html>";
        Settle( view );
        return code;
    }

    private static string Shown( SelectableTextBlock text ) => text.Inlines?.Text ?? text.Text ?? "";

    private static EditableDesignParagraph Paragraph( ScrollViewer design, string start ) =>
        design.GetVisualDescendants().OfType<EditableDesignParagraph>().First( paragraph => Shown( paragraph.Display ).StartsWith( start, StringComparison.Ordinal ) );

    /// <summary>The middle of a word in the view.</summary>
    private static Point PointIn( Avalonia.Controls.Window view, SelectableTextBlock text, string word ) =>
        text.TranslatePoint( text.TextLayout.HitTestTextRange( Shown( text ).IndexOf( word, StringComparison.Ordinal ), word.Length ).First().Center, view )!.Value;

    /// <summary>The first or the last edge of some words in the view.</summary>
    private static Point EdgeOf( Avalonia.Controls.Window view, SelectableTextBlock text, string words, bool end )
    {
        var offset = Shown( text ).IndexOf( words, StringComparison.Ordinal ) + ( end ? words.Length : 0 );
        return text.TranslatePoint( text.TextLayout.HitTestTextPosition( offset ).Center, view )!.Value;
    }

    private static object? Focused( Avalonia.Controls.Window view ) => view.FocusManager?.GetFocusedElement();

    private static TouchSelectionHandle[] Handles( Avalonia.Controls.Window view ) =>
        [ .. view.GetVisualDescendants().OfType<TouchSelectionHandle>().Where( handle => handle.IsEffectivelyVisible ) ];

    /// <summary>The middle of a shown handle: of the only one, the caret's, or of one end of the selection.</summary>
    private static Point Handle( Avalonia.Controls.Window view, string? role = null )
    {
        var shown = Handles( view ).Single( handle => role is null || handle.Classes.Contains( role ) );
        return shown.TranslatePoint( new( shown.Bounds.Width / 2, shown.Bounds.Height / 2 ), view )!.Value;
    }
}
