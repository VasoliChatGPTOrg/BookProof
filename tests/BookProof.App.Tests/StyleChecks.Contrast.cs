using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    [ AvaloniaFact( DisplayName = "Visible text keeps 4.5:1 and icons and focus 3:1 against their actual backgrounds in Light and Dark while disabled controls stay visible" ) ]
    public void VisibleTextKeepsRequiredContrast()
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
                Assert.True( failures.Length == 0, $"{theme} {mode}: {failures.Length} low-contrast elements: " + string.Join( "; ", failures.Take( ReportedContrastFailures ) ) );
            }

            Execute( studio, "mode-edit" );
            var tab = studio.DocumentTabs.GetVisualDescendants().OfType<TabItem>().First( item => item.IsEffectivelyVisible );
            tab.Focus( NavigationMethod.Tab );
            studio.UpdateLayout();
            var outline = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "FocusOutline" );
            Assert.True( outline is { IsEffectivelyVisible: true, BorderBrush: ISolidColorBrush focus }
                   && Contrast( focus.Color, ActualBackground( tab ) ) >= MinimumGraphicContrast, $"{theme}: the keyboard focus outline is not visible enough" );
        }
        studio.CloseTestSession();
        Application.Current.RequestedThemeVariant = requested;
    }

    [ AvaloniaFact( DisplayName = "Dialogs, floating tools, PDF 3-way, menus, tooltips and pointer and pressed states keep contrast in every theme, and differences and the caret stay readable" ) ]
    public void DialogsAndFloatingToolsKeepContrast()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ), "edit" );
        LoadSampleScan( studio, "contrast.pdf" );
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
        Assert.True( failures.Count == 0, failures.Count + " low-contrast elements: " + string.Join( "; ", failures.Distinct().Take( ReportedContrastFailures ) ) );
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
}
