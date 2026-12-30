using System.Globalization;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using SourceTextArea = AvaloniaEdit.Editing.TextArea;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private const int MaximumTabStops = 900;

    // #709. V18 region navigation follows the native Tab order in both directions without visiting hidden panes.
    [ AvaloniaFact( DisplayName = "F6 cycles through visible shell regions without changing the active book" ) ]
    public void CycleShellRegions()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Execute( studio, "mode-edit", "view-code" );
        studio.UpdateLayout();
        var side = studio.State.ActiveSide;
        var status = studio.ValidationStatus.GetVisualAncestors().OfType<Grid>().First( grid => grid.Classes.Contains( "studio-status" ) );
        Find<Button>( studio, "StudioApplicationMenu" ).Focus( NavigationMethod.Tab );
        Move( studio.LeftHost );
        Move( studio.DocumentHost );
        Move( studio.InspectorHost );
        Move( status );
        Move( studio.Ribbon );
        Move( status, RawInputModifiers.Shift );
        studio.InspectorHost.IsVisible = false;
        Move( studio.DocumentHost, RawInputModifiers.Shift );
        Move( status );
        Assert.Equal( side, studio.State.ActiveSide );
        studio.CloseTestSession();
        return;

        void Move( Control target, RawInputModifiers modifiers = RawInputModifiers.None )
        {
            KeyStroke( studio, Key.F6, modifiers, PhysicalKey.F6, null );
            Assert.True( target.IsKeyboardFocusWithin, target.Name ?? target.GetType().Name );
        }
    }

    [ AvaloniaFact( DisplayName = "Tab reaches the ribbon with the window chrome, documents and status in reading order with a visible focus indicator, and Ctrl+Tab leaves Code" ) ]
    public void TabReachesRibbonWithWindowChrome()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Execute( studio, "mode-edit", "view-code" );
        studio.UpdateLayout();
        var status = studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( "studio-status" ) );
        // The window chrome shares the ribbon's tab row, so the ribbon region begins with the selected ribbon tab.
        ( string Name, Visual Root )[] regions =
        [
            ( "ribbon", studio.Ribbon ),
            ( "navigator", studio.LeftHost ),
            ( "document", studio.DocumentHost ),
            ( "inspector", studio.InspectorHost ),
            ( "status", status )
        ];

        Find<Button>( studio, "StudioApplicationMenu" ).Focus( NavigationMethod.Tab );
        var first = Focused();
        var visited = new List<( int Region, Control Control )>();
        var hidden = new List<string>();
        var silent = new List<string>();
        for ( var stop = 0; stop < MaximumTabStops; stop ++ )
        {
            if ( Focused() is Control control )
            {
                visited.Add( ( Region( control ), control ) );
                if ( control is not ( TextBox or TabItem or SourceTextArea ) && control.FocusAdorner is null )
                {
                    hidden.Add( control.Name ?? control.GetType().Name );
                }
                var speaker = ControlAutomationPeer.CreatePeerForElement( control );
                if ( !speaker.IsControlElement() || string.IsNullOrWhiteSpace( speaker.GetName() ) )
                {
                    silent.Add( StopName( visited[ ^ 1 ] ) );
                }
            }

            var keepsTab = Focused() is TextBox { AcceptsTab: true } || Focused() is Visual current && current.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
            KeyStroke( studio, Key.Tab, keepsTab ? RawInputModifiers.Control : RawInputModifiers.None, PhysicalKey.Tab, null );
            if ( ReferenceEquals( Focused(), first ) )
                break;
        }

        var order = visited.Select( entry => entry.Region ).Where( region => region >= 0 ).ToArray();
        var reached = order.Distinct().Select( index => regions[ index ].Name ).ToArray();
        var ribbonStops = visited
            .Where( entry => entry.Region == 0 )
            .Select( entry => entry.Control )
            .Distinct()
            .Take( 60 )
            .Select( control => TreePath( control ) + "[" + AutomationProperties.GetName( control ) + "]" );
        Assert.True( ReferenceEquals( Focused(), first ),
            $"Tab did not return to the first control within {MaximumTabStops} stops; first {StopName( ( Region( ( Control ) first! ), ( Control ) first! ) )}, last stops "
            + string.Join( " → ", visited.TakeLast( 40 ).Select( StopName ) )
            + $"; ribbon once element {KeyboardNavigation.GetTabOnceActiveElement( studio.Ribbon )}; ribbon stops " + string.Join( " | ", ribbonStops ) );
        var required = regions.Select( region => region.Name ).ToArray();
        Assert.True( required.All( reached.Contains ), "Tab never reached: " + string.Join( ", ", required.Except( reached ) ) );
        Assert.True( order.Zip( order.Skip( 1 ) ).All( pair => pair.First <= pair.Second ),
            "Tab order jumps between regions: " + string.Join( " → ", order.Select( index => regions[ index ].Name ).Distinct() ) );
        Assert.True( hidden.Count == 0, "Focused controls without a visible focus indicator: " + string.Join( ", ", hidden.Distinct().Take( 20 ) ) );
        // #709, "native screen readers, focus announcements" (WCAG 2.2, 4.1.2): the Code editor, the dividers and the number fields took the focus and said nothing.
        Assert.True( silent.Count == 0, "Focused controls that a screen reader has nothing to say about: " + string.Join( ", ", silent.Distinct().Take( 20 ) ) );
        Assert.True( visited.Any( entry => entry.Control.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() ), "Tab never reached the Code editor" );

        var editor = studio.Views[ studio.State.ActiveSide ].Editors.Values.First();
        editor.TextArea.Focus( NavigationMethod.Tab );
        var draft = editor.Text;
        KeyStroke( studio, Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null );
        Assert.True( Focused() is Visual after && !after.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() && editor.Text == draft, "Ctrl+Tab did not leave the Code editor without editing it" );
        KeyStroke( studio, Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null );
        Assert.True( Focused() is Visual back && back.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() && editor.Text == draft, "Shift+Tab did not return to the Code editor" );
        return;

        int Region( Visual visual ) => Array.FindIndex( regions, region => ReferenceEquals( visual, region.Root ) || visual.GetVisualAncestors().Contains( region.Root ) );

        IInputElement? Focused() => studio.FocusManager.GetFocusedElement();

        string StopName( ( int Region, Control Control ) entry ) => $"{( entry.Region >= 0 ? regions[ entry.Region ].Name : "outside" )}:{entry.Control.Name ?? entry.Control.GetType().Name}";

        string TreePath( Control control ) => string.Join( "/",
            control.GetSelfAndVisualAncestors().OfType<Control>().TakeWhile( visual => !ReferenceEquals( visual, studio.Ribbon ) ).Reverse()
                .Select( visual => visual.GetType().Name + ( visual.Name is { Length: > 0 } name ? "#" + name : "" ) + ( visual.Classes.Count > 0 ? "." + string.Join( ".", visual.Classes ) : "" ) ) );
    }

    // QUALITY-01 (#57, 2beb37dd8) gives every Studio control one accent focus ring, and #436 asks for contents that serve the keyboard. The platform clips the ring to the bounds of a control that
    // clips its own content, so a ring around a toggle command, a row, a slider or a splitter was there for the check above and never seen (#414). Fields, tabs and the Code editor mark their focus
    // in their own way.
    [ AvaloniaFact( DisplayName = "The focus ring of every kind of control is seen on all four sides" ) ]
    public void FocusRingIsSeen()
    {
        const int ring = 2;
        const double seen = 0.9;
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "workspace-reading", "book-contents" );
        var home = Find<Button>( studio, "StudioApplicationMenu" );
        var kinds = studio.GetVisualDescendants().OfType<Control>()
            .Where( control => control is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true, TemplatedParent: null }
                and not ( TextBox or NumericUpDown or TabItem or SourceTextArea ) && !ReferenceEquals( control, home ) )
            .DistinctBy( control => ( control.GetType(), control.Classes.Contains( StudioClasses.Command ) ) )
            .ToArray();
        Type[] required = [ typeof( Button ), typeof( ToggleButton ), typeof( ListBoxItem ), typeof( Slider ), typeof( GridSplitter ) ];
        Assert.True( required.All( type => kinds.Any( type.IsInstanceOfType ) ), "Not every kind of control is shown: " + string.Join( ", ", kinds.Select( Name ) ) );
        foreach ( var control in kinds )
        {
            home.Focus( NavigationMethod.Pointer );
            var before = RenderPixels( studio, 1, out var stride );
            Assert.True( control.Focus( NavigationMethod.Tab ), Name( control ) + " takes no focus" );
            studio.UpdateLayout();
            var after = RenderPixels( studio, 1, out _ );
            var corner = control.TranslatePoint( default, studio )!.Value;
            var ( left, top ) = ( ( int ) Math.Round( corner.X ), ( int ) Math.Round( corner.Y ) );
            var ( width, height ) = ( ( int ) control.Bounds.Width, ( int ) control.Bounds.Height );
            double[] sides =
            [
                Changed( width, ( along, across ) => ( left + along, top + across ) ),
                Changed( width, ( along, across ) => ( left + along, top + height - 1 - across ) ),
                Changed( height, ( along, across ) => ( left + across, top + along ) ),
                Changed( height, ( along, across ) => ( left + width - 1 - across, top + along ) )
            ];
            Assert.True( sides.All( side => side >= seen ),
                $"{Name( control )} shows its focus on {string.Join( ", ", sides.Select( side => side.ToString( "P0", CultureInfo.InvariantCulture ) ) )} of its top, bottom, left and right" );
            continue;

            // The share of a side where the focus changed a pixel within the width of the ring.
            double Changed( int length, Func<int, int, ( int X, int Y )> place ) => Enumerable.Range( 0, length )
                .Count( along => Enumerable.Range( 0, ring ).Any( across => Differs( place( along, across ) ) ) ) / ( double ) length;

            bool Differs( ( int X, int Y ) pixel )
            {
                var start = pixel.Y * stride + pixel.X * BytesPerPixel;
                return !before.AsSpan( start, BytesPerPixel ).SequenceEqual( after.AsSpan( start, BytesPerPixel ) );
            }
        }

        return;

        static string Name( Control control ) => $"{control.GetType().Name} {control.Name ?? AutomationProperties.GetName( control )}".Trim();
    }

    // #709. V18 includes contextual tabs in the current header and leaves overflow choices under More tabs.
    [ AvaloniaFact( DisplayName = "Ribbon keyboard boundaries follow the visible tabs after a resize" ) ]
    public void RibbonKeyboardBoundaries()
    {
        var studio = OpenContextRibbonBook();
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Cell", 1 );
        var caret = code.CaretOffset;
        var source = SelectRibbonPage( studio, StudioRibbonTab.Source );
        Assert.True( source.Focus( NavigationMethod.Tab ) );
        Move( Key.Right, PhysicalKey.ArrowRight, true );
        Move( Key.Left, PhysicalKey.ArrowLeft, false );
        studio.Width = 980;
        studio.UpdateLayout();
        Move( Key.Home, PhysicalKey.Home, true );
        Move( Key.End, PhysicalKey.End, false );
        Assert.Equal( caret, code.CaretOffset );
        studio.CloseTestSession();
        return;

        void Move( Key key, PhysicalKey physical, bool first )
        {
            var visible = studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ).ToArray();
            Assert.True( visible.Length > 1 );
            var target = first ? visible[ 0 ] : visible[ ^ 1 ];
            KeyStroke( studio, key, RawInputModifiers.None, physical, null );
            studio.UpdateLayout();
            Assert.Same( target, studio.Ribbon.SelectedItem );
            Assert.Same( target, studio.FocusManager.GetFocusedElement() );
        }
    }

    [ AvaloniaFact( DisplayName = "Document tabs switch with the command key and Page Up or Page Down, ribbon tabs with arrow keys, and ribbon menus open and close from the keyboard" ) ]
    public void DocumentTabsSwitchWithCommandKey()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code" );
        studio.UpdateLayout();
        var command = CommandKey;

        var first = studio.State.ActivePath;
        Assert.True( studio.DocumentTabs.ItemCount >= 2 && first is not null, "The navigation book did not open two document tabs" );
        KeyStroke( studio, Key.PageDown, command, PhysicalKey.PageDown, null );
        Pump( studio.WhenIdleAsync() );
        var second = studio.State.ActivePath;
        Assert.True( second is not null && second != first && studio.DocumentTabs.SelectedItem is TabItem { Tag: DocumentLocation { Path: var shown } } && shown == second,
            "The command key with Page Down did not open the next document tab" );
        KeyStroke( studio, Key.PageUp, command, PhysicalKey.PageUp, null );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ActivePath == first, "The command key with Page Up did not return to the previous document tab" );

        var ribbonIndex = studio.Ribbon.SelectedIndex;
        ( ( TabItem ) studio.Ribbon.SelectedItem! ).Focus( NavigationMethod.Tab );
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        Assert.True( studio.Ribbon.SelectedIndex == ribbonIndex + 1 && ReferenceEquals( Focused(), studio.Ribbon.SelectedItem ), "Right did not select the next ribbon tab" );
        KeyStroke( studio, Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null );
        Assert.True( studio.Ribbon.SelectedIndex == ribbonIndex && ReferenceEquals( Focused(), studio.Ribbon.SelectedItem ), "Left did not return to the previous ribbon tab" );

        SelectRibbonPage( studio, StudioRibbonTab.View );
        // Ribbon menus are buttons with a menu flyout.
        var menu = studio.Ribbon.GetVisualDescendants().OfType<Button>().First( button => button is { Flyout: MenuFlyout, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } );
        var choices = ( MenuFlyout ) menu.Flyout!;
        menu.Focus( NavigationMethod.Tab );
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Dispatcher.UIThread.RunJobs();
        Assert.True( choices.IsOpen, "Enter did not open the focused ribbon menu" );
        KeyStroke( TopLevel.GetTopLevel( choices.Items.OfType<MenuItem>().First() ) ?? studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Dispatcher.UIThread.RunJobs();
        Assert.True( !choices.IsOpen && ReferenceEquals( Focused(), menu ), "Escape did not close the ribbon menu back to its button" );
        return;
        IInputElement? Focused() => studio.FocusManager.GetFocusedElement();
    }

    [ AvaloniaFact( DisplayName = "Shortcuts use the platform's command key and notation: Ctrl+ text elsewhere and ⌥⇧⌘ symbols with Cmd on macOS" ) ]
    public void ShortcutsUsePlatformCommandKey()
    {
        var windows = new ShortcutConvention( MacOS: false );
        var mac = new ShortcutConvention( MacOS: true );
        Assert.True( windows.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) == "Ctrl+Shift+P" && windows.Describe( Key.F, ShortcutKeys.Command | ShortcutKeys.Alt ) == "Ctrl+Alt+F",
            windows.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) );
        Assert.True( mac.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) == "⇧⌘P" && mac.Describe( Key.F, ShortcutKeys.Command | ShortcutKeys.Alt ) == "⌥⌘F",
            mac.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) );
        Assert.True( windows.CommandSearchShortcuts == "Ctrl+K or Ctrl+Q or Ctrl+Shift+P or F1" && mac.CommandSearchShortcuts == "⌘K or ⇧⌘P or F1", windows.CommandSearchShortcuts + " / " + mac.CommandSearchShortcuts );
        Assert.True( windows.IsCommand( KeyModifiers.Control ) && !windows.IsCommand( KeyModifiers.Meta ) && mac.IsCommand( KeyModifiers.Meta ) && !mac.IsCommand( KeyModifiers.Control ) );

        var native = ShortcutConvention.Current;
        var router = new CommandRouter( () => null, () => StudioCommandCatalog.Definitions );
        Assert.True( router.Shortcut( Press( Key.S, native.CommandKey ) ) == "save", "The platform command key with S does not save" );
        Assert.True( router.Shortcut( Press( Key.S, native.MacOS ? KeyModifiers.Control : KeyModifiers.Meta ) ) is null, "The non-command modifier with S still runs a command" );
        var saveShortcut = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "save" ).Shortcut!.ToString();
        Assert.True( saveShortcut == native.Describe( Key.S, ShortcutKeys.Command ) && !saveShortcut.Contains( '/' ), saveShortcut );

        var studio = OpenStudio();
        var search = studio.GetVisualDescendants().OfType<Control>().Single( control => control.Classes.Contains( "studio-command-search" ) );
        Assert.True( ToolTip.GetTip( search ) is string tip && tip.Contains( native.CommandSearchShortcuts, StringComparison.Ordinal ), $"The command search tooltip does not show {native.CommandSearchShortcuts}" );
        return;

        KeyEventArgs Press( Key key, KeyModifiers modifiers ) => new()
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers
        };
    }
}
