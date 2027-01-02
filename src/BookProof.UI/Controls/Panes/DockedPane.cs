using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// A docked pane that lists what it reads from the open book (#599, #467). It reads only while it is shown, and again only when its
/// source has changed. The names of its controls start with the name of the pane.
/// </summary>
public abstract class DockedPane
{
    private readonly IPaneHost _host;
    private readonly INameScope _names;
    private readonly string _name;

    private bool _shown;
    private object? _asked;

    /// <summary>Whether the pane itself replaces the rows of a list, which is not a choice of the reader.</summary>
    private bool _replacing;

    protected DockedPane( IPaneHost host, INameScope names, string name )
    {
        ArgumentNullException.ThrowIfNull( host );
        ArgumentNullException.ThrowIfNull( names );
        ( _host, _names, _name ) = ( host, names, name );
        Content.AttachedToVisualTree += ( _, _ ) =>
        {
            _shown = true;
            Refresh();
        };
        Content.DetachedFromVisualTree += ( _, _ ) => _shown = false;
    }

    public StackPanel Content { get; } = new()
    {
        Classes = { StudioClasses.DialogForm }
    };

    /// <summary>What the pane is read from. The pane is read again as soon as this differs from what was read last.</summary>
    protected abstract object Source { get; }

    protected abstract Task ReadAsync();

    /// <summary>Runs at every refresh of a shown pane, also when its source is still the same.</summary>
    protected abstract void Follow();

    /// <summary>Follows the workspace, which refreshes the pane after every change. A pane that is not shown reads nothing.</summary>
    public void Refresh()
    {
        if ( !_shown )
            return;
        Follow();
        var source = Source;
        if ( source.Equals( _asked ) )
            return;
        _asked = source;
        _host.Events.Start( ReadAsync );
    }

    /// <summary>Reads the pane again although its source is the same, or as soon as it is shown.</summary>
    protected void ReadAgain()
    {
        _asked = null;
        Refresh();
    }

    protected T Named<T>( string name, T control ) where T : Control => RegisterControl( _names, _name + name, control );

    protected Button Action( string name, string label, Action run ) => PanelAction( _names, _name + name, label, run );

    protected static TextBlock Muted( string text )
    {
        var block = WrappedText( text );
        block.Classes.Add( StudioClasses.Muted );
        return block;
    }

    /// <summary>
    /// A list of the pane. <paramref name="chosen"/> runs when the reader chooses another row. A double click on a row does what
    /// <paramref name="open"/> does for the chosen row.
    /// </summary>
    protected ListBox Rows<T>( string name, double height, string label, Action? chosen, Action? open, Func<T, Control> row ) where T : class
    {
        var list = Named( name,
            new ListBox
            {
                MaxHeight = height,
                ItemTemplate = new FuncDataTemplate<T?>( ( item, _ ) => item is null ? new Panel() : row( item ) ),
                [ ScrollViewer.HorizontalScrollBarVisibilityProperty ] = ScrollBarVisibility.Disabled
            } );
        Describe( list, label );
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_replacing )
            {
                chosen?.Invoke();
            }
        };

        // A chosen row is shown in its list. The pane around it stays where the reader has it, unless the reader walks through the list.
        list.AddHandler( Control.RequestBringIntoViewEvent, ( _, args ) => args.Handled |= !list.IsKeyboardFocusWithin );
        list.DoubleTapped += ( _, args ) =>
        {
            if ( ( args.Source as Visual )?.FindAncestorOfType<ListBoxItem>( includeSelf: true ) is not null )
            {
                open?.Invoke();
            }
        };
        return list;
    }

    /// <summary>Replaces the rows of a list only when they differ, so an edit elsewhere in the book leaves its place and its focus.</summary>
    protected void Show<T>( ListBox list, T[] rows, int selected )
    {
        _replacing = true;
        try
        {
            using ListFocus keyboard = new( list );
            if ( !rows.SequenceEqual( list.Items.OfType<T>() ) )
            {
                list.ItemsSource = rows;
            }

            list.SelectedIndex = Math.Min( selected, rows.Length - 1 );
        }
        finally
        {
            _replacing = false;
        }
    }

    /// <summary>Offers a command for what is chosen in the pane; <paramref name="command"/> is null while nothing is.</summary>
    protected void Offer( Button button, string? command ) => button.IsEnabled = command is not null && _host.Available( command );

    protected void Start( string? command )
    {
        if ( command is not null )
        {
            _host.StartCommand( command );
        }
    }
}
