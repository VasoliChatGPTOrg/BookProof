using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;
using Xunit;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #573 and #675. A held word must not also take the plain tap path when the finger lifts.
    [ AvaloniaFact( DisplayName = "Holding text suppresses the edit click and the next tap still edits once" ) ]
    public async Task DistinguishesHoldFromTap()
    {
        var ( window, text ) = OpenTouchText();
        try
        {
            var clicks = 0;
            DesignTextClick.Attach( text, () => true, _ =>
            {
                clicks ++;
                return true;
            } );
            await HoldAsync( window, Middle( text, window, "more" ) );
            Assert.Equal( 0, clicks );
            Assert.Equal( "more", text.SelectedText );
            // Dismiss the Fluent copy menu so the following tap reaches the text.
            text.ContextFlyout?.Hide();
            Dispatcher.UIThread.RunJobs();
            Tap( window, Middle( text, window, "Two" ) );
            Assert.Equal( 1, clicks );
        }
        finally
        {
            window.Close();
        }
    }

    private static ( Window Window, DesignTextBlock Text ) OpenTouchText()
    {
        DesignTextBlock text = new()
        {
            Text = "Two words, then more.",
            Padding = new( 20, 10 ),
            Background = Brushes.Transparent
        };
        Window window = new()
        {
            Styles = { new FluentTheme(), new StudioPalette(), new StudioMetrics() },
            Content = text
        };
        window.Show();
        return ( window, text );
    }

    // #573, criterion 3: selection handles work in Design. The original opens no editor, whose platform handles a paragraph of the revision uses.
    // SingleView.Tests holds and drags them in the whole workspace.
    [ AvaloniaFact( DisplayName = "A finger selects a word of the original and its handles, which the mouse and the keyboard do without" ) ]
    public void SelectsOriginalByTouch()
    {
        var ( window, text ) = OpenTouchText();
        DoubleTap( window, Middle( text, window, "words" ) );
        Assert.Equal( "words", text.SelectedText );
        Assert.Equal( 2, Handles().Length );
        var end = Handles().MaxBy( handle => handle.Bounds.X )!;
        Slide( window,
            end.TranslatePoint( new( end.Bounds.Width / 2, end.Bounds.Height / 2 ), window )!.Value,
            Middle( text, window, "more" ) - Middle( text, window, "words" ) );
        Assert.StartsWith( "words, then", text.SelectedText, StringComparison.Ordinal );
        Tap( window, Middle( text, window, "Two" ) );
        Assert.True( text.SelectedText.Length == 0 && Handles() is [] );
        DoubleTap( window, Middle( text, window, "then" ) );
        Assert.Equal( 2, Handles().Length );
        window.KeyPress( Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null );
        Assert.True( text.SelectedText is "then" && Handles() is [] );
        window.Close();
        return;

        TouchSelectionHandle[] Handles() => [ .. window.GetVisualDescendants().OfType<TouchSelectionHandle>().Where( handle => handle.IsVisible ) ];
    }

    private static Point Middle( DesignTextBlock text, Window window, string word ) =>
        text.TranslatePoint( text.TextLayout.HitTestTextRange( text.Text!.IndexOf( word, StringComparison.Ordinal ), word.Length ).First().Center + new Point( text.Padding.Left, text.Padding.Top ),
            window )!.Value;
}
