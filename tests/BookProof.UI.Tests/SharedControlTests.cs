using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.UI.Tests;

// #677 and #649. The shared package owns how a part of a panel is filled and how a menu opens at another control.
public sealed class SharedControlTests
{
    // #63: the tree and the cascade of the Inspector cost more than a key in a long book, so a hidden part waits. It has to show the
    // newest place as soon as the reader opens it, and nothing of a selection that is gone.
    [ AvaloniaFact( DisplayName = "A hidden part of a panel waits with its newest request until it is shown" ) ]
    public void FillsShownContent()
    {
        TextBlock part = new();
        ShownContent content = new( part );
        List<string> filled = [];
        content.Show( () => filled.Add( "first" ) );
        content.Show( () => filled.Add( "second" ) );
        Assert.Empty( filled );

        Window window = new()
        {
            Content = part
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( [ "second" ], filled );
        content.Show( () => filled.Add( "third" ) );
        Assert.Equal( [ "second", "third" ], filled );

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        content.Show( () => filled.Add( "fourth" ) );
        content.Forget();
        window.Content = part;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( [ "second", "third" ], filled );
        window.Close();
    }

    // #63: Avalonia opens a context menu only at a control that it belongs to and throws otherwise, so a click on the options of a docked
    // panel ended the program.
    [ AvaloniaFact( DisplayName = "A context menu opens at another control, reads its state first and gives the control its own menu back" ) ]
    public void OpensMenuAtAnotherControl()
    {
        // A menu opens in the overlay layer of a templated window.
        Application.Current!.Styles.Insert( 0, new FluentTheme() );
        ContextMenu menu = new()
        {
            Items = { new MenuItem() }
        };
        ContextMenu own = new();
        Border owner = new()
        {
            ContextMenu = menu
        };
        Border anchor = new()
        {
            ContextMenu = own
        };
        Window window = new()
        {
            Content = new StackPanel
            {
                Children = { owner, anchor }
            }
        };
        var read = 0;
        menu.Opening += ( _, _ ) => read ++;
        window.Show();
        StudioControls.OpenMenu( menu, anchor );
        StudioControls.OpenMenu( menu, anchor );
        Assert.True( menu.IsOpen && read == 1, $"The menu is open: {menu.IsOpen}, and read its state {read} times" );
        // #709: the saved searches list themselves in a new menu each time, also while an earlier one is open.
        ContextMenu next = new();
        StudioControls.OpenMenu( next, anchor );
        Assert.True( next.IsOpen && !menu.IsOpen, $"The next menu is open: {next.IsOpen}, and the earlier one: {menu.IsOpen}" );
        next.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Same( own, anchor.ContextMenu );
        Assert.Same( menu, owner.ContextMenu );
        window.Close();
    }

    // #63: a Viewbox shows its content in an inner control, which the framework styles but never tells that it has left the window. Those styles
    // listened to the classes of the window, so the icons and scroll bars of every replaced page stayed in memory, and with them the page and its book.
    [ AvaloniaFact( DisplayName = "A Viewbox that leaves its window gives up the styles inside it and takes them again when it returns" ) ]
    public void RemovedViewboxReleasesStyles()
    {
        const double styled = 0.5;
        RemovedViewboxes.ReleaseStyles();
        Viewbox icon = new()
        {
            Child = new Border()
        };
        Window window = new()
        {
            Classes = { StudioClasses.Studio },
            Content = icon,
            Styles =
            {
                new Style( selector => selector.OfType<Window>().Class( StudioClasses.Studio ).Descendant().Is<Control>() )
                {
                    Setters = { new Setter( Visual.OpacityProperty, styled ) }
                }
            }
        };
        window.Show();
        var inner = Assert.Single( icon.GetVisualChildren() );
        Assert.Equal( styled, inner.Opacity );

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( 1, inner.Opacity );

        window.Content = icon;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( styled, inner.Opacity );
        window.Close();
    }

    // #573, criterion 2 (nothing is cut off): the list of a workspace's own tabs had no height on a phone. It asks for its own height where the dialog
    // scrolls, also while it is empty, and takes whatever height a larger one has.
    [ AvaloniaFact( DisplayName = "A list among other fields asks for a height of its own and fills a larger one" ) ]
    public void FramedListKeepsItsHeight()
    {
        // #675. A new layout metric must invalidate the previous measurement even in the same scrolling area.
        ListFrame list = new( "", new ListBox() )
        {
            AskedHeight = 60
        };
        list.Measure( Size.Infinity );
        Assert.Equal( 60, list.DesiredSize.Height );
        list.AskedHeight = 90;
        list.Measure( Size.Infinity );
        Assert.Equal( 90, list.DesiredSize.Height );
        list.Measure( new( 200, 300 ) );
        list.Arrange( new( 0, 0, 200, 300 ) );
        Assert.Equal( 300, list.Child!.Bounds.Height );
    }

    // #521, "Avoid clipping, overlapping or inaccessible controls in long translations", and #709, "unclipped localized labels": beside a label of one long word a value of
    // the Inspector lost its end, "Inherited" in Russian among them, although the panel had a line to spare. A list of fonts is longer than any row, so it is still cut.
    [ AvaloniaFact( DisplayName = "The row of a property wraps its label and then moves a text under it before it cuts the text" ) ]
    public void PropertyRowKeepsItsTextWhole()
    {
        const string label = "Space before the paragraph";
        const string word = "paragraph";
        const string value = "Inherited";
        var text = StudioControls.TextWidth( value );
        Assert.Equal( ( false, 1 ), Placed( StudioControls.TextWidth( label ) + text ) );
        Assert.False( Placed( StudioControls.TextWidth( word ) + text ).Under );
        Assert.True( Placed( StudioControls.TextWidth( word ) + text - 1 ).Under );
        Assert.True( Placed( text ).Under );
        Assert.False( Placed( text - 1, whole: false ).Under );
        return;

        ( bool Under, int Lines ) Placed( double width, bool whole = true )
        {
            TextBlock shown = new()
            {
                Text = value
            };
            var field = ( Border ) StudioControls.InspectorField( label, shown );
            field.Width = width;
            Window window = new()
            {
                Content = field
            };
            window.Show();
            var caption = field.GetVisualDescendants().OfType<TextBlock>().First();
            var under = shown.Bounds.Y >= caption.Bounds.Bottom;
            Assert.Equal( whole, shown.Bounds.Width >= text );
            // The layout rounds places to whole pixels.
            Assert.InRange( shown.Bounds.Right, width - 1, width + 1 );
            Assert.True( caption.Bounds.Width > 0 && ( under || caption.Bounds.Right <= shown.Bounds.X ) );
            window.Close();
            return ( under, caption.TextLayout.TextLines.Count );
        }
    }

    // V18 (#709, docs/design/workspaces-v18/BookProof-v18.html, "Unlink"): a confirmation marks the action it asks about, as every other dialog does. Enter must
    // not choose it by itself: some confirmations discard a draft or remove a source.
    [ AvaloniaFact( DisplayName = "A confirmation marks the action it asks about, keeps it last and does not choose it with Enter" ) ]
    public void ConfirmationMarksItsAction()
    {
        ConfirmationDialog dialog = new( "Test", StudioClasses.ConfirmChangesDialog, "Title", "Message", ( "Remove", ConfirmationChoice.Discard ), ( "Keep both", ConfirmationChoice.Save ) );
        var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToArray();
        Assert.Equal( "Remove", Assert.Single( buttons, button => button.Classes.Contains( StudioClasses.Primary ) ).Content );
        Assert.Equal( "Remove", buttons[ ^ 1 ].Content );
        Assert.DoesNotContain( buttons, button => button.IsDefault );
        Assert.Single( buttons, button => button.IsCancel );
    }

    // #709, "keyboard-only operation": Avalonia runs a split button when Enter or Space is released. Enter that opens a folded ribbon group, or closes a dialog above
    // the button, is pressed elsewhere and released on it, which ran the command: opening the automation rules by keyboard also opened their dialog.
    [ AvaloniaTheory( DisplayName = "A split button runs its command for a key pressed on it and not for one that was pressed elsewhere" ) ]
    [ InlineData( Key.Enter ) ]
    [ InlineData( Key.Space ) ]
    public void SplitCommandNeedsItsOwnKey( Key key )
    {
        // Only a templated button takes the focus.
        Application.Current!.Styles.Insert( 0, new FluentTheme() );
        var button = StudioControls.SplitCommand( "paste", "Paste", new MenuFlyout() );
        TextBox other = new();
        Window window = new()
        {
            Content = new StackPanel
            {
                Children = { button, other }
            }
        };
        var runs = 0;
        button.Click += ( _, _ ) => runs ++;
        window.Show();
        Assert.True( button.Focus() );
        Send( InputElement.KeyUpEvent );
        Assert.Equal( 0, runs );

        Send( InputElement.KeyDownEvent );
        Send( InputElement.KeyUpEvent );
        Assert.Equal( 1, runs );

        Send( InputElement.KeyDownEvent );
        Assert.True( other.Focus() && button.Focus() );
        Send( InputElement.KeyUpEvent );
        Assert.Equal( 1, runs );
        window.Close();
        return;

        void Send( RoutedEvent phase ) => button.RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = phase,
            Key = key
        } );
    }
}
