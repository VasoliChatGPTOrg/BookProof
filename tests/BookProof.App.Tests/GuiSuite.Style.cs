using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.StyleEngine.Localization;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private const double MinimumTextContrast = 4.5;

    private const double MinimumLargeTextContrast = 3;

    private protected const double MinimumGraphicContrast = 3;

    // Disabled controls are exempt from the text and graphic minimums, as in WCAG 1.4.3 and 1.4.11, but must stay visible.
    private const double MinimumDisabledContrast = 1.4;

    private const double LargeTextSize = 24;

    private const double LargeBoldTextSize = 18.66;

    private protected const int ReportedContrastFailures = 30;

    /// <summary>The contrast a theme must keep for normal text, large text, icons and focus, and disabled controls.</summary>
    private protected sealed record ContrastMinimums( double Text, double LargeText, double Graphic, double Disabled );

    private protected static readonly ContrastMinimums StandardContrast = new( MinimumTextContrast, MinimumLargeTextContrast, MinimumGraphicContrast, MinimumDisabledContrast );

    // High-contrast variants keep the enhanced WCAG 1.4.6 text ratio and raise icon, focus and disabled ink with it.
    private protected static readonly ContrastMinimums EnhancedContrast = new( 7, 4.5, 4.5, 3 );

    /// <summary>Visible interface text, text runs and icons whose contrast with their actual background is below the minimum.</summary>
    private protected static IEnumerable<string> ContrastFailures( Visual root, ContrastMinimums? minimums = null )
    {
        minimums ??= StandardContrast;
        foreach ( var visual in root.GetVisualDescendants() )
        {
            if ( !visual.IsEffectivelyVisible || visual.Bounds.Width < 1 || visual.Bounds.Height < 1 || visual.GetVisualAncestors().Any( IsBookContent ) )
                continue;
            var enabled = visual is not InputElement input || input.IsEffectivelyEnabled;
            switch ( visual )
            {
                case TextBlock text:
                    foreach ( var failure in TextContrastFailures( text, enabled, minimums ) )
                    {
                        yield return failure;
                    }
                    break;
                case Path { Stroke: ISolidColorBrush stroke } icon when icon.Classes.Contains( "studio-icon" ) &&
                                                                        ContrastFailure( icon, stroke.Color, enabled ? minimums.Graphic : minimums.Disabled, "icon" ) is { } iconFailure:
                    yield return iconFailure;
                    break;
            }
        }
    }

    private static IEnumerable<string> TextContrastFailures( TextBlock text, bool enabled, ContrastMinimums minimums )
    {
        var content = text.Text ?? text.Inlines?.Text;
        if ( string.IsNullOrWhiteSpace( content ) )
        {
            yield break;
        }

        var large = text.FontSize >= LargeTextSize || text is { FontSize: >= LargeBoldTextSize, FontWeight: >= FontWeight.Bold };
        var minimum = !enabled ? minimums.Disabled : large ? minimums.LargeText : minimums.Text;
        if ( text.Foreground is ISolidColorBrush foreground && ContrastFailure( text, foreground.Color, minimum, content ) is { } failure )
        {
            yield return failure;
        }

        foreach ( var run in text.Inlines?.OfType<Run>() ?? [] )
        {
            if ( run.Foreground is ISolidColorBrush color && !string.IsNullOrWhiteSpace( run.Text ) && ContrastFailure( text, color.Color, minimum, run.Text ) is { } runFailure )
            {
                yield return runFailure;
            }
        }
    }

    /// <summary>Book pages and source editors show author content or are covered by the source palette checks.</summary>
    private static bool IsBookContent( Visual visual ) => visual is DocumentFlowPanel or TextEditor or Image;

    private static string? ContrastFailure( Visual visual, Color foreground, double minimum, string content )
    {
        var background = ActualBackground( visual );
        var opacity = new[] { visual }.Concat( visual.GetVisualAncestors() ).Aggregate( 1d, ( product, item ) => product * item.Opacity );
        if ( opacity <= 0 )
            return null;
        var shown = Blend( foreground, background, foreground.A / 255d * opacity );
        var ratio = Contrast( shown, background );
        if ( ratio >= minimum )
            return null;
        var name = string.IsNullOrEmpty( visual.Name ) ? visual.GetType().Name : visual.Name;
        var excerpt = content.Length > 24 ? content[ .. 24 ] + "…" : content;
        return $"{name} \"{excerpt}\" {shown} on {background} = {ratio:0.00}";
    }

    /// <summary>The opaque color behind a visual: its own and its ancestors' backgrounds composited up to the first opaque one.</summary>
    private protected static Color ActualBackground( Visual visual )
    {
        var layers = new List<Color>();
        foreach ( var element in new[] { visual }.Concat( visual.GetVisualAncestors() ) )
        {
            var brush = element switch
            {
                Border border => border.Background,
                Panel panel => panel.Background,
                ContentPresenter presenter => presenter.Background,
                TextBlock text => text.Background,
                TemplatedControl control => control.Background,
                _ => null
            };
            if ( brush is not ISolidColorBrush solid || solid.Color.A == 0 || solid.Opacity <= 0 )
                continue;
            var alpha = solid.Color.A / 255d * solid.Opacity;
            layers.Add( Color.FromArgb( ( byte ) Math.Round( alpha * 255 ), solid.Color.R, solid.Color.G, solid.Color.B ) );
            if ( alpha >= 1 )
                break;
        }

        var result = Colors.White;
        for ( var index = layers.Count - 1; index >= 0; index -- )
        {
            result = Blend( layers[ index ], result, layers[ index ].A / 255d );
        }

        return result;
    }

    private static Color Blend( Color top, Color bottom, double alpha )
    {
        return Color.FromRgb( Channel( top.R, bottom.R ), Channel( top.G, bottom.G ), Channel( top.B, bottom.B ) );
        byte Channel( byte upper, byte lower ) => ( byte ) Math.Round( upper * alpha + lower * ( 1 - alpha ) );
    }

    /// <summary>The WCAG 2 contrast ratio of two opaque colors.</summary>
    private protected static double Contrast( Color first, Color second )
    {
        var a = Luminance( first );
        var b = Luminance( second );
        return ( Math.Max( a, b ) + .05 ) / ( Math.Min( a, b ) + .05 );

        static double Linear( byte value )
        {
            var channel = value / 255d;
            return channel <= .04045 ? channel / 12.92 : Math.Pow( ( channel + .055 ) / 1.055, 2.4 );
        }

        static double Luminance( Color color ) => .2126 * Linear( color.R ) + .7152 * Linear( color.G ) + .0722 * Linear( color.B );
    }

    private protected static XElement WordSpan( string source, string word ) => XDocument.Parse( source ).Descendants()
        .Single( element => element.Name.LocalName == HtmlTags.Span && element.Value == word );

    /// <summary>Runs the panel's own ribbon command and checks that it shows and selects the panel with <paramref name="content"/>.</summary>
    private protected static void ShowPanelByCommand( StudioWindow studio, string pane, Control content )
    {
        Execute( studio, "panel-" + pane );
        studio.UpdateLayout();
        var dock = studio.ToolDock!;
        Assert.True( !dock.IsHidden( pane ) && dock.IsSelected( pane ) && dock.ContentFor( pane ).GetLogicalDescendants().Contains( content ),
            $"The {pane} panel command did not show the panel with its content" );
    }

    /// <summary>Opens the Revision's book.xhtml and replaces <paramref name="find"/> in its draft, leaving the draft pending.</summary>
    private protected static SourceBuffer ReviseDraft( StudioWindow studio, string find, string replacement )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( find, replacement ) );
        return buffer;
    }
}
