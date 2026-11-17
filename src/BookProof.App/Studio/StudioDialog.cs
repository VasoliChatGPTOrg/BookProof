using Avalonia.Automation;
using Avalonia.Controls;

namespace BookProof.App;

internal class StudioDialog:Window
{
    private readonly NameScope _names = new( );

    internal StudioDialog( )
    {
        NameScope.SetNameScope( this, _names );
        Classes.Add( "studio" );
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }

    protected T Register<T>( string name, T control, string? label = null ) where T:Control
    {
        control.Name = name;
        _names.Register( name, control );
        if ( label != null )
        {
            AutomationProperties.SetName( control, label );
        }

        return control;
    }

    protected Button CancelButton( )
    {
        var button = new Button
        {
            Content = "Cancel",
            IsCancel = true
        };
        button.Click += ( _, _ )=>Close( );
        return button;
    }

    protected static Control Pair( string left, Control leftControl, string right, Control rightControl,
        double columnSpacing = 18, double labelSpacing = 5 )
    {
        var row = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            ColumnSpacing = columnSpacing
        };
        Control Label( string text, Control field )=>new StackPanel
        {
            Spacing = labelSpacing,
            Children =
            {
                new TextBlock
                {
                    Text = text
                },
                field
            }
        };
        row.Children.Add( Label( left, leftControl ) );
        StudioControls.Place( row, Label( right, rightControl ), 0, 1 );
        return row;
    }
}
