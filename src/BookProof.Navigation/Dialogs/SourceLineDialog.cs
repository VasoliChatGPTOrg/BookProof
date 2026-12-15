namespace Vipl.BookProof.Navigation;

public sealed record SourceLineChoice( int Line, int Column );

public sealed class SourceLineDialog : DialogView
{
    public SourceLineDialog( string path, int[] lengths, SourceLineChoice current )
    {
        CanResize = true;
        Classes.Add( StudioClasses.SourceLineDialog );
        Title = NavigationText.GoToSourceLine;
        var line = new NumericUpDown
        {
            Name = "SourceGoLine",
            Minimum = 1,
            Maximum = lengths.Length,
            Value = current.Line,
            ShowButtonSpinner = true
        };
        Forms.Register( line.Name!, line, NavigationText.SourceLine );
        var column = new NumericUpDown
        {
            Name = "SourceGoColumn",
            Minimum = 1,
            Maximum = lengths[ current.Line - 1 ] + 1,
            Value = current.Column
        };
        Forms.Register( column.Name!, column, NavigationText.SourceColumn );
        line.ValueChanged += ( _, _ ) =>
        {
            column.Maximum = lengths[ Math.Clamp( ( int ) ( line.Value ?? 1 ), 1, lengths.Length ) - 1 ] + 1;
            if ( column.Value > column.Maximum )
            {
                column.Value = column.Maximum;
            }
        };
        var go = new Button
        {
            Name = "SourceGoConfirm",
            Content = NavigationText.GoToLine,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        Forms.Register( go.Name!, go );
        go.Click += ( _, _ ) =>
        {
            if ( line.Value is not null && column.Value is not null )
            {
                Close( new SourceLineChoice( ( int ) line.Value.Value, ( int ) column.Value.Value ) );
            }
        };
        var file = new TextBlock
        {
            Text = path,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        };
        Describe( file, path );
        Content = Forms.ScrollingForm( [ file ], go, FormFields( Text( NavigationText.Line ), line, Text( NavigationText.Column ), column ) );
        Opened += ( _, _ ) => line.Focus();
    }
}
