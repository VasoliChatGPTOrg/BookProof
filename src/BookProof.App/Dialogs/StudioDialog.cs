using Avalonia.Automation;

namespace Vipl.BookProof.App.Dialogs;

internal class StudioDialog : Window
{
    protected sealed record DialogOption<T>( T Value, string Label )
    {
        public override string ToString() => Label;
    }

    private readonly NameScope _names = new();

    internal StudioDialog()
    {
        NameScope.SetNameScope( this, _names );
        Classes.Add( "studio" );
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // A dialog that owns background work implements IDisposable; closing is where it is released.
        Closed += ( _, _ ) => ( this as IDisposable )?.Dispose();
    }

    /// <summary>The entry point for asynchronous work that an event of this dialog starts; the owner window reports a failure.</summary>
    protected EventWork Events => field ??= new( ReportEventFailure );

    private void ReportEventFailure( Exception error )
    {
        if ( Owner is StudioWindow owner )
        {
            owner.ReportEventFailure( error );
            return;
        }

        // Without a studio owner there is no status line; the dispatcher receives the failure as from an async handler.
        Avalonia.Threading.Dispatcher.UIThread.Post( () => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw( error ) );
    }

    protected T Register<T>( string name, T control, string? label = null ) where T : Control
    {
        control.Name = name;
        _names.Register( name, control );
        if ( label is not null )
        {
            AutomationProperties.SetName( control, label );
        }

        return control;
    }

    /// <summary>The heading at the top of a dialog; large headings introduce forms with several sections.</summary>
    protected static TextBlock DialogTitle( string text, bool large = false ) => new()
    {
        Text = text,
        Classes = { large ? "studio-dialog-title-large" : "studio-dialog-title" }
    };

    protected Button CancelButton()
    {
        var button = new Button
        {
            Content = UiText.Cancel,
            IsCancel = true
        };
        button.Click += ( _, _ ) => Close();
        return button;
    }

    protected TextBox TextField( string name, string value, string label ) => Register( name, new TextBox
    {
        Text = value
    }, label );

    protected ComboBox ChoiceField<T>( string name, DialogOption<T>[] options, T current, string label ) => Register( name,
        new ComboBox
        {
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault( option => EqualityComparer<T>.Default.Equals( option.Value, current ) ) ?? options[ 0 ],
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        },
        label );

    /// <summary>The default button, which closes the dialog with the result that <paramref name="result"/> produces.</summary>
    protected Button PrimaryButton( string label, Func<object?> result )
    {
        var button = new Button
        {
            Content = label,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        button.Click += ( _, _ ) => Close( result() );
        return button;
    }

    /// <summary>
    /// The shared dialog shell: the heading section at the top, Cancel and the primary button at the bottom right and the
    /// fields scrolling between them inside the same side insets.
    /// </summary>
    protected DockPanel ScrollingForm( IEnumerable<Control> heading, Button primary, Control fields, params Button[] secondary ) =>
        DialogShell( heading, new ScrollViewer
        {
            Classes = { "studio-dialog-scroll" },
            Content = fields
        }, [ .. secondary, CancelButton(), primary ] );

    /// <summary>
    /// The shared dialog shell around a preview: the same heading and actions, with the preview taking the space a resized
    /// dialog gives it instead of scrolling as a column of fields.
    /// </summary>
    protected DockPanel PreviewForm( IEnumerable<Control> heading, Button primary, Control preview, params Button[] secondary ) =>
        DialogShell( heading, PreviewBody( preview ), [ .. secondary, CancelButton(), primary ] );

    /// <summary>
    /// The shared dialog shell for a dialog whose choices are not Cancel and one primary action, such as a notice, a
    /// progress report or a three-way decision: the same heading and insets, with exactly <paramref name="actions"/> at
    /// the bottom right in the order given. <paramref name="preview"/> takes the remaining space when there is one.
    /// </summary>
    protected static DockPanel ChoiceForm( IEnumerable<Control> heading, Control? preview, params Button[] actions ) =>
        DialogShell( heading, preview is null ? null : PreviewBody( preview ), actions );

    private static Border PreviewBody( Control preview ) => new()
    {
        Classes = { "studio-dialog-preview" },
        Child = preview
    };

    private static DockPanel DialogShell( IEnumerable<Control> heading, Control? body, Button[] buttons )
    {
        var top = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        top.Children.AddRange( heading );
        var actions = StudioControls.Row( buttons );
        actions.Classes.Add( "studio-dialog-actions" );
        actions.Classes.Add( "studio-dialog-shell-actions" );
        var shell = new DockPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        shell.Children.Add( Docked( actions, Avalonia.Controls.Dock.Bottom ) );
        // A dialog whose fields name themselves has no heading section and no gap for one.
        if ( top.Children.Count > 0 && body is not null )
        {
            shell.Children.Add( Docked( top, Avalonia.Controls.Dock.Top ) );
        }

        // Without a body the heading is the content and fills the space above the actions.
        shell.Children.Add( body ?? top );
        return shell;
    }

    /// <summary>A column of labels and fields for the scrolling part of the shared shell.</summary>
    protected static StackPanel FormFields( params Control[] fields )
    {
        var form = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        form.Children.AddRange( fields );
        return form;
    }

    /// <summary>A named list whose rows wrap inside its width, so a long row is never cut off or scrolled sideways.</summary>
    protected ListBox WrappedList( string name, string label ) => Register( name,
        new ListBox
        {
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<object?>( ( option, _ ) => StudioControls.WrappedText( option?.ToString() ?? "" ) ),
            [ ScrollViewer.HorizontalScrollBarVisibilityProperty ] = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        },
        label );

    /// <summary>
    /// Panes side by side, each under its heading; <paramref name="columns"/> names the layout metric of the column widths
    /// and <paramref name="style"/> the class that spaces them.
    /// </summary>
    protected static Grid HeadedPanes( string columns, string style, params ( string Heading, Control Pane )[] panes )
    {
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( columns ),
            RowDefinitions = new( "Auto,*" ),
            Classes = { style }
        };
        for ( var column = 0; column < panes.Length; column ++ )
        {
            Place( grid, StudioControls.Text( panes[ column ].Heading, "strong" ), column );
            Place( grid, panes[ column ].Pane, column, 1 );
        }

        return grid;
    }

    /// <summary>Adds a control to a cell of a dialog's grid.</summary>
    protected static void Place( Grid grid, Control control, int column, int row = 0 )
    {
        Grid.SetColumn( control, column );
        Grid.SetRow( control, row );
        grid.Children.Add( control );
    }

    /// <summary>A named button that runs <paramref name="action"/> inside the dialog.</summary>
    protected Button ActionButton( string name, string label, Action action )
    {
        var button = Register( name, new Button
        {
            Content = label
        }, label );
        button.Click += ( _, _ ) => action();
        return button;
    }

    /// <summary>Places a control at one edge of a dialog's dock panel.</summary>
    protected static Control Docked( Control control, Avalonia.Controls.Dock dock )
    {
        DockPanel.SetDock( control, dock );
        return control;
    }

    protected static Control Pair( string left, Control leftControl, string right, Control rightControl )
    {
        var row = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { "studio-dialog-pair" }
        };

        row.Children.Add( Label( left, leftControl ) );
        StudioControls.Place( row, Label( right, rightControl ), 0, 1 );
        return row;

        Control Label( string text, Control field )
        {
            StudioControls.NameField( field, text );
            return new StackPanel
            {
                Classes = { "studio-dialog-pair-field" },
                Children =
                {
                    new TextBlock
                    {
                        Text = text
                    },
                    field
                }
            };
        }
    }
}
