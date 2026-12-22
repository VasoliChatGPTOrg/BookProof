using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;
using Xunit;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // #573, criterion 3: selection handles work in Design. The original opens no editor, whose platform handles a paragraph of the revision uses.
    // SingleView.Tests holds and drags them in the whole workspace.
    [ AvaloniaFact( DisplayName = "A finger selects a word of the original and its handles, which the mouse and the keyboard do without" ) ]
    public void SelectsOriginalByTouch()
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
        DoubleTap( window, Middle( "words" ) );
        Assert.Equal( "words", text.SelectedText );
        Assert.Equal( 2, Handles().Length );
        var end = Handles().MaxBy( handle => handle.Bounds.X )!;
        Slide( window, end.TranslatePoint( new( end.Bounds.Width / 2, end.Bounds.Height / 2 ), window )!.Value, Middle( "more" ) - Middle( "words" ) );
        Assert.StartsWith( "words, then", text.SelectedText, StringComparison.Ordinal );
        Tap( window, Middle( "Two" ) );
        Assert.True( text.SelectedText.Length == 0 && Handles() is [] );
        DoubleTap( window, Middle( "then" ) );
        Assert.Equal( 2, Handles().Length );
        window.KeyPress( Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null );
        Assert.True( text.SelectedText is "then" && Handles() is [] );
        window.Close();
        return;

        Point Middle( string word ) =>
            text.TranslatePoint( text.TextLayout.HitTestTextRange( text.Text!.IndexOf( word, StringComparison.Ordinal ), word.Length ).First().Center + new Point( text.Padding.Left, text.Padding.Top ),
                window )!.Value;

        TouchSelectionHandle[] Handles() => [ .. window.GetVisualDescendants().OfType<TouchSelectionHandle>().Where( handle => handle.IsVisible ) ];
    }
}
