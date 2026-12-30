using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>Widths of a narrow column, so that every text below wraps at each of its spaces for some of them.</summary>
    private static readonly double[] NarrowColumns = [ .. Enumerable.Range( 3, 12 ).Select( step => step * 10.0 ) ];

    /// <summary>Every fourth of these columns is also drawn with its whole text selected.</summary>
    private const double DrawnColumns = 40;

    // #521 ("Verify Unicode, bidirectional runs, wrapping, font fallback"), found on 30 December while the Arabic interface was rendered:
    // Avalonia 12.2 throws for a range that reaches into the spaces at which a line wraps when the text runs against its paragraph, and a
    // selection asks for such a range in every frame. The error left the drawing of the window, which ends the program and loses its text.
    [ AvaloniaTheory( DisplayName = "Text of both directions can be selected and drawn at any width" ) ]
    [ InlineData( "2adfabb  cca", FlowDirection.RightToLeft ) ]
    [ InlineData( "Kritik der reinen Vernunft, 1790  (zweite Auflage)", FlowDirection.RightToLeft ) ]
    [ InlineData( "שלום  עולם, זה  ספר", FlowDirection.LeftToRight ) ]
    [ InlineData( "قرأ \u2068beautiful\u2069  (\u20682\u2069) في  الكتاب", FlowDirection.LeftToRight ) ]
    public void MixedDirectionsCanBeSelected( string text, FlowDirection direction )
    {
        foreach ( var width in NarrowColumns )
        {
            TextLayout layout = new( text, new Typeface( "fonts:Inter#Inter" ), 14, Brushes.Black, textWrapping: TextWrapping.Wrap, flowDirection: direction, maxWidth: width );
            for ( var start = 0; start < text.Length; start ++ )
            {
                for ( var end = start + 1; end <= text.Length; end ++ )
                {
                    Assert.True( layout.HitTestTextRange( start, end - start ).Any(), $"{width}: {start}..{end}" );
                }
            }

            if ( width % DrawnColumns > 0 )
                continue;
            DrawSelected( new TextBox
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                Padding = default,
                BorderThickness = default,
                MinWidth = 0
            }, field => field.SelectAll() );
            DrawSelected( new DesignTextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap
            }, paragraph => paragraph.SelectAll() );
            continue;

            void DrawSelected<TText>( TText control, Action<TText> select )
                where TText : Control
            {
                control.FlowDirection = direction;
                control.Width = width;
                Window window = new()
                {
                    Content = new StackPanel
                    {
                        Children = { control }
                    },
                    Width = 300,
                    Height = 400
                };
                window.Show();
                control.Focus();
                select( control );
                Dispatcher.UIThread.RunJobs();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull( frame );
                window.Close();
            }
        }
    }
}
