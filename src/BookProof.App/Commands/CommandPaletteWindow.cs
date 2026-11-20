using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;

namespace BookProof.App.Commands;

internal sealed record CommandMatch( string Id, string Title, string Category, string? Shortcut, string? DisabledReason, string? Icon = null );

internal sealed class CommandPaletteWindow : StudioDialog
{
    internal TextBox Query { get; }
    internal ListBox Results { get; }

    private readonly TextBlock _hint;

    internal CommandPaletteWindow( Func<string, IReadOnlyList<CommandMatch>> search )
    {
        Classes.Add( "studio-command-palette-window" );
        Title = UiText.SearchCommands2;

        Query = Register( "CommandQuery", new TextBox
        {
            PlaceholderText = UiText.SearchByCommandPanelOrStyle,
            Classes = { "studio-command-palette-query" }
        } );
        AutomationProperties.SetName( Query, UiText.SearchCommands2 );
        Results = Register( "CommandResults", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<CommandMatch>( BuildCommandRow )
        } );
        AutomationProperties.SetName( Results, UiText.MatchingCommands );
        _hint = Register( "CommandHint", new TextBlock
        {
            Text = UiText.EnterRunsTheSelectedCommandEscCloses,
            Classes = { "studio-muted" },
            TextWrapping = TextWrapping.Wrap
        } );
        var root = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Classes = { "studio-command-palette-layout" }
        };
        root.Children.Add( Query );
        StudioControls.Place( root, Results, 1 );
        StudioControls.Place( root, _hint, 2 );
        Content = root;
        void Refresh()
        {
            Results.ItemsSource = search( Query.Text ?? "" );
            Results.SelectedIndex = Results.ItemCount > 0 ? 0 : - 1;
            _hint.Text = Results.ItemCount == 0 ? UiText.NoMatchingCommands : UiText.EnterRunsTheSelectedCommandEscCloses;
        }
        Query.TextChanged += ( _, _ ) => Refresh();
        KeyDown += ( _, e ) =>
        {
            if ( e.Key == Key.Escape )
            {
                e.Handled = true;
                Close();
            }
            else if ( e.Key == Key.Enter )
            {
                e.Handled = true;
                Choose();
            }
            else if ( Query.IsKeyboardFocusWithin && e.Key is Key.Down or Key.Up )
            {
                e.Handled = true;
                Results.Focus();
                Results.SelectedIndex = Math.Clamp( Results.SelectedIndex + ( e.Key == Key.Down ? 1 : - 1 ), 0, Math.Max( 0, Results.ItemCount - 1 ) );
            }
        };
        Results.DoubleTapped += ( _, _ ) => Choose();
        Opened += ( _, _ ) =>
        {
            Query.Focus();
            Query.SelectAll();
        };
        Refresh();
    }

    private void Choose()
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
        if ( command is null )
            return new TextBlock();
        var row = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" ),
            Classes = { "studio-command-palette-row" }
        };
        var icon = command.Icon is { } id ? Glyph( id ) : new Viewbox();
        icon.Classes.Add( "studio-command-palette-icon" );
        row.Children.Add( icon );
        row.Classes.Set( "studio-command-unavailable", command.DisabledReason is not null );
        var title = new TextBlock
        {
            Text = command.Title,
            FontWeight = FontWeight.SemiBold
        };
        var description = new TextBlock
        {
            Text = command.DisabledReason ?? command.Category,
            Classes = { "studio-muted" },
            TextWrapping = TextWrapping.Wrap
        };
        Place( row, new StackPanel
        {
            Classes = { "studio-command-palette-text" },
            Children = { title, description }
        }, 0, 1 );
        var shortcut = new TextBlock
        {
            Text = command.Shortcut ?? "",
            Classes = { "studio-muted", "studio-command-palette-shortcut" },
            VerticalAlignment = VerticalAlignment.Center
        };
        Place( row, shortcut, 0, 2 );
        return row;
    }
}
