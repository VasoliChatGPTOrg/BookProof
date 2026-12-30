using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>One choice of a dialog list: a value under the label the user reads.</summary>
public sealed record DialogOption<T>( T Value, string Label )
{
    public override string ToString() => Label;
}

/// <summary>
/// Builds the parts every dialog shares: named fields, the Cancel and primary actions and the dialog shells. One instance
/// belongs to one dialog. It keeps the names that dialog registers and closes it through <paramref name="close"/>, so the
/// same parts serve a window of the application and a <see cref="DialogView"/> that a module owns. A window that shows
/// a view passes the view's <paramref name="names"/>, so both find the same controls.
/// </summary>
public sealed class DialogForms( Action<object?> close, NameScope? names = null )
{
    /// <summary>The names of the dialog's registered controls; the dialog, and the window that shows it, find controls by them.</summary>
    public NameScope Names { get; } = names ?? new();

    /// <summary>Names a control of the dialog. A text has a name because the dialog changes it, so a screen reader speaks the new text (#709).</summary>
    public T Register<T>( string name, T control, string? label = null ) where T : Control
    {
        control.Name = name;
        Names.Register( name, control );
        if ( control is TextBlock message )
        {
            Announced( message );
        }

        if ( label is not null )
        {
            AutomationProperties.SetName( control, label );
        }

        return control;
    }

    /// <summary>The heading at the top of a dialog; large headings introduce forms with several sections.</summary>
    public static TextBlock DialogTitle( string text, bool large = false ) => AsHeading( new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Classes = { large ? StudioClasses.DialogTitleLarge : StudioClasses.DialogTitle }
    }, 1 );

    public Button CancelButton()
    {
        var button = new Button
        {
            Content = ControlsText.Cancel,
            IsCancel = true
        };
        button.Click += ( _, _ ) => close( null );
        return button;
    }

    public TextBox TextField( string name, string value, string label ) => Register( name, new TextBox
    {
        Text = value
    }, label );

    public ComboBox ChoiceField<T>( string name, DialogOption<T>[] options, T current, string label ) => Register( name,
        new ComboBox
        {
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault( option => EqualityComparer<T>.Default.Equals( option.Value, current ) ) ?? options.FirstOrDefault(),
            IsEnabled = options.Length > 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        },
        label );

    /// <summary>The default button, which closes the dialog with the result that <paramref name="result"/> produces.</summary>
    public Button PrimaryButton( string label, Func<object?> result )
    {
        var button = new Button
        {
            Content = label,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        button.Click += ( _, _ ) => close( result() );
        return button;
    }

    /// <summary>
    /// The shared dialog shell: the heading section at the top, Cancel and the primary button at the bottom right and the
    /// fields scrolling between them inside the same side insets.
    /// </summary>
    public DockPanel ScrollingForm( IEnumerable<Control> heading, Button primary, Control fields, params Button[] secondary ) =>
        DialogShell( heading, new ScrollViewer
        {
            Classes = { StudioClasses.DialogScroll },
            Content = fields
        }, [ .. secondary, CancelButton(), primary ] );

    /// <summary>
    /// The shared dialog shell around a preview: the same heading and actions, with the preview taking the space a resized
    /// dialog gives it instead of scrolling as a column of fields.
    /// </summary>
    public DockPanel PreviewForm( IEnumerable<Control> heading, Button primary, Control preview, params Button[] secondary ) =>
        DialogShell( heading, PreviewBody( preview ), [ .. secondary, CancelButton(), primary ] );

    /// <summary>
    /// The shared dialog shell for a dialog whose choices are not Cancel and one primary action, such as a notice, a
    /// progress report or a three-way decision: the same heading and insets, with exactly <paramref name="actions"/> at
    /// the bottom right in the order given. <paramref name="preview"/> takes the remaining space when there is one.
    /// </summary>
    public static DockPanel ChoiceForm( IEnumerable<Control> heading, Control? preview, params Button[] actions ) =>
        DialogShell( heading, preview is null ? null : PreviewBody( preview ), actions );

    private static Border PreviewBody( Control preview ) => new()
    {
        Classes = { StudioClasses.DialogPreview },
        Child = preview
    };

    private static DockPanel DialogShell( IEnumerable<Control> heading, Control? body, Button[] buttons )
    {
        var top = new StackPanel
        {
            Classes = { StudioClasses.DialogPanel }
        };
        top.Children.AddRange( heading );
        // The buttons stand at the right edge and take more lines where the dialog is too narrow for them (#573).
        var actions = WrappingRow( buttons );
        actions.ItemsAlignment = WrapPanelItemsAlignment.End;
        actions.Classes.Add( StudioClasses.DialogActions );
        actions.Classes.Add( StudioClasses.DialogShellActions );
        var shell = new DockPanel
        {
            Classes = { StudioClasses.DialogPanel }
        };
        shell.Children.Add( Docked( actions, Dock.Bottom ) );
        // A dialog whose fields name themselves has no heading section and no gap for one. Without a body the heading is the content, fills the
        // space above the actions and scrolls where a small screen leaves it too little (#573).
        shell.Children.Add( body switch
        {
            null => new OverflowScroll
            {
                Content = top
            },
            _ when top.Children.Count == 0 => body,
            _ => new DialogSections( top, body )
        } );
        return shell;
    }

    /// <summary>A column of labels and fields for the scrolling part of the shared shell.</summary>
    public static StackPanel FormFields( params Control[] fields )
    {
        var form = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        form.Children.AddRange( fields );
        return form;
    }

    /// <summary>A named list whose rows wrap inside its width, so a long row is never cut off or scrolled sideways.</summary>
    public ListBox WrappedList( string name, string label ) => Register( name,
        new ListBox
        {
            ItemTemplate = new FuncDataTemplate<object?>( ( option, _ ) => WrappedText( option?.ToString() ?? "" ) ),
            [ ScrollViewer.HorizontalScrollBarVisibilityProperty ] = ScrollBarVisibility.Disabled
        },
        label );

    /// <summary>
    /// Panes side by side, each under its heading; <paramref name="columns"/> names the layout metric of the column widths
    /// and <paramref name="style"/> the class that spaces them. A list scrolls by itself, and a pane of fields does here: in a language with
    /// long texts it can be higher than the dialog leaves it beside the list (#521).
    /// </summary>
    public static Grid HeadedPanes( string columns, string style, params ( string Heading, Control Pane )[] panes )
    {
        var grid = new DialogPanes( columns,
            StackedPanes.ListsThenFields,
            [ .. panes.Select( pane => ( ( Control? ) AsHeading( Text( pane.Heading, StudioClasses.Strong ), 2 ), Scrolled( pane.Pane ) ) ) ] );
        grid.Classes.Add( style );
        return grid;

        static Control Scrolled( Control pane ) => pane is not StackPanel fields ? pane : new OverflowScroll
        {
            Content = fields
        };
    }

    /// <summary>A named button that runs <paramref name="action"/> inside the dialog.</summary>
    public Button ActionButton( string name, string label, Action action )
    {
        var button = Register( name, new Button
        {
            Content = label
        }, label );
        button.Click += ( _, _ ) => action();
        return button;
    }

    /// <summary>Places a control at one edge of a dialog's dock panel.</summary>
    public static Control Docked( Control control, Dock dock )
    {
        DockPanel.SetDock( control, dock );
        return control;
    }

    public static Control Pair( string left, Control leftControl, string right, Control rightControl )
    {
        var row = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.DialogPair }
        };

        row.Children.Add( Field( left, leftControl ) );
        Place( row, Field( right, rightControl ), 0, 1 );
        return row;
    }

    /// <summary>One field under its label, as wide as the form and labeled as the fields of a pair are.</summary>
    public static Control Field( string label, Control field )
    {
        NameField( field, label );
        return new StackPanel
        {
            Classes = { StudioClasses.DialogPairField },
            Children = { WrappedText( label ), field }
        };
    }
}
