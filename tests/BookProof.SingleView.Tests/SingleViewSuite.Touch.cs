using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Input.TextInput;
using Avalonia.Input;
using Avalonia.Threading;
using Vipl.BookProof.App.Localization;
using Vipl.BookProof.App.Tests;
using Vipl.BookProof.App;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Shell.Docking;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Themes;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    /// <summary>Borders and the selection line let a tab or button lose a pixel of its target at the edge of the view.</summary>
    private const double TargetTolerance = 1;

    /// <summary>
    /// Issue #573, criteria 1, 2 and 4: tablets and phones lay the shared workspace out with touch-sized targets from the
    /// shared layout resources, the layout report of each size has no clipped or unnamed controls, a phone in portrait
    /// shows it at 100 % and the desktop browser keeps the desktop metrics.
    /// </summary>
    private static void CheckTouchLayout( Avalonia.Controls.Window view, SingleViewHost host, StudioWindow studio, int width, int height, bool touch )
    {
        var expected = WorkspaceFormFactors.Classify( new( width, height ), touch );
        Check( host.FormFactor == expected, "The view chose the " + host.FormFactor + " layout instead of " + expected );
        Check( studio.Classes.Contains( StudioClasses.Touch ) == ( expected != WorkspaceFormFactor.Desktop ), "The workspace's touch class does not follow its form factor" );
        var faults = GuiCaptureReport.Faults( view );
        Check( faults.Length == 0, "The layout report of a " + width + "x" + height + " view lists " + string.Join( "; ", faults ) );
        var smallCommand = StudioLayout.Number( "Ribbon.SmallCommandSize", studio );
        if ( expected == WorkspaceFormFactor.Desktop )
        {
            Check( smallCommand == StudioLayout.Number( "Ribbon.SmallCommandSize" ), "The desktop browser lost the desktop ribbon metrics" );
            return;
        }

        var target = StudioLayout.Number( "Target.Minimum", studio );
        Check( smallCommand >= target && target > StudioLayout.Number( "Target.Minimum" ), "The touch layout did not replace the shared target metrics" );
        var scaled = studio.MinHeight > height;
        Check( scaled == ( width > height && expected == WorkspaceFormFactor.Phone ), "Only a phone in landscape may scale the workspace down" );
        if ( scaled )
            return;
        Check( Math.Abs( studio.Bounds.Width - width ) < 1, "The touch workspace is laid out at " + studio.Bounds.Width + " DIP instead of the view's " + width );
        var small = TouchTargets( studio )
            .Where( control => control.Bounds.Width < target - TargetTolerance || control.Bounds.Height < target - TargetTolerance )
            .Select( control => control.GetType().Name + " " + ( Avalonia.Automation.AutomationProperties.GetName( control ) is { Length: > 0 } named ? named : control.Name ) + " " + control.Bounds.Size )
            .ToArray();
        Check( small.Length == 0, "Touch targets below " + target + " DIP: " + string.Join( "; ", small ) );
    }

    /// <summary>
    /// The workspace's own commands, inputs and tabs that are on screen. A style gallery's paging arrows stay small on
    /// purpose: its expand button and swiping the gallery reach the same styles (StudioLayout.axaml, #573).
    /// </summary>
    private static IEnumerable<Control> TouchTargets( StudioWindow studio ) => studio.GetVisualDescendants()
        .OfType<Control>()
        .Where( control => control is Button or ComboBox or TabItem or TextBox or SplitButton && control.TemplatedParent is not ComboBox )
        .Where( control => control is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } } && !control.Classes.Contains( StudioClasses.GalleryPage ) )
        .Where( control => control.TemplatedParent is not ( SplitButton or NumericUpDown ) && control.FindAncestorOfType<ScrollBar>() is null && control.FindAncestorOfType<Slider>() is null )
        .Where( control => control.FindAncestorOfType<ScrollViewer>() is not { } scroll || scroll.Bounds.Intersects( new Rect( control.TranslatePoint( default, scroll ) ?? default, control.Bounds.Size ) ) );

    private void RunTouchChecks()
    {
        // Issue #573, criterion 2: the phone's ribbon moves the groups that do not fit into More groups, each of which still
        // opens its own commands, instead of running past the edge of the view.
        TouchTest( "A phone ribbon moves the groups that do not fit into More groups",
            390,
            844,
            true,
            ( view, _, studio ) =>
        {
            var strip = ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content!;
            var groups = strip.Children.OfType<RibbonGroup>().ToArray();
            Check( strip.OverflowGroups.Count > 0 && strip.OverflowButton is { IsEffectivelyVisible: true }, "The phone ribbon shows no More groups" );
            Check( groups.All( group => group.IsVisible != strip.OverflowGroups.Contains( group ) ), "A group is both on the strip and in More groups" );
            var overflow = strip.OverflowButton!;
            var right = overflow.TranslatePoint( new( overflow.Bounds.Width, 0 ), view )?.X ?? double.PositiveInfinity;
            Check( right <= 390 + TargetTolerance, "More groups ends at " + right + " DIP, past the view" );
            var menu = ( MenuFlyout ) overflow.Flyout!;
            menu.ShowAt( overflow );
            Settle( view );
            var items = menu.Items.OfType<MenuItem>().ToArray();
            Check( items.Select( item => item.Header as string ).SequenceEqual( strip.OverflowGroups.Select( group => group.Label ) ), "More groups does not list the groups it holds" );
            menu.Hide();
            var held = strip.OverflowGroups[ 0 ];
            held.OpenAt( overflow );
            Settle( view );
            Check( held.CommandsOpen, "A group held by More groups did not open its commands" );
        } );

        // #647 and #573: the phone picker must fit its view and list only installed
        // workspaces, in catalog order, even when the edition omits layout modules.
        TouchTest( "The phone workspace picker fits the view and follows the installed layouts",
            390,
            844,
            true,
            ( view, _, studio ) =>
        {
            using var picker = new WorkspacePickerProbe( studio );
            Settle( view );
            var content = picker.Content;
            Check( content.Bounds.Width > 0 && content.Bounds.Width + content.Margin.Left + content.Margin.Right <= view.ClientSize.Width,
                "The workspace picker runs past the phone viewport" );
            // #647: compact header styles previously hid every label in this flyout.
            var choices = picker.Choices.ToArray();
            Check( choices.All( row => row.GetVisualDescendants().OfType<TextBlock>().Any( text => text.IsEffectivelyVisible && text.Bounds.Width > 0 ) ),
                "The compact header hid a workspace title in the phone picker" );
            var commands = choices.Select( row => row.Tag as string );
            var installed = StudioWorkspaces.Definitions
                .Where( command => studio.CommandUnavailable( command.Id ) != ShellText.WorkspaceNotIncluded )
                .Select( command => command.Id );
            Check( commands.SequenceEqual( installed ), "The phone picker and the installed workspace commands disagree" );
        } );

        // Issue #573, criterion 2: a phone shows one tool panel at a time; the panel chosen last keeps the place and the
        // bottom tools fold away without forgetting that they are open or how tall they are.
        TouchTest( "A phone shows one tool panel at a time",
            390,
            844,
            true,
            ( view, _, studio ) =>
        {
            Check( ShownPanels( studio ) <= 1, "The phone opened with " + ShownPanels( studio ) + " tool panels" );
            foreach ( var pane in new[]
            {
                WorkspaceDockingState.BookPane, WorkspaceDockingState.InspectorPane, WorkspaceDockingState.ValidationPane
            } )
            {
                Wait( () => studio.ExecuteAsync( "focus-" + pane ) );
                Settle( view );
                Check( ShownPanels( studio ) == 1, "Focusing " + pane + " left " + ShownPanels( studio ) + " tool panels on the phone" );
                Check( studio.ToolDock!.RegionFor( pane ) switch
                {
                    DockRegion.Left => studio.LeftHost.IsVisible,
                    DockRegion.Right => studio.InspectorHost.IsVisible,
                    _ => studio.BottomHost.Bounds.Height > 0
                },
                    "The focused " + pane + " panel is not the one shown" );
            }
            Check( studio.BottomHost.IsVisible && studio.State.ToolLayout?.BottomVisible != false, "Folding the bottom tools closed them" );
        } );

        // Issue #573, criterion 2: no text of the phone's status bar overlaps another, and every segment stays in the view.
        TouchTest( "The phone status bar shows its segments without overlapping text",
            390,
            844,
            true,
            ( view, _, studio ) =>
        {
            var status = studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( StudioClasses.Status ) );
            var texts = status.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where( text => text is { IsEffectivelyVisible: true, Text.Length: > 0, Bounds: { Width: > 0, Height: > 0 } } )
                .Select( text => ( text.Text, Bounds: new Rect( text.TranslatePoint( default, view )!.Value, text.Bounds.Size ) ) )
                .ToArray();
            var overlaps = texts.SelectMany( ( first, index ) => texts
                .Skip( index + 1 )
                .Where( second => first.Bounds.Intersect( second.Bounds ) is { Width: > TargetTolerance, Height: > TargetTolerance } )
                .Select( second => first.Text + " / " + second.Text ) )
                .ToArray();
            Check( overlaps.Length == 0, "Status texts overlap: " + string.Join( "; ", overlaps ) );
            Check( texts.All( text => text.Bounds.Right <= 390 + TargetTolerance ), "A status text runs past the phone's edge" );
        } );

        // Issue #573, criterion 1: a browser tablet starts with the desktop layout and changes to the touch layout at the
        // first touch, through the same metrics and without rebuilding the workspace.
        TouchTest( "The first touch gives a desktop-sized view the tablet layout",
            1280,
            800,
            false,
            ( view, host, studio ) =>
        {
            Check( host.FormFactor == WorkspaceFormFactor.Desktop && !studio.Classes.Contains( StudioClasses.Touch ), "A view without touch input left the desktop layout" );
            var finger = new Pointer( Pointer.GetNextFreeId(), PointerType.Touch, true );
            var point = new PointerPointProperties( RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed );
            host.RaiseEvent( new PointerPressedEventArgs( host, finger, view, new( 10, 10 ), 0, point, KeyModifiers.None ) );
            Wait( () => studio.FormFactorRefreshTask );
            Settle( view );
            Check( host.FormFactor == WorkspaceFormFactor.Tablet && studio.Classes.Contains( StudioClasses.Touch ), "A touch did not choose the tablet layout" );
            Check( StudioLayout.Number( "Ribbon.SmallCommandSize", studio ) > StudioLayout.Number( "Ribbon.SmallCommandSize" ), "The tablet layout kept the desktop ribbon metrics" );
            CheckTouchLayout( view, host, studio, 1280, 800, true );
        } );

        // Issue #573, criterion 3: pinching Design or Code zooms the active document through the status zoom, both
        // surfaces scroll by touch, and the on-screen keyboard of Code neither capitalizes nor suggests words.
        TouchTest( "Pinching Design and Code zooms the document; both scroll by touch",
            800,
            1280,
            true,
            ( view, _, studio ) =>
        {
            var design = studio.Views[ BookSide.Revision ].DesignScroll ?? throw new InvalidOperationException( "The demo did not open in Design" );
            CheckPinch( view, studio, design );
            CheckTouchScrolling( design );
            Wait( () => studio.ExecuteAsync( "view-code" ) );
            Settle( view );
            var code = studio.Views[ BookSide.Revision ].Editors.Values.Single();
            Check( TextInputOptions.GetShowSuggestions( code.TextArea ) == false && !TextInputOptions.GetAutoCapitalization( code.TextArea ),
                "The Code editor asks the on-screen keyboard for suggestions or capitals" );
            CheckPinch( view, studio, code );
            CheckTouchScrolling( code );
        } );
    }

    /// <summary>Runs a check on a workspace opened at the given view size and closes the view afterwards.</summary>
    private void TouchTest( string name, int width, int height, bool touch, Action<Avalonia.Controls.Window, SingleViewHost, StudioWindow> body ) => Test( name,
        () =>
    {
        var ( view, host, studio ) = Open( width, height, touch );
        body( view, host, studio );
        view.Close();
    } );

    private static int ShownPanels( StudioWindow studio ) =>
        ( studio.LeftHost.IsVisible ? 1 : 0 ) + ( studio.InspectorHost.IsVisible ? 1 : 0 ) + ( studio.BottomHost is { IsVisible: true, Bounds.Height: > 0 } ? 1 : 0 );

    private static void CheckPinch( Avalonia.Controls.Window view, StudioWindow studio, Control surface )
    {
        var before = studio.ZoomSlider.Value;
        surface.RaiseEvent( new PinchEventArgs( 1.5, default ) );
        WaitForActiveZoom( view, studio );
        Check( Math.Abs( studio.ZoomSlider.Value - Math.Min( before * 1.5, studio.ZoomSlider.Maximum ) ) < 1,
            "Pinching " + surface.GetType().Name + " zoomed to " + studio.ZoomSlider.Value + "% from " + before + "%" );
        surface.RaiseEvent( new PinchEndedEventArgs() );
        surface.RaiseEvent( new PinchEventArgs( 0.5, default ) );
        WaitForActiveZoom( view, studio );
        Check( studio.ZoomSlider.Value < before, "A second pinch did not start from the zoom the first one left" );
        Wait( () => studio.ExecuteAsync( "zoom-reset" ) );
        Settle( view );
    }

    /// <summary>Waits until the active document has taken the zoom of the status slider, which applies it in the background.</summary>
    private static void WaitForActiveZoom( Avalonia.Controls.Window view, StudioWindow studio )
    {
        var deadline = DateTime.UtcNow.AddSeconds( 30 );
        while ( Math.Abs( studio.State.ViewFor( studio.State.ActiveSide, studio.State.ActivePath! ).Zoom * DocumentViewState.PercentScale - studio.ZoomSlider.Value ) >= 1 )
        {
            Check( DateTime.UtcNow < deadline, "The active document did not take the zoom " + studio.ZoomSlider.Value + "%" );
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
        Settle( view );
    }

    private static void CheckTouchScrolling( Control surface )
    {
        var presenter = surface.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault()
            ?? throw new InvalidOperationException( surface.GetType().Name + " has no scroll presenter" );
        Check( presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().Any( recognizer => recognizer.CanVerticallyScroll ),
            surface.GetType().Name + " does not scroll by touch" );
    }
}
