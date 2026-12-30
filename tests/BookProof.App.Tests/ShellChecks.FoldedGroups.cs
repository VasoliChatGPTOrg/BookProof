using Avalonia.Automation;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>The smallest width that the application's own settings allow its window.</summary>
    private const double NarrowWindow = 480;

    // #709, "Check all 27 ribbon tabs against the matrix. Verify ... overflow", "keyboard-only operation", "No clipped controls or unreachable commands" and "Ribbon actions retain their intended
    // selection when focus moves". Two defects were found here: releasing the Enter that opened a group ran its first command when that is a split button, so the dialog of the automation rules opened
    // by itself and Clipboard would have pasted; and a group without an available command sent the focus to the title bar, where Escape did not close it.
    [ AvaloniaFact( DisplayName = "Every folded group of all 27 ribbon pages opens with the keyboard, runs nothing by itself, shows all its commands, closes with Escape and leaves the selection alone" ) ]
    public void EveryFoldedGroupServesTheKeyboard()
    {
        var studio = OpenContextRibbonBook();
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
        var history = studio.Session.HistoryCount;
        var faults = new List<string>();
        var opened = 0;
        foreach ( var tab in ShowEveryRibbonPage( studio, NarrowWindow ) )
        {
            var strip = ( RibbonStrip ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content!;
            var editor = studio.Views[ BookSide.Revision ].Editors.Values.FirstOrDefault( view => view.IsEffectivelyVisible );
            editor?.Select( editor.CaretOffset, 2 );
            var selection = ( editor?.SelectionStart, editor?.SelectionLength );
            foreach ( var group in strip.Groups.Where( group => group.Size == RibbonGroupSize.Collapsed ) )
            {
                if ( OpenFoldedGroup( studio, group ) is not { } commands )
                {
                    faults.Add( $"{tab}: {group.Label} does not open" );
                    continue;
                }

                opened ++;
                faults.AddRange( Check( group, commands ).Select( fault => $"{tab}: {group.Label} {fault}" ) );
            }

            if ( selection != ( editor?.SelectionStart, editor?.SelectionLength ) )
            {
                faults.Add( $"{tab}: the selection moved from {selection} to {editor?.SelectionStart}, {editor?.SelectionLength}" );
            }
        }

        Assert.True( faults.Count == 0, $"{faults.Count} faults: " + string.Join( "; ", faults ) );
        Assert.True( opened > 27, $"Only {opened} groups fold in a window of {NarrowWindow} DIP" );
        Assert.Equal( history, studio.Session.HistoryCount );
        Assert.False( studio.Session.HasDrafts );
        studio.CloseTestSession();
        return;

        IEnumerable<string> Check( RibbonGroup group, Control[] commands )
        {
            if ( !studio.CommandTask.IsCompleted || studio.OwnedWindows.Count > 0 )
            {
                yield return "runs a command while it opens";
            }
            if ( commands.Length == 0 )
            {
                yield return "shows no command";
            }
            foreach ( var command in commands )
            {
                // A wide group scrolls in a narrow window.
                command.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                if ( !command.IsEffectivelyVisible || command.TransformToVisual( studio ) is not { } place || !new Rect( studio.ClientSize ).Contains( new Rect( command.Bounds.Size ).TransformToAABB( place ) ) )
                {
                    yield return $"cannot bring {command.Tag ?? AutomationProperties.GetName( command )} into view";
                }
            }

            PressKey( studio, Key.Escape, PhysicalKey.Escape );
            if ( group.CommandsOpen )
            {
                yield return "stays open after Escape";
            }
            if ( group.Child is not Button { IsFocused: true } )
            {
                yield return "does not get the focus back";
            }
        }
    }

    // #709, "Ribbon actions retain their intended selection when focus moves": the focus goes from the text to the folded group, into its popup and to the command.
    [ AvaloniaFact( DisplayName = "A command of a folded group, chosen with the keyboard, acts on the text that was selected" ) ]
    public void FoldedCommandActsOnTheSelection()
    {
        var studio = OpenContextRibbonBook();
        Execute( studio, "view-code" );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain paragraph", 0 );
        editor.Select( editor.CaretOffset, "Plain".Length );
        ResizeStudio( studio, NarrowWindow );
        var strip = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Format ).Content!;
        var group = strip.Groups[ 0 ];
        Assert.Equal( RibbonGroupSize.Collapsed, group.Size );
        var bold = OpenFoldedGroup( studio, group )!.Single( command => Equals( command.Tag, "bold" ) );
        for ( var stop = 0; stop < MaximumPageStops && !bold.IsFocused; stop ++ )
        {
            PressKey( studio, Key.Tab, PhysicalKey.Tab );
        }

        Assert.True( bold.IsFocused, "Tab does not reach Bold in the folded group" );
        PressKey( studio, Key.Enter, PhysicalKey.Enter );
        PumpCommand( studio );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        Assert.True( draft.Contains( "<p><b>Plain</b> paragraph</p>", StringComparison.Ordinal ), draft );
        studio.CloseTestSession();
    }

    /// <summary>Opens a folded group with Enter, as someone without a pointer does, and returns the commands that its popup shows, or null when it stays closed.</summary>
    private static Control[]? OpenFoldedGroup( StudioWindow studio, RibbonGroup group )
    {
        Assert.True( ( ( Button ) group.Child! ).Focus( NavigationMethod.Tab ), $"{group.Label} takes no focus" );
        PressKey( studio, Key.Enter, PhysicalKey.Enter );
        if ( !group.CommandsOpen )
            return null;
        var popup = studio.GetVisualDescendants()
            .OfType<FlyoutPresenter>()
            .Single( presenter => presenter.GetVisualDescendants().OfType<Control>().Any( content => content.Classes.Contains( StudioClasses.RibbonContent ) && AutomationProperties.GetName( content ) == group.Label ) );
        Assert.True( popup.IsKeyboardFocusWithin, $"Opening {group.Label} sends the focus to {studio.FocusManager.GetFocusedElement()}" );
        return [ .. popup.GetVisualDescendants().OfType<Control>().Where( control => control is Button or SplitButton or ComboBox or NumericUpDown or TextBox or Slider && control.TemplatedParent is null ) ];
    }

    private static void PressKey( StudioWindow studio, Key key, PhysicalKey physical ) => KeyStroke( studio, key, RawInputModifiers.None, physical, null );

    /// <summary>Shows each of the 27 ribbon pages once at a window width, in a workspace or at a place of the book that offers it.</summary>
    private static IEnumerable<StudioRibbonTab> ShowEveryRibbonPage( StudioWindow studio, double width )
    {
        var visited = new HashSet<StudioRibbonTab>();
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            // A narrow header moves tabs under More tabs, so a wide one names them.
            ResizeStudio( studio, 1680 );
            var tabs = ShownRibbonTabs( studio ).Where( visited.Add ).ToArray();
            ResizeStudio( studio, width );
            foreach ( var tab in tabs )
            {
                SelectRibbonPage( studio, tab );
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                yield return tab;
            }
        }

        Execute( studio, "workspace-edit" );
        foreach ( var ( marker, tab ) in new[]
        {
            ( "Cell", StudioRibbonTab.Table ), ( "Picture", StudioRibbonTab.Image ), ( "Local link", StudioRibbonTab.Link ),
            ( "Note content", StudioRibbonTab.Footnote ), ( "Plain paragraph", StudioRibbonTab.Source )
        } )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 1 );
            SelectRibbonPage( studio, tab );
            visited.Add( tab );
            yield return tab;
        }

        // File and the first Review page are retired names that open Home and Compare.
        Assert.Equal( Enum.GetValues<StudioRibbonTab>().Select( WorkspaceTabs.NormalizeRibbon ).Distinct().Order(), visited.Order() );
        Assert.Equal( 27, visited.Count );
    }
}
