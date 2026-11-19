namespace BookProof.App.Dialogs;

internal sealed class PdfRegionDialog : StudioDialog
{
    internal PdfRegionDialog( PdfReferenceRegion current, int pages )
    {
        Classes.Add( "studio-pdf-region-dialog" );
        Title = UiText.PDFReferenceRegion;
        var fields = new Dictionary<string, NumericUpDown>();
        var form = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        form.Children.Add( new TextBlock
        {
            Text = UiText.Format( UiText.ReferenceRectanglePDFPage, current.Page ),
            Classes = { "studio-dialog-title" }
        } );
        form.Children.Add( new TextBlock
        {
            Text = UiText.EnterPercentagesOfTheScannedPageMeasuredFromIts,
            TextWrapping = TextWrapping.Wrap
        } );
        foreach ( var ( key, label, value ) in new[]
        {
            ( "X", UiText.RegionX, current.X ),
            ( "Y", UiText.RegionY, current.Y ),
            ( "Width", UiText.RegionWidth, current.Width ),
            ( "Height", UiText.RegionHeight, current.Height )
        } )
        {
            var field = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                Value = ( decimal ) ( value * 100 ),
                Increment = 1,
            };
            Register( "Region" + key, field, UiText.Format( UiText.RegionPercentOfImage, label ) );
            fields[ key ] = field;
            form.Children.Add( StudioControls.Row( new TextBlock
            {
                Text = UiText.Format( UiText.RegionPercentLabel, label ),
                Classes = { "studio-pdf-region-label" }
            }, field ) );
        }
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        form.Children.Add( error );
        var apply = new Button
        {
            Content = UiText.SetReferenceRectangle,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        Register( "RegionApply", apply );
        PdfReferenceRegion Candidate() => current with
        {
            X = ( double ) ( fields[ "X" ].Value ?? 0 ) / 100,
            Y = ( double ) ( fields[ "Y" ].Value ?? 0 ) / 100,
            Width = ( double ) ( fields[ "Width" ].Value ?? 0 ) / 100,
            Height = ( double ) ( fields[ "Height" ].Value ?? 0 ) / 100
        };
        void Validate()
        {
            var valid = fields.Values.All( f => f.Value is not null ) && Candidate().IsValid( pages );
            apply.IsEnabled = valid;
            error.Text = valid ? "" : UiText.UseANonemptyRectangleCompletelyInsideThePage;
        }
        var cancel = CancelButton();
        apply.Click += ( _, _ ) =>
        {
            if ( Candidate().IsValid( pages ) )
            {
                Close( Candidate() );
            }
        };
        form.Children.Add( StudioControls.Row( cancel, apply ) );
        Content = form;
        foreach ( var field in fields.Values )
        {
            field.ValueChanged += ( _, _ ) => Validate();
        }

        Validate();
    }
}
