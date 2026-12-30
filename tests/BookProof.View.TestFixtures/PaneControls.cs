using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>
/// The controls of a docked pane (#599, #467), whose names start with the name of the pane. A step that changes the pane waits with
/// <paramref name="settle"/> for the work it starts. The module tests use it in a window of the pane, the GUI suite in the workspace.
/// </summary>
public class PaneControls( Func<string, Control?> find, string name, Func<Task> settle )
{
    public T Find<T>( string control ) where T : Control => find( name + control ) as T ?? throw new InvalidOperationException( name + control );

    public string? Text( string control ) => Find<TextBlock>( control ).Text;

    public bool Visible( string control ) => Find<Control>( control ).IsEffectivelyVisible;

    public bool Enabled( string button ) => Find<Button>( button ).IsEnabled;

    /// <summary>The rows as a reader sees them, without the marks that keep a text apart from an interface of the other direction (#521).</summary>
    public string[] Rows( string list ) => [ .. Find<ListBox>( list ).Items.Select( item => item!.ToString()!.Replace( "\u2068", "" ).Replace( "\u2069", "" ) ) ];

    public string? Chosen( string list ) => Find<ListBox>( list ).SelectedItem?.ToString();

    /// <summary>Chooses the first row of a list that starts with <paramref name="start"/>.</summary>
    public Task ChooseAsync( string list, string start )
    {
        var rows = Rows( list );
        var index = Array.FindIndex( rows, row => row.StartsWith( start, StringComparison.Ordinal ) );
        if ( index < 0 )
        {
            throw new InvalidOperationException( $"{list} has no row {start}: {string.Join( "; ", rows )}" );
        }

        Find<ListBox>( list ).SelectedIndex = index;
        return settle();
    }

    public Task PressAsync( string button )
    {
        Find<Button>( button ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        return settle();
    }
}
