namespace Vipl.BookProof.Reading;

/// <summary>Gives every drawing tool its color and width and shows a line as the tool draws it over text (#439). Cancel changes nothing.</summary>
public sealed class InkBrushDialog : DialogView
{
    public InkBrushDialog( InkBrushes brushes, InkTool tool )
    {
        Title = ReadingText.InkSettings;
        Classes.Add( StudioClasses.PresentationDialog );
        DialogOption<InkTool>[] tools = [ new( InkTool.Pen, ReadingText.InkPen ), new( InkTool.Pencil, ReadingText.InkPencil ), new( InkTool.Marker, ReadingText.InkMarker ) ];
        var instrument = Forms.ChoiceField( "InkInstrument", tools, tool, ReadingText.InkInstrument );
        var color = Forms.TextField( "InkColor", "", ReadingText.InkColorCode );
        var width = Forms.Register( "InkWidth",
            new NumericUpDown
            {
                Minimum = ( decimal ) ReadingInk.MinimumWidth,
                Maximum = ( decimal ) ReadingInk.MaximumWidth,
                Increment = InkBrushCommands.WidthStep
            },
            ReadingText.InkWidth );
        var invalid = WrappedText( ControlsText.Format( ReadingText.InkBrushInvalid, ReadingInk.MinimumWidth, ReadingInk.MaximumWidth ) );
        InkSample sample = new();
        Border paper = new()
        {
            Classes = { StudioClasses.InkSample },
            Child = new Panel
            {
                Children = { Text( ReadingText.InkSampleText ), sample }
            }
        };
        var save = Forms.Register( "InkSave", Forms.PrimaryButton( ControlsText.Save, () => brushes ) );
        instrument.SelectionChanged += ( _, _ ) => ShowBrush();
        color.TextChanged += ( _, _ ) => TakeBrush();
        width.ValueChanged += ( _, _ ) => TakeBrush();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ],
            save,
            FormFields( Labeled( ReadingText.InkInstrument, instrument ),
                Labeled( ReadingText.InkColorCode, WrappingRow( [ .. InkBrushCommands.Colors.Select( Swatch ), color ] ) ),
                Labeled( ReadingText.InkWidth, width ),
                invalid,
                paper ) );
        ShowBrush();
        return;

        InkTool Chosen() => ( ( DialogOption<InkTool> ) instrument.SelectedItem! ).Value;

        void ShowBrush()
        {
            var brush = brushes.For( Chosen() );
            color.Text = brush.Color;
            width.Value = ( decimal ) brush.Width;
            TakeBrush();
        }

        void TakeBrush()
        {
            InkBrush brush = new( color.Text?.Trim() ?? "", ( double ) ( width.Value ?? 0 ) );
            save.IsEnabled = brush.Valid;
            invalid.IsVisible = !brush.Valid;
            if ( !brush.Valid )
                return;
            brushes = brushes.With( Chosen(), brush );
            sample.Show( Chosen(), brush );
        }

        Button Swatch( ( string Id, Func<string> Label, string Color ) choice )
        {
            var button = Forms.ActionButton( choice.Id, choice.Label(), () => color.Text = choice.Color );
            button.Content = InkBrushCommands.Swatch( Brush.Parse( choice.Color ) );
            button.Classes.Add( StudioClasses.IconCommand );
            return button;
        }
    }
}
