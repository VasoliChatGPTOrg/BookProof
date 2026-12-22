using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private const double MinimumTextContrast = 4.5;
    private const double MinimumLargeTextContrast = 3;
    private const double MinimumGraphicContrast = 3;

    // Disabled controls are exempt from the text and graphic minimums, as in WCAG 1.4.3 and 1.4.11, but must stay visible.
    private const double MinimumDisabledContrast = 1.4;
    private const double LargeTextSize = 24;
    private const double LargeBoldTextSize = 18.66;
    private const int ReportedContrastFailures = 30;

    /// <summary>The contrast a theme must keep for normal text, large text, icons and focus, and disabled controls.</summary>
    private sealed record ContrastMinimums( double Text, double LargeText, double Graphic, double Disabled );

    private static readonly ContrastMinimums StandardContrast = new( MinimumTextContrast, MinimumLargeTextContrast, MinimumGraphicContrast, MinimumDisabledContrast );

    // High-contrast variants keep the enhanced WCAG 1.4.6 text ratio and raise icon, focus and disabled ink with it.
    private static readonly ContrastMinimums EnhancedContrast = new( 7, 4.5, 4.5, 3 );

    private void ContrastChecks()
    {
        Test( "Visible text keeps 4.5:1 and icons and focus 3:1 against their actual backgrounds in Light and Dark while disabled controls stay visible",
            () =>
        {
            var requested = Application.Current!.RequestedThemeVariant;
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                foreach ( var mode in new[] { "mode-edit", "mode-compare" } )
                {
                    Execute( studio, theme, mode );
                    studio.UpdateLayout();
                    var failures = ContrastFailures( studio ).Distinct().ToArray();
                    Check( failures.Length == 0, $"{theme} {mode}: {failures.Length} low-contrast elements: " + string.Join( "; ", failures.Take( ReportedContrastFailures ) ) );
                }

                Execute( studio, "mode-edit" );
                var tab = studio.DocumentTabs.GetVisualDescendants().OfType<TabItem>().First( item => item.IsEffectivelyVisible );
                tab.Focus( NavigationMethod.Tab );
                studio.UpdateLayout();
                var outline = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "FocusOutline" );
                Check( outline is { IsEffectivelyVisible: true, BorderBrush: ISolidColorBrush focus }
                       && Contrast( focus.Color, ActualBackground( tab ) ) >= MinimumGraphicContrast, $"{theme}: the keyboard focus outline is not visible enough" );
            }
            studio.CloseTestSession();
            Application.Current.RequestedThemeVariant = requested;
        } );

        Test( "Dialogs, floating tools, PDF 3-way, menus, tooltips and pointer and pressed states keep contrast in every theme, and differences and the caret stay readable",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ), "edit" );
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "contrast.pdf" ) );
            Execute( studio, "layout-pdf", "tool:float:find" );
            var floating = studio.ToolDock!.FloatingWindow( "find" )!;
            Window[] dialogs =
            [
                new DialogViewWindow( new ConfirmationDialog( "StudioUnsavedDialog", "studio-confirm-changes-dialog", ShellText.UnsavedProject, UiText.SaveTheCurrentProjectBeforeContinuingSaveIncludesAll,
                    ( ControlsText.Save, ConfirmationChoice.Save ), ( UiText.Discard, ConfirmationChoice.Discard ) ) ),
                new DialogViewWindow( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) ),
                new DialogViewWindow( new SourceTagDialog( true ) ),
                new DialogViewWindow( new RecoveryDialog( [ new( "", DateTimeOffset.Now, null, "revision.epub", 2, 1 ) ] ) ),
                new DialogViewWindow( new SearchPalette( studio.SearchCommandsFor ) )
            ];
            foreach ( var dialog in dialogs )
            {
                Track( dialog ).Show( studio );
            }

            var menu = studio.Ribbon.GetLogicalDescendants().OfType<MenuItem>().First( item => item.ItemCount > 0 );
            // This audits steady-state colors; headless rendering does not advance popup fades reliably.
            var tip = new ToolTip
            {
                Content = ShellText.SearchCommands,
                Transitions = null
            };
            var tipOwner = studio.GetVisualDescendants().OfType<Button>().First( button => button.IsEffectivelyVisible );
            ToolTip.SetTip( tipOwner, tip );
            var states = studio.Ribbon.GetVisualDescendants().OfType<Button>().Where( button => button.IsEffectivelyVisible ).ToArray();
            ( AppearancePreference Preference, PlatformColorValues? Platform, ContrastMinimums Minimums )[] themes =
            [
                ( AppearancePreference.Light, null, StandardContrast ),
                ( AppearancePreference.Dark, null, StandardContrast ),
                ( AppearancePreference.Light, HighContrastPlatform( PlatformThemeVariant.Light ), EnhancedContrast ),
                ( AppearancePreference.Dark, HighContrastPlatform( PlatformThemeVariant.Dark ), EnhancedContrast )
            ];
            var failures = new List<string>();
            foreach ( var ( preference, platform, minimums ) in themes )
            {
                StudioAppearance.Show( preference, platform );
                Dispatcher.UIThread.RunJobs();
                var theme = studio.ActualThemeVariant.Key;

                Surface( "PDF 3-way", studio );
                Surface( "floating find", floating );
                foreach ( var dialog in dialogs )
                {
                    Surface( dialog.GetType().Name, dialog );
                }

                menu.IsSubMenuOpen = true;
                Dispatcher.UIThread.RunJobs();
                foreach ( var item in menu.Items.OfType<MenuItem>() )
                {
                    Surface( "menu", item );
                }

                menu.IsSubMenuOpen = false;
                ToolTip.SetIsOpen( tipOwner, true );
                Dispatcher.UIThread.RunJobs();
                Surface( "tooltip", tip );
                ToolTip.SetIsOpen( tipOwner, false );
                foreach ( var state in new[] { ":pointerover", ":pressed" } )
                {
                    foreach ( var button in states )
                    {
                        ( ( IPseudoClasses ) button.Classes ).Set( state, true );
                    }

                    Surface( "ribbon " + state, studio.Ribbon );
                    foreach ( var button in states )
                    {
                        ( ( IPseudoClasses ) button.Classes ).Set( state, false );
                    }
                }

                failures.AddRange( TokenContrastFailures( studio, minimums ).Select( failure => $"{theme}: {failure}" ) );
                continue;

                void Surface( string name, Visual root )
                {
                    ( root as Layoutable )?.UpdateLayout();
                    failures.AddRange( ContrastFailures( root, minimums ).Distinct().Select( failure => $"{theme} {name}: {failure}" ) );
                }
            }

            foreach ( var dialog in dialogs )
            {
                dialog.Close();
            }

            floating.Close();
            StudioAppearance.Show( AppearancePreference.Light );
            studio.CloseTestSession();
            Check( failures.Count == 0, failures.Count + " low-contrast elements: " + string.Join( "; ", failures.Distinct().Take( ReportedContrastFailures ) ) );
        } );
    }

    /// <summary>
    /// Ink and background pairs that are drawn inside book views or the Code editor, where the element walk does not
    /// reach: Design difference runs, editor text, selection and search highlights, and the caret.
    /// </summary>
    private static IEnumerable<string> TokenContrastFailures( StyledElement host, ContrastMinimums minimums )
    {
        ( string Ink, string Background, double Minimum )[] pairs =
        [
            ( "Studio.Diff.DeleteText", "Studio.Diff.DeleteBackground", minimums.Text ),
            ( "Studio.Diff.InsertText", "Studio.Diff.InsertBackground", minimums.Text ),
            ( "Studio.Editor.Foreground", "Studio.Editor.Background", minimums.Text ),
            ( "Studio.Editor.SelectionInk", "Studio.Editor.Selection", minimums.Text ),
            ( "Studio.Editor.Foreground", "Studio.Editor.Search", minimums.Text ),
            ( "Studio.Editor.Caret", "Studio.Editor.Background", minimums.Graphic ),
            ( "Studio.Editor.Caret", "Studio.Editor.Selection", minimums.Graphic )
        ];
        foreach ( var ( ink, background, minimum ) in pairs )
        {
            var inkColor = ( ( ISolidColorBrush ) host.FindResource( host.ActualThemeVariant, ink )! ).Color;
            var backgroundColor = ( ( ISolidColorBrush ) host.FindResource( host.ActualThemeVariant, background )! ).Color;
            var ratio = Contrast( inkColor, backgroundColor );
            if ( ratio < minimum )
            {
                yield return $"{ink} on {background} = {ratio:0.00}";
            }
        }
    }

    /// <summary>Visible interface text, text runs and icons whose contrast with their actual background is below the minimum.</summary>
    private static IEnumerable<string> ContrastFailures( Visual root, ContrastMinimums? minimums = null )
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
    private static Color ActualBackground( Visual visual )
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
    private static double Contrast( Color first, Color second )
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
}
