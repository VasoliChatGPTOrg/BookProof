using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace BookProof.App;

internal sealed record CommandMatch( string Id, string Title, string Category, string? Shortcut, string? DisabledReason );

internal sealed class CommandPaletteWindow:StudioDialog
{
    internal TextBox Query
    {
        get;
    }
    internal ListBox Results
    {
        get;
    }
    private readonly TextBlock _hint;
    internal CommandPaletteWindow( Func<string, IReadOnlyList<CommandMatch>> search )
    {
        Title = "Search commands";
        Width = 640;
        Height = 480;
        MinWidth = 420;
        MinHeight = 300;

        Query = Register( "CommandQuery", new TextBox
        {
            PlaceholderText = "Search by command, panel or style…",
            MinHeight = 36
        } );
        AutomationProperties.SetName( Query, "Search commands" );
        Results = Register( "CommandResults", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<CommandMatch>( BuildCommandRow )
        } );
        AutomationProperties.SetName( Results, "Matching commands" );
        _hint = Register( "CommandHint", new TextBlock
        {
            Text = "Enter runs the selected command · Esc closes",
            Classes =
            {
                "studio-muted"
            },
            TextWrapping = TextWrapping.Wrap
        } );
        var root = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            RowSpacing = 10,
            Margin = new Thickness( 16 )
        };
        root.Children.Add( Query );
        StudioControls.Place( root, Results, 1 );
        StudioControls.Place( root, _hint, 2 );
        Content = root;
        void Refresh( )
        {
            Results.ItemsSource = search( Query.Text ?? "" );
            Results.SelectedIndex = Results.ItemCount > 0 ? 0:- 1;
            _hint.Text = Results.ItemCount == 0 ? "No matching commands":"Enter runs the selected command · Esc closes";
        }
        Query.TextChanged += ( _, _ )=>Refresh( );
        KeyDown += ( _, e )=>
        {
            if ( e.Key == Key.Escape )
            {
                e.Handled = true;
                Close( );
            }
            else if ( e.Key == Key.Enter )
            {
                e.Handled = true;
                Choose( );
            }
            else if ( Query.IsKeyboardFocusWithin && e.Key is Key.Down or Key.Up )
            {
                e.Handled = true;
                Results.Focus( );
                Results.SelectedIndex = Math.Clamp( Results.SelectedIndex + ( e.Key == Key.Down ? 1:- 1 ), 0, Math.Max( 0, Results.ItemCount - 1 ) );
            }
        };
        Results.DoubleTapped += ( _, _ )=>Choose( );
        Opened += ( _, _ )=>
        {
            Query.Focus( );
            Query.SelectAll( );
        };
        Refresh( );
    }
    private void Choose( )
    {
        if ( Results.SelectedItem is not CommandMatch command )
            return;
        if ( command.DisabledReason is { } reason )
        {
            _hint.Text = reason;
            return;
        }
        Close( command.Id );
    }
    private static Control BuildCommandRow( CommandMatch? command, INameScope _ )
    {
        if ( command == null )
            return new TextBlock( );
        var row = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Margin = new Thickness( 8, 6 ),
            Opacity = command.DisabledReason == null ? 1:.55
        };
        var title = new TextBlock
        {
            Text = command.Title,
            FontWeight = FontWeight.SemiBold
        };
        var description = new TextBlock
        {
            Text = command.DisabledReason ?? command.Category,
            Classes =
            {
                "studio-muted"
            },
            TextWrapping = TextWrapping.Wrap
        };
        row.Children.Add( new StackPanel
        {
            Spacing = 3,
            Children =
            {
                title, description
            }
        } );
        var shortcut = new TextBlock
        {
            Text = command.Shortcut ?? "",
            Classes =
            {
                "studio-muted"
            },
            Margin = new Thickness( 12, 0, 0, 0 ),
            VerticalAlignment = VerticalAlignment.Center
        };
        Place( row, shortcut, 0, 1 );
        return row;
    }
}
