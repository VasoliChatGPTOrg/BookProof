using SourceTextArea = AvaloniaEdit.Editing.TextArea;

internal sealed partial class GuiSuite
{
    private const int MaximumTabStops = 900;

    private void KeyboardChecks()
    {
        Test( "Tab reaches the header, ribbon, documents and status in reading order with a visible focus indicator, and Ctrl+Tab leaves Code",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "mode-edit", "view-code" );
            studio.UpdateLayout();
            var status = studio.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( "studio-status" ) );
            ( string Name, Visual Root )[] regions =
            [
                ( "header", studio.Shell.Children[ 0 ] ),
                ( "ribbon", studio.Ribbon ),
                ( "navigator", studio.LeftHost ),
                ( "document", studio.DocumentHost ),
                ( "inspector", studio.InspectorHost ),
                ( "status", status )
            ];
            int Region( Visual visual ) => Array.FindIndex( regions, region => ReferenceEquals( visual, region.Root ) || visual.GetVisualAncestors().Contains( region.Root ) );
            IInputElement? Focused() => studio.FocusManager?.GetFocusedElement();

            ( ( InputElement ) studio.FocusManager!.FindFirstFocusableElement()! ).Focus( NavigationMethod.Tab );
            var first = Focused();
            var visited = new List<( int Region, Control Control )>();
            var hidden = new List<string>();
            for ( var stop = 0; stop < MaximumTabStops; stop ++ )
            {
                if ( Focused() is Control control )
                {
                    visited.Add( ( Region( control ), control ) );
                    if ( control is not ( TextBox or TabItem or SourceTextArea ) && control.FocusAdorner is null )
                    {
                        hidden.Add( control.Name ?? control.GetType().Name );
                    }
                }

                var keepsTab = Focused() is TextBox { AcceptsTab: true } || Focused() is Visual current && current.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any();
                KeyStroke( studio, Key.Tab, keepsTab ? RawInputModifiers.Control : RawInputModifiers.None, PhysicalKey.Tab, null );
                if ( ReferenceEquals( Focused(), first ) )
                    break;
            }

            var order = visited.Select( entry => entry.Region ).Where( region => region >= 0 ).ToArray();
            var reached = order.Distinct().Select( index => regions[ index ].Name ).ToArray();
            Check( ReferenceEquals( Focused(), first ), $"Tab did not return to the first control within {MaximumTabStops} stops" );
            Check( new[] { "header", "ribbon", "document", "status" }.All( reached.Contains ),
                "Tab never reached: " + string.Join( ", ", new[] { "header", "ribbon", "document", "status" }.Except( reached ) ) );
            Check( order.Zip( order.Skip( 1 ) ).All( pair => pair.First <= pair.Second ),
                "Tab order jumps between regions: " + string.Join( " → ", order.Select( index => regions[ index ].Name ).Distinct() ) );
            Check( hidden.Count == 0, "Focused controls without a visible focus indicator: " + string.Join( ", ", hidden.Distinct().Take( 20 ) ) );
            Check( visited.Any( entry => entry.Control.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() ), "Tab never reached the Code editor" );

            var editor = studio.Views[ studio.State.ActiveSide ].Editors.Values.First();
            editor.TextArea.Focus( NavigationMethod.Tab );
            var draft = editor.Text;
            KeyStroke( studio, Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null );
            Check( Focused() is Visual after && !after.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() && editor.Text == draft, "Ctrl+Tab did not leave the Code editor without editing it" );
            KeyStroke( studio, Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null );
            Check( Focused() is Visual back && back.GetSelfAndVisualAncestors().OfType<SourceTextArea>().Any() && editor.Text == draft, "Shift+Tab did not return to the Code editor" );
            studio.CloseTestSession();
        } );

        Test( "Shortcuts use the platform's command key and notation: Ctrl+ text elsewhere and ⌥⇧⌘ symbols with Cmd on macOS",
            () =>
        {
            var windows = new ShortcutConvention( MacOS: false );
            var mac = new ShortcutConvention( MacOS: true );
            Check( windows.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) == "Ctrl+Shift+P" && windows.Describe( Key.F, ShortcutKeys.Command | ShortcutKeys.Alt ) == "Ctrl+Alt+F",
                windows.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) );
            Check( mac.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) == "⇧⌘P" && mac.Describe( Key.F, ShortcutKeys.Command | ShortcutKeys.Alt ) == "⌥⌘F",
                mac.Describe( Key.P, ShortcutKeys.Command | ShortcutKeys.Shift ) );
            Check( windows.CommandSearchShortcuts == "Ctrl+Q or Ctrl+Shift+P" && mac.CommandSearchShortcuts == "⇧⌘P", windows.CommandSearchShortcuts + " / " + mac.CommandSearchShortcuts );
            Check( windows.IsCommand( KeyModifiers.Control ) && !windows.IsCommand( KeyModifiers.Meta ) && mac.IsCommand( KeyModifiers.Meta ) && !mac.IsCommand( KeyModifiers.Control ) );

            KeyEventArgs Press( Key key, KeyModifiers modifiers ) => new()
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
                KeyModifiers = modifiers
            };
            var native = ShortcutConvention.Current;
            Check( CommandRouter.Shortcut( Press( Key.S, native.CommandKey ) ) == "save", "The platform command key with S does not save" );
            Check( CommandRouter.Shortcut( Press( Key.S, native.MacOS ? KeyModifiers.Control : KeyModifiers.Meta ) ) is null, "The non-command modifier with S still runs a command" );
            var saveShortcut = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "save" ).Shortcut!.ToString();
            Check( saveShortcut == native.Describe( Key.S, ShortcutKeys.Command ) && !saveShortcut.Contains( '/' ), saveShortcut );

            var studio = OpenStudio();
            var search = studio.GetVisualDescendants().OfType<Control>().Single( control => control.Classes.Contains( "studio-command-search" ) );
            Check( ToolTip.GetTip( search ) is string tip && tip.Contains( native.CommandSearchShortcuts, StringComparison.Ordinal ), $"The command search tooltip does not show {native.CommandSearchShortcuts}" );
            studio.CloseTestSession();
        } );
    }
}
