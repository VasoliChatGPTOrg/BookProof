using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Controls;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SingleView.Tests;

// Issue #573, criterion 3: the on-screen keyboard covers the lower part of the view, and the workspace leaves the text that takes the typing above it.
internal sealed partial class SingleViewSuite
{
    internal void TypingInDesign( string name, int width, int height, int keyboard )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        var design = studio.Views[ BookSide.Revision ].DesignScroll!;
        var before = Parts( studio, design );
        var paragraph = Paragraph( design, "A small editorial test" );
        var at = PointIn( view, paragraph.Display, "editorial" );
        Tap( view, at );
        Assert.True( ReferenceEquals( Focused( view ), paragraph.Editor ) && AsksForKeyboard( paragraph.Editor ), "A tap in Design does not open the keyboard" );

        ShowKeyboard( view, host, keyboard );
        CheckInside( studio, new( 0, 0, width, height - keyboard ) );
        CheckTypingRoom( studio, design, before );
        CheckReport( view );
        var text = paragraph.Editor.FindDescendantOfType<TextPresenter>()!;
        CheckCaret( view, text, text.CursorRectangle, height - keyboard );
        report?.Add( view, "single-view-" + name + "-typing-design", "single-view", "light" );
        view.KeyTextInput( "x" );
        Settle( view );
        Assert.True( paragraph.Editor.Text!.Contains( "x", StringComparison.Ordinal ) && ReferenceEquals( Focused( view ), paragraph.Editor ), "The workspace took the focus from the typing" );

        ShowKeyboard( view, host, 0 );
        Assert.True( Parts( studio, design ) == before, "The workspace shows " + Parts( studio, design ) + " after the keyboard closed instead of " + before );
    } );
    }

    internal void TypingInCode( string name, int width, int height, int keyboard )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        var code = OpenLongCode( view, studio );
        var before = Parts( studio, code );
        code.TextArea.Focus();
        // The last whole line of the editor is the first one that a keyboard covers.
        var lines = code.TextArea.TextView;
        code.CaretOffset = lines.GetDocumentLineByVisualTop( lines.ScrollOffset.Y + lines.Bounds.Height - lines.DefaultLineHeight ).Offset + "<p>".Length;
        Settle( view );
        Assert.True( AsksForKeyboard( code.TextArea ), "Code does not open the keyboard" );

        ShowKeyboard( view, host, keyboard );
        CheckInside( studio, new( 0, 0, width, height - keyboard ) );
        CheckTypingRoom( studio, code, before );
        CheckReport( view );
        var caret = lines.GetVisualPosition( code.TextArea.Caret.Position, VisualYPosition.LineTop ) - lines.ScrollOffset;
        CheckCaret( view, lines, new( caret, new Size( 1, lines.DefaultLineHeight ) ), height - keyboard );
        report?.Add( view, "single-view-" + name + "-typing-code", "single-view", "light" );
        ShowKeyboard( view, host, 0 );
        Assert.True( Parts( studio, code ) == before, "The workspace shows " + Parts( studio, code ) + " after the keyboard closed instead of " + before );
    } );
    }

    /// <summary>Only what takes the typing keeps its height, a keyboard that covers nothing changes nothing, and the original opens no keyboard.</summary>
    internal void TypingInTools()
    {
        TouchTest( 390,
            844,
            true,
            ( view, host, studio ) =>
    {
        var code = OpenLongCode( view, studio );
        var before = Parts( studio, code );
        // A keyboard that floats above the view does not reach its lower edge.
        host.FollowKeyboard( null, new( InputPaneState.Open, null, new( 40, 300, 310, 260 ) ) );
        Settle( view );
        Assert.True( Parts( studio, code ) == before, "A floating keyboard took height from the workspace" );

        ShowKeyboard( view, host, 336 );
        CheckTypingRoom( studio, code, before );
        // The button of a panel hides a panel that a person sees, and shows one that is only folded.
        Wait( () => studio.ExecuteAsync( "toggle-panel:" + WorkspaceDockingState.ValidationPane ) );
        Settle( view );
        Assert.True( studio.BottomHost.Bounds.Height > 0, "The button of a folded panel hid it" );
        Wait( () => studio.ExecuteAsync( "focus-" + WorkspaceDockingState.FindPane ) );
        Settle( view );
        Assert.True( studio.BottomHost.Bounds.Height > 0 && Focused( view ) is TextBox query && studio.BottomHost.IsVisualAncestorOf( query ), "The search in the book stayed folded, with the focus on " + Focused( view ) );
        // A side panel stands under the text of this phone. It takes no height from the typing in the text either.
        Wait( () => studio.ExecuteAsync( "focus-" + WorkspaceDockingState.BookPane ) );
        Settle( view );
        Touch( "StudioBookContentsView" );
        var filter = Touch( "StudioContentsFilter" );
        Assert.True( ReferenceEquals( Focused( view ), filter ) && filter.TranslatePoint( new( 0, filter.Bounds.Height ), view )!.Value.Y <= 508, "The filter of the contents does not take the typing above the keyboard" );
        CheckReport( view );
        code.TextArea.Focus();
        Settle( view );
        Assert.False( studio.LeftHost.IsVisible, "The contents keep their height although the text takes the typing" );
        ( ( TabItem ) studio.Ribbon.SelectedItem! ).Focus();
        Settle( view );
        Assert.True( Parts( studio, code ) is var ribbon && ribbon.Ribbon == before.Ribbon && ribbon.Bottom == 0, "The ribbon stays folded although it has the focus: " + ribbon );
        code.TextArea.Focus();
        Settle( view );
        CheckTypingRoom( studio, code, before );

        code.IsReadOnly = true;
        Assert.False( AsksForKeyboard( code.TextArea ), "Text that nobody can change opens the keyboard" );
        return;

        Control Touch( string name )
        {
            var control = studio.LeftHost.GetVisualDescendants().OfType<Control>().First( candidate => candidate.Name == name );
            Tap( view, control.TranslatePoint( new( control.Bounds.Width / 2, control.Bounds.Height / 2 ), view )!.Value );
            return control;
        }
    } );
    }

    /// <summary>The typing in a dialog leaves the workspace behind it alone, and goes back to its text when the dialog closes.</summary>
    internal void TypingInDialog()
    {
        TouchTest( 390,
            844,
            true,
            ( view, host, studio ) =>
    {
        var code = OpenLongCode( view, studio );
        code.TextArea.Focus();
        ShowKeyboard( view, host, 336 );
        var ( tall, _ ) = ShowFixture( studio, 2000 );
        Settle( view );
        CheckInside( tall, new( 12, 12, 366, 484 ) );
        CheckInside( studio, new( 0, 0, 390, 844 ) );
        CheckReturn( tall );

        var asked = studio.ExecuteAsync( "source-go-line" );
        Settle( view );
        var dialog = view.GetVisualDescendants().OfType<Vipl.BookProof.App.Window>().Single( window => window.IsModal );
        var field = dialog.GetVisualDescendants().OfType<TextBox>().First();
        Tap( view, field.TranslatePoint( new( field.Bounds.Width / 2, field.Bounds.Height / 2 ), view )!.Value );
        Assert.True( ReferenceEquals( Focused( view ), field ) && AsksForKeyboard( field ), "The dialog does not take the typing" );
        Assert.True( OnScreen( dialog ).Bottom <= 508, "The dialog ends at " + OnScreen( dialog ).Bottom + ", under the keyboard" );
        report?.Add( view, "single-view-phone-typing-dialog", "single-view", "light" );
        CheckReturn( dialog );
        Wait( () => asked );
        return;

        void CheckReturn( Vipl.BookProof.App.Window closing )
        {
            closing.Close();
            Settle( view );
            Assert.True( ReferenceEquals( Focused( view ), code.TextArea ), "Closing " + closing.Title + " left the focus on " + Focused( view ) );
            CheckInside( studio, new( 0, 0, 390, 508 ) );
        }
    } );
    }

    /// <summary>The heights that the workspace gives its parts, its scale, and the choices of the person that a project keeps.</summary>
    private sealed record WorkspaceParts( double Ribbon, bool Books, double Bottom, bool Status, double Document, double Scale, bool? BottomTools, bool RibbonCollapsed );

    private static WorkspaceParts Parts( StudioWindow studio, Control document ) => new( studio.Ribbon.Bounds.Height,
        studio.BookTabs.IsEffectivelyVisible,
        studio.BottomHost.Bounds.Height,
        studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( StudioClasses.Status ) ).IsEffectivelyVisible,
        document.Bounds.Height,
        OnScreen( studio ).Width / studio.Bounds.Width,
        studio.State.ToolLayout?.BottomVisible,
        studio.State.RibbonCollapsed );

    private static void CheckTypingRoom( StudioWindow studio, Control document, WorkspaceParts before )
    {
        var typing = Parts( studio, document );
        var expected = before with
        {
            Ribbon = StudioLayout.Number( "Ribbon.TabHeight", studio ),
            Books = false,
            Bottom = 0,
            Status = false,
            Document = typing.Document
        };
        Assert.True( typing == expected, "The workspace shows " + typing + " above the keyboard instead of " + expected );
        Assert.True( typing.Document >= before.Document, "The document lost height to the keyboard: " + before.Document + " to " + typing.Document );
    }

    private static void CheckCaret( Avalonia.Controls.Window view, Visual text, Rect caret, double bottom )
    {
        var shown = new Rect( text.TranslatePoint( caret.TopLeft, view )!.Value, text.TranslatePoint( caret.BottomRight, view )!.Value );
        var clip = text.GetTransformedBounds()!.Value.Clip.Inflate( TargetTolerance );
        Assert.True( shown.Bottom <= bottom + TargetTolerance && clip.Contains( shown.TopLeft ) && clip.Contains( shown.BottomLeft ), "The caret stands at " + shown + ", outside " + clip );
    }

    /// <summary>Whether the platform would open its keyboard for the focus.</summary>
    private static bool AsksForKeyboard( InputElement focus )
    {
        TextInputMethodClientRequestedEventArgs request = new()
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
        };
        focus.RaiseEvent( request );
        return request.Client is not null;
    }

    /// <summary>Reports a keyboard at the lower edge of the view as the platforms do. The headless platform has none of its own.</summary>
    private static void ShowKeyboard( Avalonia.Controls.Window view, SingleViewHost host, double height )
    {
        var size = view.ClientSize;
        host.FollowKeyboard( null, new( height > 0 ? InputPaneState.Open : InputPaneState.Closed, null, new( 0, size.Height - height, size.Width, height ) ) );
        Settle( view );
    }
}
