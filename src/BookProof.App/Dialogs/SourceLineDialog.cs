namespace BookProof.App.Dialogs;

internal sealed record SourceLineChoice( int Line, int Column );

internal sealed class SourceLineDialog : StudioDialog
{
    internal SourceLineDialog( string path, int[] lengths, SourceLineChoice current )
    {
        Classes.Add( "studio-source-line-dialog" );
        Title = UiText.GoToSourceLine;
        var line = new NumericUpDown
        {
            Name = "SourceGoLine",
            Minimum = 1,
            Maximum = lengths.Length,
            Value = current.Line,
            ShowButtonSpinner = true
        };
        Register( line.Name!, line, UiText.SourceLine );
        var column = new NumericUpDown
        {
            Name = "SourceGoColumn",
            Minimum = 1,
            Maximum = lengths[ current.Line - 1 ] + 1,
            Value = current.Column
        };
        Register( column.Name!, column, UiText.SourceColumn );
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
            Content = UiText.GoToLine,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        Register( go.Name!, go );
        var cancel = CancelButton();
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
        Content = new StackPanel
        {
            Margin = new Thickness( 24 ),
            Spacing = 10,
            Children =
            {
                file,
                new TextBlock
                {
                    Text = UiText.Line
                },
                line,
                new TextBlock
                {
                    Text = UiText.Column
                },
                column,
                StudioControls.Row( cancel, go )
            }
        };
        Opened += ( _, _ ) => line.Focus();
    }
}
