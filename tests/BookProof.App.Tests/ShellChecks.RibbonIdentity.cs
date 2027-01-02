using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Vipl.BookProof.Formatting.Localization;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private const double WideRibbon = 1680;
    private const double CompactRibbon = 900;

    /// <summary>A command as one place of the ribbon presents it.</summary>
    private sealed record RibbonPlacement( WorkspaceKind Workspace, StudioRibbonTab Tab, string Command, string Name, Geometry? Icon, Control Control )
    {
        public override string ToString() => $"{Workspace}/{Tab} {Command} \"{Name}\"";
    }

    // #746, "give each action one identity" and "separate Home from task tabs". Before this issue 30 commands had two or more names, for
    // example "Contents", "Generate TOC", "TOC entry" and "Edit TOC" for two commands, "Delete" meant a style on one page and a book design
    // on the next, EPUB had the metadata form three times, and the task pages repeated commands of Home.
    [ AvaloniaFact( DisplayName = "Every ribbon command has one name and one picture on all pages of all workspaces, stands once on a page, and Home shares none with a task page" ) ]
    public void RibbonCommandsHaveOneIdentity()
    {
        var studio = OpenDemoDesign();
        List<string> faults = [];
        List<RibbonPlacement> placements = [];
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            foreach ( var tab in ShowEachRibbonTab( studio, WideRibbon ) )
            {
                RibbonPlacement[] shown = [ .. PlacementsOnPage( studio, kind, tab ) ];
                placements.AddRange( shown );
                faults.AddRange( shown.GroupBy( place => place.Command ).Where( same => same.Count() > 1 ).Select( same => "More than once on a page: " + same.First() ) );
                faults.AddRange( shown.SelectMany( MenuFaults ) );
            }
        }
        Assert.True( placements.Select( place => place.Command ).Distinct().Count() > 300, "The pages showed too few commands" );

        faults.AddRange( IdentityFaults( placements ) );

        // Undo and Redo belong to the ink as they do to the text, so the page of annotations has them beside its tools (#439).
        var home = placements.Where( place => place.Tab == StudioRibbonTab.Home ).Select( place => place.Command ).Except( [ "undo", "redo" ] ).ToHashSet();
        faults.AddRange( placements
            .Where( place => place.Tab != StudioRibbonTab.Home && home.Contains( place.Command ) )
            .DistinctBy( place => ( place.Tab, place.Command ) )
            .Select( place => "Home has it too: " + place ) );
        Assert.True( faults.Count == 0, string.Join( '\n', faults.Distinct().Order( StringComparer.Ordinal ) ) );
        studio.CloseTestSession();
        return;

        // A menu says what its entry does in the words of its owner, such as "Choose file…" under the current EPUB. Only the action of a split
        // button, which the menu repeats, keeps the name of the button.
        static IEnumerable<string> MenuFaults( RibbonPlacement place )
        {
            MenuItem[] items = place.Control switch
            {
                SplitButton { Flyout: MenuFlyout menu } => [ .. menu.Items.OfType<MenuItem>() ],
                Button { Flyout: MenuFlyout menu } => [ .. menu.Items.OfType<MenuItem>() ],
                _ => []
            };
            return items
                .Where( item => item.Tag is string )
                .GroupBy( item => item.Tag )
                .Where( same => same.Count() > 1 )
                .Select( same => $"The menu of {place} starts {same.Key} twice" )
                .Concat( items.Where( item => Equals( item.Tag, place.Command ) && !Equals( item.Header, place.Name ) ).Select( item => $"The menu of {place} calls its action \"{item.Header}\"" ) );
        }
    }

    // #748, "change contextual controls accordingly". The rule of #746 holds for these tabs too: what they call a command is
    // what the pages of the Edit workspace call it, so "Replace image" cannot be another name of "Insert image".
    [ AvaloniaFact( DisplayName = "The tabs of a selected table, image, note and link name their commands as every other page does" ) ]
    public void ContextualTabsKeepCommandIdentity()
    {
        var studio = OpenContextRibbonBook();
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Plain paragraph", 1 );
        List<RibbonPlacement> placements = [ .. ShowEachRibbonTab( studio, WideRibbon ).SelectMany( tab => PlacementsOnPage( studio, WorkspaceKind.Edit, tab ).ToArray() ) ];
        foreach ( var ( marker, tab ) in new[]
        {
            ( "Cell", StudioRibbonTab.Table ), ( "Picture", StudioRibbonTab.Image ), ( "Note content", StudioRibbonTab.Footnote ), ( "Local link", StudioRibbonTab.Link )
        } )
        {
            code.CaretOffset = code.Text.IndexOf( marker, StringComparison.Ordinal ) + 1;
            Dispatcher.UIThread.RunJobs();
            SelectRibbonPage( studio, tab );
            Settle( studio );
            RibbonPlacement[] shown = [ .. PlacementsOnPage( studio, WorkspaceKind.Edit, tab ) ];
            Assert.NotEmpty( shown );
            placements.AddRange( shown );
        }
        string[] faults = [ .. IdentityFaults( placements ) ];
        Assert.True( faults.Length == 0, string.Join( '\n', faults ) );
        studio.CloseTestSession();
    }

    /// <summary>The commands with two names or pictures, and the names of two commands.</summary>
    private static IEnumerable<string> IdentityFaults( IReadOnlyCollection<RibbonPlacement> placements )
    {
        // A panel button says whether it shows or hides its panel.
        var named = placements.Where( place => !place.Command.StartsWith( "toggle-panel:", StringComparison.Ordinal ) ).ToArray();
        return Several( named, place => place.Command, place => place.Name, "names" )
            .Concat( Several( named, place => place.Name, place => place.Command, "commands" ) )
            .Concat( Several( placements.Where( place => place.Icon is not null ), place => place.Command, place => place.Icon!, "pictures" ) );

        static IEnumerable<string> Several<TKey, TValue>( IEnumerable<RibbonPlacement> places, Func<RibbonPlacement, TKey> by, Func<RibbonPlacement, TValue> value, string what ) =>
            places
                .GroupBy( by )
                .Where( same => same.Select( value ).Distinct().Count() > 1 )
                .Select( same => $"Several {what} for {same.Key}: " + string.Join( " · ", same.DistinctBy( value ) ) );
    }

    private static IEnumerable<RibbonPlacement> PlacementsOnPage( StudioWindow studio, WorkspaceKind kind, StudioRibbonTab tab )
    {
        var page = ( Visual ) ( ( TabItem ) studio.Ribbon.SelectedItem! ).Content!;
        return studio.Commands.SelectMany( command => command.Value
            .Where( control => control.IsEffectivelyVisible && control.GetVisualAncestors().Contains( page ) )
            .Select( control => new RibbonPlacement( kind,
                tab,
                command.Key,
                AutomationProperties.GetName( control ) ?? "",
                control.GetVisualDescendants().OfType<Path>().FirstOrDefault()?.Data,
                control ) ) );
    }

    // #746, "at 900 px move overflow to More once". The header and its More menu together have the tabs of the wide header, in its order.
    [ AvaloniaFact( DisplayName = "At 900 pixels every tab of every workspace is either in the header or in More, once" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void CompactHeaderHasEveryTabOnce()
    {
        var studio = OpenDemoDesign();
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            var wide = Tabs( WideRibbon );
            var compact = Tabs( CompactRibbon );
            Assert.True( wide.Header.Length > 0 && compact.Header.Length > 0, $"{kind} has no tabs" );
            Assert.Equal( wide.Header.Concat( wide.More ).Order( StringComparer.Ordinal ), compact.Header.Concat( compact.More ).Order( StringComparer.Ordinal ) );
            Assert.Equal( wide.Header.Where( compact.Header.Contains ), compact.Header );
            var headers = studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsEffectivelyVisible ).ToArray();
            Assert.All( headers,
                tab => Assert.True( tab.TranslatePoint( new( tab.Bounds.Width, 0 ), studio )!.Value.X <= CompactRibbon, $"{kind} cuts off {tab.Header}" ) );
            if ( kind is WorkspaceKind.Edit )
            {
                SaveCapture( studio, "win19-746-compact-header.png" );
            }
        }
        studio.CloseTestSession();
        return;

        ( string[] Header, string[] More ) Tabs( double width )
        {
            ResizeStudio( studio, width );
            Settle( studio );
            string[] header = [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => ( string ) tab.Header! ) ];
            if ( !studio.GetVisualDescendants().OfType<Button>().Any( button => AutomationProperties.GetName( button ) == ControlsText.MoreTabs && button.IsEffectivelyVisible ) )
                return ( header, [] );
            var more = OpenMoreTabs( studio );
            string[] hidden = [ .. more.Items.OfType<MenuItem>().Select( item => ( string ) item.Header! ) ];
            more.Hide();
            return ( header, hidden );
        }
    }

    // #746. Language, identifiers and a code point share a dialog with other fields. Their commands have names of their own, so each
    // of them opens that dialog at the field that it names. Closing the dialog leaves the book as it was.
    [ AvaloniaFact( DisplayName = "A command that names one field of a shared dialog opens the dialog at that field" ) ]
    public void SharedDialogsOpenAtTheNamedField()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Field</title></head><body><p>Before after</p></body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "after", 0 );
        var source = code.Text;
        OpensAt<MetadataDialog>( "metadata", EpubStructureText.MetadataTitle );
        OpensAt<MetadataDialog>( "metadata-language", EpubStructureText.MetadataLanguage );
        OpensAt<MetadataDialog>( "metadata-identifier", EpubStructureText.MetadataIdentifier );
        OpensAt<UnicodeInsertionDialog>( "insert-symbol", FormattingText.UnicodeSearch );
        OpensAt<UnicodeInsertionDialog>( "insert-code-point", FormattingText.UnicodeCodePoint );
        Assert.Equal( source, code.Text );
        studio.CloseTestSession();
        return;

        void OpensAt<T>( string command, string field ) where T : DialogView
        {
            var ( dialog, running ) = OpenViewDialog<T>( studio, command );
            WaitForUi( () => dialog.GetVisualDescendants().OfType<TextBox>().Any( box => box.IsFocused ) );
            var focused = dialog.GetVisualDescendants().OfType<TextBox>().Single( box => box.IsFocused );
            Assert.Equal( field, AutomationProperties.GetName( focused ) );
            dialog.Close();
            Pump( running );
        }
    }

    // #746, "verify split actions, keyboard focus, enabled state and shortcuts". Each split button is reached by the keyboard, says its shortcut
    // or why it is off, and opens its menu and returns to the button without running an action.
    [ AvaloniaFact( DisplayName = "Every split button opens its menu from the keyboard at 900 and 1680 pixels, keeps the focus on Escape and agrees with its command about being enabled" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void SplitButtonsWorkFromTheKeyboard()
    {
        var studio = OpenDemoDesign();
        HashSet<string> seen = [];
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            Execute( studio, WorkspaceCommand( kind ) );
            // The narrow window folds some groups into one button; the wide one then shows their split buttons.
            foreach ( var width in new[] { CompactRibbon, WideRibbon } )
            {
                foreach ( var tab in ShowEachRibbonTab( studio, width ) )
                {
                    foreach ( var place in PlacementsOnPage( studio, kind, tab ).Where( place => place.Control is SplitButton && seen.Add( place.Command ) ).ToArray() )
                    {
                        CheckSplit( place, ( SplitButton ) place.Control );
                    }
                }
            }
        }
        Assert.Superset( new HashSet<string>
        {
            "paste", "insert-table", "insert-page", "apply-drafts", "automation-add-text"
        }, seen );
        studio.CloseTestSession();
        return;

        void CheckSplit( RibbonPlacement place, SplitButton split )
        {
            var reason = studio.CommandUnavailable( place.Command );
            Assert.True( split.IsEffectivelyEnabled == reason is null, $"{place} is {( split.IsEffectivelyEnabled ? "on" : "off" )}: {reason}" );
            var tip = Assert.IsType<string>( ToolTip.GetTip( split ) );
            Assert.StartsWith( place.Name, tip, StringComparison.Ordinal );
            if ( reason is not null )
                return;
            var history = studio.Session.HistoryCount;
            Assert.True( split.Focus( NavigationMethod.Tab ), $"{place} cannot have the focus" );
            KeyStroke( studio, Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null );
            Dispatcher.UIThread.RunJobs();
            // Most buttons open a menu; a few open a form of their own.
            var opened = Assert.IsType<PopupFlyoutBase>( split.Flyout, exactMatch: false );
            Assert.True( opened.IsOpen, $"{place} did not open its menu" );
            var choices = ( opened as MenuFlyout )?.Items.OfType<MenuItem>().ToArray() ?? [];
            Assert.All( choices.Where( choice => choice.Tag is string ), choice => Assert.Equal( studio.CommandUnavailable( ( string ) choice.Tag! ) is null, choice.IsEnabled ) );
            var content = choices.FirstOrDefault() ?? ( opened as Flyout )?.Content as Visual;
            KeyStroke( TopLevel.GetTopLevel( content ) ?? studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            Dispatcher.UIThread.RunJobs();
            Assert.False( opened.IsOpen, $"{place} kept its menu open" );
            Assert.Same( split, studio.FocusManager.GetFocusedElement() );
            Assert.Equal( history, studio.Session.HistoryCount );
        }
    }
}
