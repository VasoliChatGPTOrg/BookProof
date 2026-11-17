using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed class PdfRegionDialog:StudioDialog
{
    internal PdfRegionDialog( PdfReferenceRegion current, int pages )
    {
        Title = "PDF reference region";
        Width = 460;
        Height = 500;
        var fields = new Dictionary<string, NumericUpDown>( );
        var form = new StackPanel
        {
            Margin = new Thickness( 24 ),
            Spacing = 10
        };
        form.Children.Add( new TextBlock
        {
            Text = $"Reference rectangle · PDF page {current.Page}",
            FontSize = 20
        } );
        form.Children.Add( new TextBlock
        {
            Text = "Enter percentages of the scanned page measured from its top-left corner. This is a manual reference, not OCR or proof of textual equivalence.",
            TextWrapping = TextWrapping.Wrap
        } );
        foreach ( var ( key, value ) in new[ ]
        {
            ( "X", current.X ),
            ( "Y", current.Y ),
            ( "Width", current.Width ),
            ( "Height", current.Height )
        } )
        {
            var field = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                Value = ( decimal ) ( value * 100 ),
                Increment = 1,
            };
            Register( "Region" + key, field, key + " percent of PDF image" );
            fields[ key ] = field;
            form.Children.Add( StudioControls.Row( new TextBlock
            {
                Text = key + " (%)",
                Width = 90
            }, field ) );
        }
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        form.Children.Add( error );
        var apply = new Button
        {
            Content = "Set reference rectangle",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        };
        Register( "RegionApply", apply );
        PdfReferenceRegion Candidate( )=>current with
        {
            X = ( double ) ( fields[ "X" ].Value ?? 0 ) / 100,
            Y = ( double ) ( fields[ "Y" ].Value ?? 0 ) / 100,
            Width = ( double ) ( fields[ "Width" ].Value ?? 0 ) / 100,
            Height = ( double ) ( fields[ "Height" ].Value ?? 0 ) / 100
        };
        void Validate( )
        {
            var valid = fields.Values.All( f=>f.Value != null ) && Candidate( ).IsValid( pages );
            apply.IsEnabled = valid;
            error.Text = valid ? "":"Use a nonempty rectangle completely inside the page.";
        }
        var cancel = CancelButton( );
        apply.Click += ( _, _ )=>
        {
            if ( Candidate( ).IsValid( pages ) )
            {
                Close( Candidate( ) );
            }
        };
        form.Children.Add( StudioControls.Row( cancel, apply ) );
        Content = form;
        foreach ( var field in fields.Values )
        {
            field.ValueChanged += ( _, _ )=>Validate( );
        }

        Validate( );
    }
}
