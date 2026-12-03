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

    /// <summary>A themed grid with a heading section; the caller places its list, details and actions in later rows.</summary>
    protected static Grid DialogContentGrid( string rows, IEnumerable<Control> heading )
    {
        var content = new Grid
        {
            RowDefinitions = StudioLayout.Rows( rows ),
            Classes = { "studio-dialog-content" }
        };
        var section = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        foreach ( var control in heading )
        {
            section.Children.Add( control );
        }

        content.Children.Add( section );
        return content;
    }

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
        DialogShell( heading, primary, new ScrollViewer
        {
            Classes = { "studio-dialog-scroll" },
            Content = fields
        }, secondary );

    /// <summary>
    /// The shared dialog shell around a preview: the same heading and actions, with the preview taking the space a resized
    /// dialog gives it instead of scrolling as a column of fields.
    /// </summary>
    protected DockPanel PreviewForm( IEnumerable<Control> heading, Button primary, Control preview, params Button[] secondary ) =>
        DialogShell( heading, primary, new Border
        {
            Classes = { "studio-dialog-preview" },
            Child = preview
        }, secondary );

    private DockPanel DialogShell( IEnumerable<Control> heading, Button primary, Control body, Button[] secondary )
    {
        var top = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        top.Children.AddRange( heading );
        var actions = StudioControls.Row( [ .. secondary, CancelButton(), primary ] );
        actions.Classes.Add( "studio-dialog-actions" );
        actions.Classes.Add( "studio-dialog-shell-actions" );
        var shell = new DockPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        // A dialog whose fields name themselves has no heading section and no gap for one.
        if ( top.Children.Count > 0 )
        {
            shell.Children.Add( Docked( top, Avalonia.Controls.Dock.Top ) );
        }

        shell.Children.Add( Docked( actions, Avalonia.Controls.Dock.Bottom ) );
        shell.Children.Add( body );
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

        row.Children.Add( Label( left, leftControl ) );
        StudioControls.Place( row, Label( right, rightControl ), 0, 1 );
        return row;
    }
}
