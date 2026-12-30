using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Vipl.BookProof.Ribbon.Rendering;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    /// <summary>Ribbon widths that exercise the collapsed, default and fully expanded group layouts.</summary>
    private protected static readonly ( string Name, double Width )[] CaptureWidths = [ ( "narrow", 1040 ), ( "normal", 1440 ), ( "wide", 1920 ) ];

    private protected static void CapturePanelAtWidths( GuiCaptureReport report, StudioWindow studio, string name, Action prepare )
    {
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths )
            {
                ResizeStudio( studio, width );
                Dispatcher.UIThread.RunJobs();
                prepare();
                report.Add( studio, name + "-" + theme + "-" + size, "panel", theme );
            }
        }
    }

    /// <summary>The window with a docked pane in every theme (#599, #467).</summary>
    private protected static void CapturePane( GuiCaptureReport report, StudioWindow studio, string name )
    {
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            studio.UpdateLayout();
            report.Add( studio, name + "-" + theme, "panel", theme );
        }
    }

    /// <summary>Checks that there are labels and that each shows its whole text, wrapped where it is wider than the panel.</summary>
    private protected static void CheckNotCutOff( IReadOnlyCollection<TextBlock> labels, string message )
    {
        // #689: the drawn text counts. The space at which a label wraps is not drawn and may stand past the edge, as in a German print field.
        var cut = labels.Where( label => label.TextLayout.Width > label.Bounds.Width + 0.5 ).Select( label => label.Text ).ToList();
        Assert.True( labels.Count > 0 && cut.Count == 0, message + ": " + string.Join( " | ", cut ) );
    }

    // Issue #446 (the preview beside the revision, laid out in the background), from 5d4d26fc (#442, actual native screenshots):
    // the Print workspace captures waited only for pending UI jobs, so most showed "Preparing the print preview…" and one
    // flipped with timing. A capture now waits for the print the preview asked for and for the images its layout requested.
    /// <summary>
    /// In the Print workspace, waits until the preview shows its print and every page image its current layout asked for,
    /// bounded by <see cref="UiWaitTimeout"/>; elsewhere it does nothing.
    /// </summary>
    private protected static void SettlePrintPreview( StudioWindow studio )
    {
        if ( studio.State.ActiveWorkspace != WorkspaceKind.Print )
            return;

        var preview = studio.PrintPreview;
        Pump( studio.WhenIdleAsync() );
        // The thumbnails and units of the shown print ask for their images once they are laid out.
        studio.UpdateLayout();
        Pump( preview.ImagesTask );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Assert.True( preview.Artifacts is not null && preview.Message is null, "The print preview did not show its print before the capture: " + preview.Message );
    }

    private protected static void CaptureAndCancel( GuiCaptureReport report, Window dialog, Task command, string name, string theme )
    {
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        report.Add( dialog, name, "popup-or-dialog", theme );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
    }

    private protected static IEnumerable<( string Name, AppearancePreference Preference )> ShowEachCaptureTheme( StudioWindow studio )
    {
        foreach ( var ( command, preference ) in StudioThemes.Choices.Where( choice => choice.Preference != AppearancePreference.System ) )
        {
            Execute( studio, command );
            yield return ( preference.ToString().ToLowerInvariant(), preference );
        }
    }

    /// <summary>The demo book's chapter in the continuous Design view of the Edit workspace.</summary>
    private protected StudioWindow OpenDemoDesign()
    {
        var studio = StartupDemo();
        Execute( studio, "mode-edit" );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design", "continuous" );
        return studio;
    }

    /// <summary>
    /// Resizes the workspace and shows each visible ribbon tab in turn, laid out before it is yielded. Visibility is read as the
    /// walk proceeds because the adaptive tab strip settles over more than one layout pass.
    /// </summary>
    private protected static IEnumerable<StudioRibbonTab> ShowEachRibbonTab( StudioWindow studio, double width )
    {
        ResizeStudio( studio, width );
        foreach ( var kind in studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() )
        {
            SelectRibbonPage( studio, kind );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            yield return kind;
        }
    }

    /// <summary>Every group of every visible ribbon tab at a window width, with the tab it belongs to shown.</summary>
    private protected static IEnumerable<( StudioRibbonTab Tab, RibbonGroup Group )> RibbonGroupsAt( StudioWindow studio, double width ) =>
        ShowEachRibbonTab( studio, width )
            .SelectMany( _ => ( ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content! ).Children.OfType<RibbonGroup>(),
                ( tab, group ) => ( tab, group ) );

    /// <summary>The ribbon tabs the header shows, in its order.</summary>
    private protected static StudioRibbonTab[] ShownRibbonTabs( StudioWindow studio ) =>
        [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() ];

    /// <summary>
    /// Shared by the print ribbon (#442) and Reading ribbon (#441) tests: at one window width, adds to <paramref name="faults"/> each
    /// group of <paramref name="tabs"/> that runs past the ribbon, each chosen control without an accessible name (or tooltip, when
    /// required) and each glyph that two icon commands of a group share, and returns the chosen controls it saw.
    /// </summary>
    private protected static IEnumerable<Control> RibbonGroupFaultsAt( StudioWindow studio, double width, Func<StudioRibbonTab, bool> tabs, Func<Control, bool> chosen, bool tooltips,
        List<string> faults )
    {
        foreach ( var ( tab, group ) in RibbonGroupsAt( studio, width ).Where( entry => tabs( entry.Tab ) ) )
        {
            var where = $"{tab}/{AutomationProperties.GetName( group )} at {width}";
            var strip = ( RibbonStrip ) group.Parent!;
            if ( group.IsVisible && group.Bounds.Right > strip.Bounds.Width + 0.5 )
            {
                faults.Add( where + " runs past the ribbon" );
            }

            var controls = group.GetLogicalDescendants().OfType<Control>().Where( chosen ).ToArray();
            faults.AddRange( controls.Where( control => string.IsNullOrWhiteSpace( AutomationProperties.GetName( control ) ) || tooltips && ToolTip.GetTip( control ) is null )
                .Select( control => where + ": " + ( control.Tag ?? control.Name ) + " has no accessible name or tooltip" ) );
            faults.AddRange( SharedGlyphs( controls.OfType<Button>().Where( button => button.Classes.Contains( "studio-icon-command" ) ) ).Select( same => where + ": one glyph for " + same ) );
            foreach ( var control in controls )
            {
                yield return control;
            }
        }
    }

    /// <summary>The differently named buttons among <paramref name="buttons"/> that draw the same glyph, one entry per glyph.</summary>
    private protected static IEnumerable<string> SharedGlyphs( IEnumerable<Button> buttons ) => buttons
        .Select( button => ( Name: AutomationProperties.GetName( button ),
            Glyphs: string.Join( "|", button.GetVisualDescendants().OfType<Path>().Select( path => RuntimeHelpers.GetHashCode( path.Data ) ) ) ) )
        .Where( entry => entry.Glyphs.Length > 0 )
        .GroupBy( entry => entry.Glyphs )
        .Where( same => same.Select( entry => entry.Name ).Distinct().Count() > 1 )
        .Select( same => string.Join( " = ", same.Select( entry => entry.Name ).Distinct() ) );
}
