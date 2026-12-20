namespace Vipl.BookProof.PdfEvidence;

public sealed class PdfRegionDialog : DialogView
{
    public PdfRegionDialog( PdfReferenceRegion current, int pages )
    {
        CanResize = true;
        Classes.Add( StudioClasses.PdfRegionDialog );
        Title = PdfEvidenceText.PDFReferenceRegion;
        var fields = new Dictionary<string, NumericUpDown>();
        var form = FormFields();
        foreach ( var ( key, label, value ) in new[]
        {
            ( "X", PdfEvidenceText.RegionX, current.X ),
            ( "Y", PdfEvidenceText.RegionY, current.Y ),
            ( "Width", PdfEvidenceText.RegionWidth, current.Width ),
            ( "Height", PdfEvidenceText.RegionHeight, current.Height )
        } )
        {
            var field = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                Value = ( decimal ) ( value * 100 ),
                Increment = 1
            };
            Forms.Register( "Region" + key, field, ControlsText.Format( PdfEvidenceText.RegionPercentOfImage, label ) );
            fields[ key ] = field;
            form.Children.Add( Row( new TextBlock
            {
                Text = ControlsText.Format( PdfEvidenceText.RegionPercentLabel, label ),
                Classes = { StudioClasses.PdfRegionLabel }
            }, field ) );
        }
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        form.Children.Add( error );
        var apply = new Button
        {
            Content = PdfEvidenceText.SetReferenceRectangle,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        Forms.Register( "RegionApply", apply );

        apply.Click += ( _, _ ) =>
        {
            if ( Candidate().IsValid( pages ) )
            {
                Close( Candidate() );
            }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( ControlsText.Format( PdfEvidenceText.ReferenceRectanglePDFPage, current.Page ) ), WrappedText( PdfEvidenceText.EnterPercentagesOfTheScannedPageMeasuredFromIts ) ],
            apply,
            form );
        foreach ( var field in fields.Values )
        {
            field.ValueChanged += ( _, _ ) => Validate();
        }

        Validate();
        return;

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
            error.Text = valid ? "" : PdfEvidenceText.UseANonemptyRectangleCompletelyInsideThePage;
        }
    }
}
