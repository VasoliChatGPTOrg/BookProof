using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Vipl.BookProof.UI.Controls;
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
        menu.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Same( own, anchor.ContextMenu );
        Assert.Same( menu, owner.ContextMenu );
        window.Close();
    }
}
