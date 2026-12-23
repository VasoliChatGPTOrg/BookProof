using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.UI.Tests;

// Issue #440 ("anchored popup keyboard/touch"): a module can show a view beside a place of the text without taking the window from the reader. The
// dictionary is the first one. The approved V17 picture closes it with Escape and with a press on the text, which keeps its own meaning.
public sealed class AnchoredViewTests
{
    private const double WindowWidth = 600;
    private const double WindowHeight = 400;
    private const double LineHeight = 40;

    /// <summary>The free space beside a view, as the theme has it.</summary>
    private const double Gap = 8;

    /// <summary>A view with one field, as tall as asked for when it has the room.</summary>
    private sealed class Note : DialogView
    {
        internal Note( string text, bool takesFocus = false, double height = 120 )
        {
            Field = new()
            {
                Text = text
            };
            Content = new Border
            {
                Child = Field,
                Height = height
            };
            ( Width, MaxHeight ) = ( 200, height );
            Opened += ( _, _ ) =>
            {
                if ( takesFocus )
                {
                    Field.Focus();
                }
            };
        }

        internal TextBox Field { get; }

        internal bool Closed => IsClosed;

        internal void Fail() => Events.Start( () => Task.FromException( new InvalidOperationException( "failed" ) ) );
    }

    /// <summary>
    /// A window with twenty lines that scroll below a field. Every line is a button that counts its presses. A small screen shows them scaled down, as the
    /// single view does with a workspace.
    /// </summary>
    private sealed class Reader : IDisposable
    {
        private readonly Window _window;

        internal Reader( double scale = 1 )
        {
            var styles = Application.Current!.Styles;
            styles.Add( new FluentTheme() );
            styles.Add( new StudioMetrics() );
            StackPanel lines = new();
            for ( var number = 0; number < 20; number ++ )
            {
                Button line = new()
                {
                    Content = "Line " + number,
                    Height = LineHeight,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
                };
                line.Click += ( _, _ ) => Presses ++;
                Lines.Add( line );
                lines.Children.Add( line );
            }
            Scroll.Content = lines;
            DockPanel.SetDock( Field, Dock.Top );
            DockPanel workspace = new()
            {
                Children = { Field, Scroll }
            };
            _window = new()
            {
                Content = new LayoutTransformControl
                {
                    Child = workspace,
                    LayoutTransform = new ScaleTransform( scale, scale )
                },
                Width = WindowWidth,
                Height = WindowHeight
            };
            _window.KeyDown += ( _, args ) => Keys += args.Key is Key.Escape ? 1 : 0;
            Beside = new( scale < 1 ? workspace : _window, error => Failures.Add( error.Message ) );
            _window.Show();
            _window.UpdateLayout();
        }

        internal AnchoredView Beside { get; }
        internal TextBox Field { get; } = new();
        internal ScrollViewer Scroll { get; } = new();
        internal List<Button> Lines { get; } = [];
        internal List<string> Failures { get; } = [];
        internal int Presses { get; private set; }

        /// <summary>The Escape keys that reached the window.</summary>
        internal int Keys { get; private set; }

        internal Note Show( Note note, int line, Func<bool>? current = null, double at = 20 )
        {
            Beside.Show( note, Lines[ line ], new( at, 10, 50, 20 ), current ?? ( () => true ) );
            Settle();
            return note;
        }

        /// <summary>Where the window has a word of a line and the frame of the view beside it.</summary>
        internal ( Rect Word, Rect Frame ) Show( Note note, int line, double at )
        {
            Show( note, line, null, at );
            return ( Place( Lines[ line ], new( at, 10, 50, 20 ) ), Place( note.FindAncestorOfType<FlyoutPresenter>()! ) );
        }

        /// <summary>The layer of the window moves a popup to its place with the next frame.</summary>
        private void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            _window.UpdateLayout();
        }

        /// <summary>Where a control stands in the window.</summary>
        internal Rect Place( Control control ) => Place( control, new( control.Bounds.Size ) );

        private Rect Place( Control control, Rect area ) => area.TransformToAABB( control.TransformToVisual( _window ) ?? throw new InvalidOperationException( "Not in the window" ) );

        internal void Press( Control control )
        {
            var point = Place( control ).Center;
            _window.MouseDown( point, MouseButton.Left );
            _window.MouseUp( point, MouseButton.Left );
        }

        internal void Escape() => _window.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );

        internal void Resize( double height, double width = WindowWidth )
        {
            ( _window.Width, _window.Height ) = ( width, height );
            Settle();
        }

        public void Dispose() => _window.Close();
    }

    [ AvaloniaFact( DisplayName = "A view stands under its place, or above it where only that side has the room, inside the window" ) ]
    public void Placement()
    {
        using Reader reader = new();
        var note = reader.Show( new( "under" ), 1 );
        var area = reader.Place( reader.Lines[ 1 ] ).Position + new Point( 20, 10 );
        Assert.True( reader.Place( note ).Top >= area.Y + 20 && reader.Place( note ).Left >= area.X, "Not under its place: " + reader.Place( note ) );

        note = reader.Show( new( "above" ), 7 );
        Assert.True( reader.Place( note ).Bottom <= reader.Place( reader.Lines[ 7 ] ).Top + 10, "Not above its place: " + reader.Place( note ) );

        // An on-screen keyboard takes part of the window. The view moves to the other side of its place and keeps to the room that is left.
        note = reader.Show( new( "keyboard" ), 4 );
        Assert.True( reader.Place( note ).Top > reader.Place( reader.Lines[ 4 ] ).Top, "Not under its place: " + reader.Place( note ) );
        reader.Resize( 260 );
        Assert.True( reader.Place( note ).Bottom <= reader.Place( reader.Lines[ 4 ] ).Top + 10 && reader.Place( note ).Top >= 0, "Not beside the keyboard: " + reader.Place( note ) );
    }

    // The approved V17 picture keeps the popup 8 pixels from every edge of the window.
    [ AvaloniaTheory( DisplayName = "A view keeps its distance from the edges of the window" ) ]
    [ InlineData( 540, WindowWidth - Gap ) ]
    [ InlineData( 0, null ) ]
    public void Edges( double at, double? right )
    {
        using Reader reader = new();
        var ( word, frame ) = reader.Show( new( "edge" ), 3, at );
        Assert.True( right is null ? Math.Abs( frame.Left - Gap ) < 1 : Math.Abs( frame.Right - right.Value ) < 1, $"{frame} at {word}" );
        Assert.Equal( word.Bottom + Gap, frame.Top, 1.0 );
    }

    // A phone on its side, or with its keyboard open, has little room under and above a word. #573, criterion 3: the keyboard covers nothing in use.
    [ AvaloniaTheory( DisplayName = "In a low window a view stands beside its place, on the side with more room, and uses the height of the window" ) ]
    [ InlineData( 20, true ) ]
    [ InlineData( 500, false ) ]
    public void LowWindow( double at, bool after )
    {
        using Reader reader = new();
        reader.Resize( 260 );
        var ( word, frame ) = reader.Show( new( "low", height: 1000 ), 2, at );
        Assert.Equal( after ? word.Right + Gap : word.Left - Gap, after ? frame.Left : frame.Right, 1.0 );
        Assert.True( Math.Abs( frame.Top - Gap ) < 1 && Math.Abs( frame.Bottom - 260 + Gap ) < 1, $"{frame} in a window of 260" );
    }

    // #573, criterion 2: a phone shows the workspace scaled down. A popup is not, so its text stays readable and its buttons keep their size for a finger.
    [ AvaloniaFact( DisplayName = "A view keeps its size and its place beside a workspace that is scaled down" ) ]
    public void ScaledWorkspace()
    {
        using Reader reader = new( 0.5 );
        var ( word, frame ) = reader.Show( new( "scaled" ), 8, 400 );
        Assert.True( word is { Width: 25, Height: 10 }, "The workspace is not scaled: " + word );
        Assert.Equal( word.Bottom + Gap, frame.Top, 1.0 );
        Assert.Equal( word.Left, frame.Left, 1.0 );
        Assert.Equal( 200, reader.Place( reader.Beside.View! ).Width, 1.0 );

        // The room is measured in the window as well, so a place near its bottom has the view above.
        ( word, frame ) = reader.Show( new( "bottom" ), 16, 400 );
        Assert.Equal( word.Top - Gap, frame.Bottom, 1.0 );
    }

    [ AvaloniaFact( DisplayName = "Escape closes only the view, and a press beside it closes it and keeps its own meaning" ) ]
    public void Dismissal()
    {
        using Reader reader = new();
        var note = reader.Show( new( "first" ), 1 );
        reader.Escape();
        Assert.True( note.Closed && reader.Beside.View is null && reader.Keys == 0, "Escape did not close only the view" );
        reader.Escape();
        Assert.Equal( 1, reader.Keys );

        note = reader.Show( new( "second" ), 1 );
        reader.Press( note.Field );
        Assert.Same( note, reader.Beside.View );
        reader.Press( reader.Lines[ 8 ] );
        Assert.True( note.Closed && reader.Beside.View is null && reader.Presses == 1, "The press did not reach the line beneath once: " + reader.Presses );
    }

    [ AvaloniaFact( DisplayName = "A view goes when its place scrolls away, breaks its lines elsewhere or changes its meaning, and another view takes its place" ) ]
    public void Changes()
    {
        using Reader reader = new();
        var current = true;
        var note = reader.Show( new( "first" ), 1, () => current );
        reader.Beside.Refresh();
        Assert.False( note.Closed );
        current = false;
        reader.Beside.Refresh();
        Assert.True( note.Closed );
        reader.Beside.Refresh();

        note = reader.Show( new( "second" ), 1 );
        var next = reader.Show( new( "third" ), 2 );
        Assert.True( note.Closed && !next.Closed && reader.Beside.View == next );
        reader.Scroll.Offset = new( 0, LineHeight );
        reader.Scroll.UpdateLayout();
        Assert.True( next.Closed && reader.Beside.View is null );

        // A phone that is turned gives the text another width.
        note = reader.Show( new( "turned" ), 3 );
        reader.Resize( WindowHeight, WindowWidth / 2 );
        Assert.True( note.Closed );
    }

    [ AvaloniaFact( DisplayName = "The focus a view took returns to the control it came from, or to the text of its place" ) ]
    public void Focus()
    {
        using Reader reader = new();
        reader.Field.Focus();
        var note = reader.Show( new( "stays" ), 1 );
        Assert.True( reader.Field.IsFocused );
        reader.Beside.Close();
        Assert.True( note.Closed && reader.Field.IsFocused );

        note = reader.Show( new( "takes", true ), 1 );
        Assert.True( note.Field.IsFocused );
        reader.Escape();
        Assert.True( note.Closed && reader.Field.IsFocused );

        // A field that closes when it loses the focus, such as the one of a paragraph in Design, cannot take it back.
        reader.Field.LostFocus += ( _, _ ) => reader.Field.IsVisible = false;
        reader.Show( new( "replaces", true ), 1 ).Close();
        Assert.True( reader.Lines[ 1 ].IsFocused );
    }

    [ AvaloniaFact( DisplayName = "Work a view starts reports its failure to the window" ) ]
    public void Failure()
    {
        using Reader reader = new();
        reader.Show( new( "fails" ), 1 ).Fail();
        Assert.Equal( [ "failed" ], reader.Failures );
    }
}
