using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.App;
using Vipl.BookProof.App.Tests;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.UI.Controls;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>Opens every folded group of the ribbon pages that the workspaces offer without a second book, and looks for what a finger cannot use there.</summary>
    internal void FoldedGroups( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        var faults = new List<string>();
        var opened = 0;
        var pages = new HashSet<StudioRibbonTab>();
        foreach ( var page in WorkspacePages( view, studio ).Select( shown => shown.Page ).Where( page => pages.Add( ( StudioRibbonTab ) page.Tag! ) ) )
        {
            var strip = ( RibbonStrip ) page.Content!;
            var triggers = strip.GetVisualDescendants().OfType<Button>().Where( button => button.IsEffectivelyVisible && button.Classes.Contains( StudioClasses.RibbonGroupTrigger ) );
            faults.AddRange( triggers
                .SelectMany( trigger => trigger.GetVisualDescendants().OfType<TextBlock>() )
                .Where( BreaksWord )
                .Select( caption => $"{page.Tag}: breaks a word of {caption.Text}" ) );
            foreach ( var group in strip.Groups.Where( group => group.Size == RibbonGroupSize.Collapsed || strip.OverflowGroups.Contains( group ) ) )
            {
                group.OpenAt( strip.OverflowGroups.Contains( group ) ? strip.OverflowButton! : group );
                Settle( view );
                opened ++;
                faults.AddRange( GroupFaults( view, studio, group ).Select( fault => $"{page.Tag}: {group.Label} {fault}" ) );
                view.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
                Settle( view );
            }
        }

        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( "; ", faults ) );
        // An edition can leave out workspaces and their pages (#646). Of those that it has, only Compare needs a second book.
        var missed = studio.Ribbon.Items.OfType<TabItem>().Select( page => page.Tag ).OfType<StudioRibbonTab>().Where( tab => tab != StudioRibbonTab.Compare && !pages.Contains( tab ) );
        Assert.Empty( missed );
        Assert.True( opened > pages.Count, $"Only {opened} groups of {pages.Count} pages were opened" );
    } );
    }

    /// <summary>Whether a caption goes on in its next line without a space before it.</summary>
    private static bool BreaksWord( TextBlock caption ) => caption.TextLayout.TextLines.SkipLast( 1 ).Any( line => caption.Text![ line.FirstTextSourceIndex + line.Length - 1 ] != ' ' );

    /// <summary>Shows, one after the other, the ribbon pages that each workspace offers without a second book.</summary>
    private static IEnumerable<( WorkspaceKind Workspace, TabItem Page )> WorkspacePages( Avalonia.Controls.Window view, StudioWindow studio )
    {
        foreach ( var workspace in Enum.GetValues<WorkspaceKind>().Where( kind => kind != WorkspaceKind.Compare ) )
        {
            Wait( () => studio.ExecuteAsync( "workspace-" + workspace.ToString().ToLowerInvariant() ) );
            foreach ( var page in studio.Ribbon.Items.OfType<TabItem>().Where( page => page.Tag is StudioRibbonTab ).ToArray() )
            {
                studio.Ribbon.SelectedItem = page;
                Settle( view );
                // The header hides a tab that the workspace does not offer.
                if ( page.IsVisible )
                {
                    yield return ( workspace, page );
                }
            }
        }
    }

    private static IEnumerable<string> GroupFaults( Avalonia.Controls.Window view, StudioWindow studio, RibbonGroup group )
    {
        if ( FoldedGroupPopup.Of( view, group ) is not { } popup )
        {
            yield return "does not open";
            yield break;
        }

        foreach ( var fault in CommandFaults( view, studio, popup ) )
        {
            yield return fault;
        }
        foreach ( var expand in FoldedGroupPopup.Commands( popup ).Where( command => command is { Tag: Flyout, IsEffectivelyEnabled: true } ).ToArray() )
        {
            var gallery = ( Flyout ) expand.Tag!;
            expand.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Settle( view );
            foreach ( var fault in CommandFaults( view, studio, ( ( Control ) gallery.Content! ).FindAncestorOfType<FlyoutPresenter>()! ) )
            {
                yield return "expanded " + fault;
            }
            gallery.Hide();
            Settle( view );
        }
    }

    private static IEnumerable<string> CommandFaults( Avalonia.Controls.Window view, StudioWindow studio, FlyoutPresenter popup )
    {
        var target = StudioLayout.Number( "Target.Minimum", studio );
        foreach ( var control in FoldedGroupPopup.Commands( popup ) )
        {
            control.BringIntoView();
            Settle( view );
            var name = control.Tag ?? AutomationProperties.GetName( control );
            if ( control.TransformToVisual( view ) is not { } place || !new Rect( view.ClientSize ).Inflate( TargetTolerance ).Contains( new Rect( control.Bounds.Size ).TransformToAABB( place ) ) )
            {
                yield return $"cannot bring {name} into view";
            }
            if ( control is not Slider && !control.Classes.Contains( StudioClasses.GalleryPage ) && ( control.Bounds.Width < target - TargetTolerance || control.Bounds.Height < target - TargetTolerance ) )
            {
                yield return $"shows {name} in {control.Bounds.Size}";
            }
            foreach ( var text in control.GetVisualDescendants().OfType<TextBlock>().Where( text => text.IsEffectivelyVisible && text.TextLayout.TextLines.Any( line => line.HasCollapsed ) ) )
            {
                yield return $"cuts {text.Text}";
            }
        }
    }
}
