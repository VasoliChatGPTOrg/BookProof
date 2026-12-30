using System.Globalization;
using Vipl.BookProof.Shell.Status;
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
        Assert.True( host.FormFactor == expected, "The view chose the " + host.FormFactor + " layout instead of " + expected );
        Assert.True( studio.Classes.Contains( StudioClasses.Touch ) == ( expected != WorkspaceFormFactor.Desktop ), "The workspace's touch class does not follow its form factor" );
        CheckReport( view );
        // #709. The compact slider must track the desktop and touch metrics as the same view changes form factor.
        Assert.Equal( StudioLayout.Number( "Status.MinHeight", studio ), studio.ZoomSlider.MinHeight );
        var smallCommand = StudioLayout.Number( "Ribbon.SmallCommandSize", studio );
        if ( expected == WorkspaceFormFactor.Desktop )
        {
            Assert.True( smallCommand == StudioLayout.Number( "Ribbon.SmallCommandSize" ), "The desktop browser lost the desktop ribbon metrics" );
            return;
        }

        var target = StudioLayout.Number( "Target.Minimum", studio );
        Assert.True( smallCommand >= target && target > StudioLayout.Number( "Target.Minimum" ), "The touch layout did not replace the shared target metrics" );
        var scaled = studio.MinHeight > height;
        Assert.True( scaled == ( width > height && expected == WorkspaceFormFactor.Phone ), "Only a phone in landscape may scale the workspace down" );
        if ( scaled )
            return;
        Assert.True( Math.Abs( studio.Bounds.Width - width ) < 1, "The touch workspace is laid out at " + studio.Bounds.Width + " DIP instead of the view's " + width );
        CheckTargets( studio );
    }

    /// <summary>Issue #573, criterion 1: a finger can press everything that a window or a popup offers.</summary>
    private static void CheckTargets( Control owner )
    {
        var target = StudioLayout.Number( "Target.Minimum", owner );
        var small = TouchTargets( owner )
            .Where( control => control.Bounds.Width < target - TargetTolerance || control.Bounds.Height < target - TargetTolerance )
            .Select( control => control.GetType().Name + " " + ( Avalonia.Automation.AutomationProperties.GetName( control ) is { Length: > 0 } named ? named : control.Name ) + " " + control.Bounds.Size )
            .ToArray();
        Assert.True( target > StudioLayout.Number( "Target.Minimum" ) && small.Length == 0, "Touch targets below " + target + " DIP: " + string.Join( "; ", small ) );
    }

    /// <summary>Issue #573, criterion 4: nothing in the view is cut off or lacks a name.</summary>
    /// <summary>Issues #399 and #675: the desktop ribbon must fit both command rows above the captions, just as it does on touch.</summary>
    private static void CheckReport( Avalonia.Controls.Window view )
    {
        var faults = GuiCaptureReport.Faults( view );
        Assert.True( faults.Length == 0, "The layout report of a " + view.ClientSize + " view lists " + string.Join( "; ", faults ) );
    }

    /// <summary>
    /// The commands, inputs and tabs of a window or a popup that are on screen. A style gallery's paging arrows stay small on
    /// purpose: its expand button and swiping the gallery reach the same styles (StudioLayout.axaml, #573).
    /// </summary>
    private static IEnumerable<Control> TouchTargets( Control owner ) => owner.GetVisualDescendants()
        .OfType<Control>()
        .Where( control => control is Button or ComboBox or TabItem or TextBox or SplitButton or ListBoxItem && control.TemplatedParent is not ComboBox )
        .Where( control => control is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } } && !control.Classes.Contains( StudioClasses.GalleryPage ) )
        .Where( control => control.TemplatedParent is not ( SplitButton or NumericUpDown ) && control.FindAncestorOfType<ScrollBar>() is null && control.FindAncestorOfType<Slider>() is null )
        .Where( control => control.FindAncestorOfType<ScrollViewer>() is not { } scroll || scroll.Bounds.Intersects( new Rect( control.TranslatePoint( default, scroll ) ?? default, control.Bounds.Size ) ) );

    internal void UnopenedTabs()
    {
        var ( view, _, studio ) = Open( 390, 844, true );
        var pages = studio.Ribbon.Items.OfType<TabItem>().Where( page => page != studio.Ribbon.SelectedItem ).ToArray();
        var unopened = pages.Where( page => ( ( RibbonStrip ) page.Content! ).Children.Count == 0 ).ToArray();
        // The window opens with its first tab and then changes to the tab of the workspace.
        Assert.True( unopened.Length > 4 && unopened.Length >= pages.Length - 1, $"Only {unopened.Length} of {pages.Length} other tabs wait to be opened" );
        foreach ( var page in unopened )
        {
            var strip = ( RibbonStrip ) page.Content!;
            var groups = strip.Groups;
            Assert.True( groups.Count > 0, page.Header + " has no group" );
            studio.Ribbon.SelectedItem = page;
            Settle( view );
            Assert.Equal( groups, strip.Children.OfType<RibbonGroup>() );
            Assert.True( groups.Any( group => group.IsEffectivelyVisible && group.Bounds.Width > 0 ), page.Header + " shows no group" );
        }
        view.Close();
    }

    internal void RibbonOverflow()
    {
        TouchTest( 390,
            844,
            true,
            ( view, _, studio ) =>
    {
        // The groups of Format, which Edit opens since #709, fit a phone. References has more of them.
        var page = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.References ) );
        studio.Ribbon.SelectedItem = page;
        Settle( view );
        var strip = ( RibbonStrip ) page.Content!;
        var groups = strip.Children.OfType<RibbonGroup>().ToArray();
        Assert.True( strip.OverflowGroups.Count > 0 && strip.OverflowButton is { IsEffectivelyVisible: true }, "The phone ribbon shows no More groups" );
        Assert.True( groups.All( group => group.IsVisible != strip.OverflowGroups.Contains( group ) ), "A group is both on the strip and in More groups" );
        var overflow = strip.OverflowButton!;
        var right = overflow.TranslatePoint( new( overflow.Bounds.Width, 0 ), view )?.X ?? double.PositiveInfinity;
        Assert.True( right <= 390 + TargetTolerance, "More groups ends at " + right + " DIP, past the view" );
        var menu = ( MenuFlyout ) overflow.Flyout!;
        menu.ShowAt( overflow );
        Settle( view );
        var items = menu.Items.OfType<MenuItem>().ToArray();
        Assert.True( items.Select( item => item.Header as string ).SequenceEqual( strip.OverflowGroups.Select( group => group.Label ) ), "More groups does not list the groups it holds" );
        menu.Hide();
        var held = strip.OverflowGroups[ 0 ];
        held.OpenAt( overflow );
        Settle( view );
        Assert.True( held.CommandsOpen, "A group held by More groups did not open its commands" );
    } );
    }

    internal void WorkspacePicker()
    {
        TouchTest( 390,
            844,
            true,
            ( view, _, studio ) =>
    {
        using var picker = new WorkspacePickerProbe( studio );
        Settle( view );
        var content = picker.Content;
        Assert.True( content.Bounds.Width > 0 && content.Bounds.Width + content.Margin.Left + content.Margin.Right <= view.ClientSize.Width,
            "The workspace picker runs past the phone viewport" );
        // #647: compact header styles previously hid every label in this flyout.
        var choices = picker.Choices.ToArray();
        Assert.True( choices.All( row => row.GetVisualDescendants().OfType<TextBlock>().Any( text => text.IsEffectivelyVisible && text.Bounds.Width > 0 ) ),
            "The compact header hid a workspace title in the phone picker" );
        var commands = choices.Select( row => row.Tag as string );
        var installed = StudioWorkspaces.Definitions
            .Where( command => studio.CommandUnavailable( command.Id ) != ShellText.WorkspaceNotIncluded )
            .Select( command => command.Id );
        Assert.True( commands.SequenceEqual( installed ), "The phone picker and the installed workspace commands disagree" );
    } );
    }

    internal void PhonePanels()
    {
        TouchTest( 390,
            844,
            true,
            ( view, _, studio ) =>
    {
        Assert.True( ShownPanels( studio ) <= 1, "The phone opened with " + ShownPanels( studio ) + " tool panels" );
        foreach ( var pane in new[]
        {
            WorkspaceDockingState.BookPane, WorkspaceDockingState.InspectorPane, WorkspaceDockingState.ValidationPane
        } )
        {
            Wait( () => studio.ExecuteAsync( "focus-" + pane ) );
            Settle( view );
            Assert.True( ShownPanels( studio ) == 1, "Focusing " + pane + " left " + ShownPanels( studio ) + " tool panels on the phone" );
            Assert.True( studio.ToolDock!.RegionFor( pane ) switch
            {
                DockRegion.Left => studio.LeftHost.IsVisible,
                DockRegion.Right => studio.InspectorHost.IsVisible,
                _ => studio.BottomHost.Bounds.Height > 0
            },
                "The focused " + pane + " panel is not the one shown" );
            Assert.True( Math.Abs( studio.DocumentHost.Bounds.Width - 390 ) < 1, "The " + pane + " panel leaves the text " + studio.DocumentHost.Bounds.Width + " DIP" );
            CheckReport( view );
            report?.Add( view, "single-view-phone-" + pane, "single-view", "light" );
        }
        Assert.True( studio.BottomHost.IsVisible && studio.State.ToolLayout?.BottomVisible != false, "Folding the bottom tools closed them" );
    } );
    }

    internal void ModulePane( string pane, int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        Complete( view, studio, "toggle-panel:" + pane );
        Control region = studio.ToolDock!.RegionFor( pane ) == DockRegion.Bottom ? studio.BottomHost : studio.InspectorHost;
        var scroll = region.GetVisualDescendants().OfType<ScrollViewer>().First( candidate => candidate is { IsEffectivelyVisible: true, Content: StackPanel } );
        Assert.True( studio.ToolDock.IsSelected( pane ) && scroll.Viewport.Height > 0, "The " + pane + " panel is not the one shown" );
        Assert.True( scroll.Extent.Width <= scroll.Viewport.Width, "The " + pane + " panel is wider than its " + scroll.Viewport.Width + " DIP" );
        report?.Add( view, "single-view-" + pane + "-" + width, "single-view", "light" );
        while ( true )
        {
            CheckTouchLayout( view, host, studio, width, height, true );
            var last = scroll.Offset;
            scroll.PageDown();
            Settle( view );
            if ( scroll.Offset == last )
                break;
        }
    } );
    }

    internal void WorkspacePane( int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        // The demo opens with its findings below the text. The default layout closes them, so the pane opens in a region without a height.
        Wait( () => studio.ExecuteAsync( "layout-reset" ) );
        Settle( view );
        Assert.False( studio.BottomHost.IsVisible, "The default layout opens the tools below the text" );
        Complete( view, studio, "workspace-structure" );
        var ( pane, room ) = ( studio.BottomHost.Bounds.Height, studio.DocumentHost.Bounds.Height );
        Assert.True( studio.ToolDock!.IsSelected( "module-structure" ) && pane >= WorkspaceToolLayout.DefaultBottomHeight && pane <= room / 2, $"The pane takes {pane} of {room} DIP" );
        CheckTouchLayout( view, host, studio, width, height, true );
        report?.Add( view, "single-view-structure-workspace-" + width, "single-view", "light" );
    } );
    }

    /// <summary>Opens the dialog of each command and checks that it stands in the view, that a finger can press its controls and that they have names.</summary>
    internal void DialogTargets( string[] commands, int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, _, studio ) =>
    {
        var known = GuiCaptureReport.Faults( view );
        foreach ( var command in commands )
        {
            var running = studio.ExecuteAsync( command );
            if ( command is "mode-edit" or "view-code" )
            {
                Wait( () => running );
                Settle( view );
                // The dialogs about a text need a selected word.
                if ( studio.Views[ BookSide.Revision ].Editors.Values.FirstOrDefault() is { } code )
                {
                    code.Focus();
                    code.Select( code.Text.IndexOf( '>', code.Text.IndexOf( "<p", StringComparison.Ordinal ) ) + 1, 5 );
                    Settle( view );
                }

                continue;
            }

            WaitForState( () => Asked() is not null, () => command + " opens no dialog: " + studio.GlobalStatus.Text );
            Settle( view );
            var dialog = Asked()!;
            Assert.True( new Rect( 0, 0, width, height ).Contains( OnScreen( dialog ) ), command + " leaves the view: " + OnScreen( dialog ) );
            var scale = OnScreen( dialog ).Width / dialog.Bounds.Width;
            Assert.True( studio.MinHeight > height || scale > 0.99, $"{command} is shown at {scale:P0} of its size" );
            CheckPage( dialog, command, "" );
            if ( dialog.GetVisualDescendants().OfType<TabControl>().FirstOrDefault() is { } pages )
            {
                for ( var page = 1; page < pages.ItemCount; page ++ )
                {
                    pages.SelectedIndex = page;
                    Settle( view );
                    CheckPage( dialog, command, "-page-" + ( page + 1 ) );
                }
            }

            dialog.Close();
            Wait( () => running );
            Settle( view );
        }

        return;

        void CheckPage( Vipl.BookProof.App.Window dialog, string command, string page )
        {
            report?.Add( view, $"single-view-dialog-{command}-{width}-{CultureInfo.CurrentUICulture.Name}{page}", "single-view", "light" );
            CheckTargets( dialog );
            var faults = GuiCaptureReport.Faults( view ).Except( known ).ToArray();
            Assert.True( faults.Length == 0, command + page + ": " + string.Join( "; ", faults ) );
            CheckReach( dialog, command + page );
        }

        Vipl.BookProof.App.Window? Asked() => view.GetVisualDescendants().OfType<Vipl.BookProof.App.Window>().SingleOrDefault( window => window.IsModal );
    } );
    }

    /// <summary>Checks that each field and button of a dialog comes into view when it takes the focus.</summary>
    private static void CheckReach( Vipl.BookProof.App.Window dialog, string command )
    {
        foreach ( var control in Fields( dialog ).Where( control => control is { Focusable: true, IsEffectivelyEnabled: true } ).ToArray() )
        {
            control.Focus();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            CheckShown( control, dialog, command );
        }
    }

    /// <summary>The buttons and fields of a part of the window, without the parts of their own templates.</summary>
    private static IEnumerable<Control> Fields( Control part ) => part.GetVisualDescendants()
        .OfType<Control>()
        .Where( control => control is Button or TextBox or ComboBox or NumericUpDown && control is { IsEffectivelyVisible: true, TemplatedParent: null } );

    /// <summary>Checks that a control stands inside a part of the window and inside each area that scrolls it.</summary>
    private static void CheckShown( Control control, Control part, string name )
    {
        var ( place, shown ) = ( OnScreen( control ), OnScreen( part ) );
        foreach ( var scroll in control.GetVisualAncestors().OfType<ScrollViewer>() )
        {
            shown = shown.Intersect( OnScreen( scroll ) );
        }

        // A text field that is higher than its scrolling area only has to begin or end in it.
        Assert.True( shown.Inflate( TargetTolerance ).Contains( place ) || place.Height > shown.Height && shown.Intersects( place ),
            $"{name}: {control.Name ?? Avalonia.Automation.AutomationProperties.GetName( control ) ?? control.GetType().Name} at {place} does not come into {shown}" );
    }

    /// <summary>Runs a command and waits for the work that it starts.</summary>
    private static void Complete( Avalonia.Controls.Window view, StudioWindow studio, string command )
    {
        Wait( () => studio.ExecuteAsync( command ) );
        var idle = studio.WhenIdleAsync();
        Wait( () => idle );
        Settle( view );
    }

    /// <summary>Opens each pane and checks that each of its buttons and fields can be scrolled into view.</summary>
    internal void PaneReach( int width, int height, bool touch )
    {
        TouchTest( width,
            height,
            touch,
            ( view, _, studio ) =>
    {
        Complete( view, studio, "layout-reset" );
        foreach ( var pane in studio.ToolDock!.PaneIds.ToArray() )
        {
            var content = ShowPane( view, studio, pane );
            var region = content.FindAncestorOfType<TabControl>()!;
            foreach ( var control in Fields( content ).Where( control => control.FindAncestorOfType<ListBox>() is null && !control.Classes.Contains( StudioClasses.GalleryPage ) ).ToArray() )
            {
                // A list above the control can find its height only while it is in view, which moves the control once more.
                for ( var step = 0; step < 2; step ++ )
                {
                    control.BringIntoView();
                    Settle( view );
                }

                CheckShown( control, region, pane );
            }
        }
    } );
    }

    private static Control ShowPane( Avalonia.Controls.Window view, StudioWindow studio, string pane )
    {
        var content = studio.ToolDock!.ContentFor( pane );
        // The first command can only select the tab of a pane whose region is closed.
        for ( var attempt = 0; attempt < 2 && !Shown(); attempt ++ )
        {
            Complete( view, studio, "toggle-panel:" + pane );
        }

        Assert.True( Shown(), pane + " is not shown: " + studio.GlobalStatus.Text );
        return content;

        bool Shown() => content.IsAttachedToVisualTree() && content is { IsEffectivelyVisible: true, Bounds.Height: > 0 };
    }

    /// <summary>Opens a workspace and then each of its panes that does not stand in front yet, by the command that shows it.</summary>
    internal void PurposeWorkspace( string workspace, string[] panes, int width, int height )
    {
        TouchTest( width,
            height,
            true,
            ( view, host, studio ) =>
    {
        Complete( view, studio, "layout-reset" );
        Complete( view, studio, "workspace-" + workspace );
        CheckTouchLayout( view, host, studio, width, height, true );
        report?.Add( view, $"single-view-{workspace}-{width}", "single-view", "light" );
        foreach ( var pane in panes )
        {
            if ( !Shown( pane ) )
            {
                Complete( view, studio, "toggle-panel:" + pane );
            }

            Assert.True( Shown( pane ), pane + " is not shown: " + studio.GlobalStatus.Text );
            CheckTouchLayout( view, host, studio, width, height, true );
            report?.Add( view, $"single-view-{workspace}-{pane}-{width}", "single-view", "light" );
        }

        return;

        bool Shown( string pane ) => studio.ToolDock!.IsSelected( pane ) &&
            ( studio.ToolDock.RegionFor( pane ) == DockRegion.Bottom ? studio.BottomHost.IsVisible : studio.InspectorHost.IsVisible );
    } );
    }

    /// <summary>Opens each tab that a workspace places in its header and checks the last command of the header, in the current language.</summary>
    internal void PhoneTabCaptions( int width )
    {
        TouchTest( width,
            844,
            true,
            ( view, _, studio ) =>
    {
        HashSet<string> captions = [];
        foreach ( var ( workspace, tab ) in WorkspacePages( view, studio ) )
        {
            captions.Add( ( string ) tab.Header! );
            var collapse = studio.Ribbon.GetVisualDescendants().OfType<Button>().Single( button => Avalonia.Automation.AutomationProperties.GetName( button ) == ShellText.CollapseRibbon );
            var right = collapse.TranslatePoint( new( collapse.Bounds.Width, 0 ), view )!.Value.X;
            Assert.True( tab.Bounds.Width > 0 && right <= width + TargetTolerance, $"{workspace}: the tab {tab.Header} pushes the last command to {right} of {width} DIP" );
        }

        Assert.True( captions.Count >= 12, "Only these tabs were tried: " + string.Join( ", ", captions ) );
    } );
    }

    internal void PhoneStatus( int width )
    {
        TouchTest( width,
            844,
            true,
            ( view, _, studio ) =>
    {
        // A workspace that opens over the text shows the reading position as well.
        Wait( () => studio.ExecuteAsync( "workspace-styles" ) );
        WaitForState( () => studio.PositionStatus is { IsEffectivelyVisible: true, Text.Length: > 0 }, () => "The status bar has no reading position" );
        Settle( view );
        var status = studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( StudioClasses.Status ) );
        StatusTexts.Check( view, status, "At rest", ( TextBlock ) studio.ValidationStatus.Content! );
        report?.Add( view, $"single-view-status-{width}-{CultureInfo.CurrentUICulture.Name}", "single-view", "light" );
        using var work = studio.Work.Begin( WorkKind.Refreshing, UiText.WorkRefreshing, () =>
        {
        } );
        Settle( view );
        StatusTexts.Check( view,
            status,
            "With running work",
            ( TextBlock ) studio.ValidationStatus.Content!,
            ( TextBlock ) studio.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "StudioWorkCancel" ).Content! );
        report?.Add( view, $"single-view-status-{width}-{CultureInfo.CurrentUICulture.Name}-work", "single-view", "light" );
        // A comparison adds the reviewed count, which a sweep of all commands found past the edge at 390 DIP.
        Wait( () => studio.ExecuteAsync( "two-way" ) );
        var reviewed = studio.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Name == "StudioStatusReviewed" );
        WaitForState( () => reviewed is { IsVisible: true, Text.Length: > 0 }, () => "The comparison shows no reviewed count" );
        Settle( view );
        StatusTexts.Check( view, status, "In a comparison", ( TextBlock ) studio.ValidationStatus.Content!, reviewed );
        report?.Add( view, $"single-view-status-{width}-{CultureInfo.CurrentUICulture.Name}-compare", "single-view", "light" );
        // #61 and #63: the bar is the only place of the reason of a failure, so a phone shows all of it.
        studio.ReportEventFailure( new InvalidDataException( "End of Central Directory record could not be found in the file that was chosen." ) );
        Settle( view );
        StatusTexts.Check( view, status, "After a failure", ( TextBlock ) studio.ValidationStatus.Content! );
        var reason = studio.GlobalStatus.TextLayout;
        Assert.True( reason.TextLines.Sum( line => line.Length ) >= studio.GlobalStatus.Text!.Length && reason.TextLines.All( line => !line.HasCollapsed ),
            "The reason is cut: " + studio.GlobalStatus.Text );
        report?.Add( view, $"single-view-status-{width}-{CultureInfo.CurrentUICulture.Name}-failure", "single-view", "light" );
    } );
    }

    internal void FirstTouch()
    {
        TouchTest( 1280,
            800,
            false,
            ( view, host, studio ) =>
    {
        Assert.True( host.FormFactor == WorkspaceFormFactor.Desktop && !studio.Classes.Contains( StudioClasses.Touch ), "A view without touch input left the desktop layout" );
        var finger = new Pointer( Pointer.GetNextFreeId(), PointerType.Touch, true );
        var point = new PointerPointProperties( RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed );
        host.RaiseEvent( new PointerPressedEventArgs( host, finger, view, new( 10, 10 ), 0, point, KeyModifiers.None ) );
        var idle = studio.WhenIdleAsync();
        Wait( () => idle );
        Settle( view );
        Assert.True( host.FormFactor == WorkspaceFormFactor.Tablet && studio.Classes.Contains( StudioClasses.Touch ), "A touch did not choose the tablet layout" );
        Assert.True( StudioLayout.Number( "Ribbon.SmallCommandSize", studio ) > StudioLayout.Number( "Ribbon.SmallCommandSize" ), "The tablet layout kept the desktop ribbon metrics" );
        CheckTouchLayout( view, host, studio, 1280, 800, true );
    } );
    }

    internal void TouchZoom()
    {
        TouchTest( 800,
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
        Assert.True( TextInputOptions.GetShowSuggestions( code.TextArea ) == false && !TextInputOptions.GetAutoCapitalization( code.TextArea ),
            "The Code editor asks the on-screen keyboard for suggestions or capitals" );
        CheckPinch( view, studio, code );
        CheckTouchScrolling( code );
    } );
    }
    /// <summary>Runs a check on a workspace opened at the given view size and closes the view afterwards.</summary>
    private void TouchTest( int width, int height, bool touch, Action<Avalonia.Controls.Window, SingleViewHost, StudioWindow> body )
    {
        var ( view, host, studio ) = Open( width, height, touch );
        body( view, host, studio );
        view.Close();
    }

    private static int ShownPanels( StudioWindow studio ) =>
        ( studio.LeftHost.IsVisible ? 1 : 0 ) + ( studio.InspectorHost.IsVisible ? 1 : 0 ) + ( studio.BottomHost is { IsVisible: true, Bounds.Height: > 0 } ? 1 : 0 );

    private static void CheckPinch( Avalonia.Controls.Window view, StudioWindow studio, Control surface )
    {
        var before = studio.ZoomSlider.Value;
        surface.RaiseEvent( new PinchEventArgs( 1.5, default ) );
        WaitForActiveZoom( view, studio );
        Assert.True( Math.Abs( studio.ZoomSlider.Value - Math.Min( before * 1.5, studio.ZoomSlider.Maximum ) ) < 1,
            "Pinching " + surface.GetType().Name + " zoomed to " + studio.ZoomSlider.Value + "% from " + before + "%" );
        surface.RaiseEvent( new PinchEndedEventArgs() );
        surface.RaiseEvent( new PinchEventArgs( 0.5, default ) );
        WaitForActiveZoom( view, studio );
        Assert.True( studio.ZoomSlider.Value < before, "A second pinch did not start from the zoom the first one left" );
        Wait( () => studio.ExecuteAsync( "zoom-reset" ) );
        Settle( view );
    }

    /// <summary>Waits until the active document has taken the zoom of the status slider, which applies it in the background.</summary>
    private static void WaitForActiveZoom( Avalonia.Controls.Window view, StudioWindow studio )
    {
        WaitForState( () => Math.Abs( studio.State.ViewFor( studio.State.ActiveSide, studio.State.ActivePath! ).Zoom * DocumentViewState.PercentScale - studio.ZoomSlider.Value ) < 1,
            () => "The active document did not take the zoom " + studio.ZoomSlider.Value + "%" );
        Settle( view );
    }

    private static void WaitForState( Func<bool> reached, Func<string> missing )
    {
        var deadline = DateTime.UtcNow.AddSeconds( 30 );
        while ( !reached() )
        {
            Assert.True( DateTime.UtcNow < deadline, missing() );
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }

    private static void CheckTouchScrolling( Control surface )
    {
        var presenter = surface.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault()
            ?? throw new InvalidOperationException( surface.GetType().Name + " has no scroll presenter" );
        Assert.True( presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().Any( recognizer => recognizer.CanVerticallyScroll ),
            surface.GetType().Name + " does not scroll by touch" );
    }
}
