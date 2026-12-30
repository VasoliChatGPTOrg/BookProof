using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;
using Xunit;
using static Vipl.BookProof.View.TestFixtures.FingerGestures;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #573, criterion 3: selection handles work in Code, whose editor control only moves its caret for a finger. SingleView.Tests holds, drags and
    // scrolls in the whole workspace.
    [ Fact( DisplayName = "A finger selects words and tags of the source and moves its caret by a handle" ) ]
    public async Task SelectsSourceByTouch() => await WithCodeAsync( "<p>first word</p>\n<p>last</p>",
        ( window, editor, _ ) =>
    {
        DoubleTap( window, At( "word", 2 ) );
        Assert.True( editor.SelectedText is "word" && Handles().Length == 2 );
        DoubleTap( window, At( "last", 0 ) );
        Assert.Equal( "last", editor.SelectedText );
        Tap( window, At( "first", 0 ) );
        Assert.True( editor is { SelectionLength: 0, CaretOffset: 3 } );
        var handle = Assert.Single( Handles() );
        Slide( window,
            handle.TranslatePoint( new( handle.Bounds.Width / 2, handle.Bounds.Height / 2 ), window )!.Value,
            At( "word", 4 ) - At( "first", 0 ) );
        Assert.Equal( "<p>first word".Length, editor.CaretOffset );
        return;

        Point At( string word, int offset )
        {
            var text = editor.TextArea.TextView;
            var place = editor.Document.GetLocation( editor.Text.IndexOf( word, StringComparison.Ordinal ) + offset );
            return text.TranslatePoint( text.GetVisualPosition( new( place ), VisualYPosition.LineMiddle ) - text.ScrollOffset, window )!.Value;
        }

        TouchSelectionHandle[] Handles() => [ .. window.GetVisualDescendants().OfType<TouchSelectionHandle>().Where( shown => shown.IsVisible ) ];
    } );

    // #573, criterion 3: the caret stays above the on-screen keyboard, also when a viewport around the editor stacks the files of a book.
    [ Fact( DisplayName = "Asking for the caret scrolls the editor and the viewport around it" ) ]
    public async Task ScrollsToCaret()
    {
        await RunViewAsync( () =>
        {
            TextEditor editor = new()
            {
                Text = string.Concat( Enumerable.Repeat( "<p>line</p>\n", 100 ) ),
                Height = 400
            };
            ScrollViewer viewport = new()
            {
                Content = editor
            };
            Window window = new()
            {
                Content = viewport,
                Height = 200
            };
            window.Show();
            editor.CaretOffset = editor.Document.TextLength;
            CodeSurface.ShowCaret( editor.TextArea );
            window.UpdateLayout();
            var text = editor.TextArea.TextView;
            var caret = text.GetVisualPosition( editor.TextArea.Caret.Position, VisualYPosition.LineBottom ) - text.ScrollOffset;
            var end = Math.Round( text.TranslatePoint( caret, viewport )!.Value.Y, 3 );
            Assert.True( editor.VerticalOffset > 0 && viewport.Offset.Y > 0 && end > 0 && end <= viewport.Bounds.Height, "The caret line ends at " + end + " of " + viewport.Bounds.Height );
            window.Close();
        },
            EditorThemes );
    }

    /// <summary>Shows a Code view named "Code" with this draft, as the program styles it.</summary>
    private static async Task WithCodeAsync( string draft, Action<Window, TextEditor, SourceBuffer> verify )
    {
        var session = await CodeSession();
        await RunViewAsync( () =>
        {
            var buffer = session.Open( BookSide.Revision, Path );
            buffer.Update( draft );
            Window window = new()
            {
                Content = SecondaryCodeView.Create( session, buffer, "Code", () => false, ( _, _ ) =>
                {
                }, _ =>
                {
                } )
            };
            window.Show();
            verify( window, ( TextEditor ) window.Content, buffer );
            window.Close();
        },
            EditorThemes );
    }

    [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = "The theme of the editor control has no class, only an address. The tests are not trimmed." ) ]
    private static IStyle[] EditorThemes()
    {
        StyleInclude editor = new( ( Uri? ) null )
        {
            Source = new( "avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml" )
        };
        return [ new FluentTheme(), editor.Loaded, new StudioPalette(), new StudioMetrics() ];
    }
}
