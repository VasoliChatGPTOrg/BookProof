namespace Vipl.BookProof.SourceEditing;

public sealed class SourceFormatOptionsDialog : DialogView
{
    public SourceFormatOptionsDialog( SourceLineFormat current )
    {
        Title = SourceEditingText.SourceFormattingOptions;
        Classes.Add( StudioClasses.PresentationDialog );
        var width = Forms.Register( "SourceFormatWidth", new NumericUpDown
        {
            Minimum = SourceLineFormat.MinimumWidth,
            Maximum = SourceLineFormat.MaximumWidth,
            Value = current.Width
        }, SourceEditingText.SourceFormattingWidth );
        var indentation = Forms.Register( "SourceFormatIndentation", new NumericUpDown
        {
            Minimum = DocumentViewState.MinimumIndentation,
            Maximum = DocumentViewState.MaximumIndentation,
            Value = current.Indentation
        }, SourceEditingText.IndentationSizeInColumns );
        var tabs = new CheckBox
        {
            Content = SourceEditingText.SourceFormattingUseTabs,
            IsChecked = current.Tabs
        };
        var reflow = new CheckBox
        {
            Content = SourceEditingText.SourceFormattingReflow,
            IsChecked = current.Reflow
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( SourceEditingText.SourceFormattingHelp ) ],
            Forms.PrimaryButton( ControlsText.Preview,
                () => new SourceLineFormat( ( int ) ( width.Value ?? current.Width ),
                    ( int ) ( indentation.Value ?? current.Indentation ), tabs.IsChecked == true, reflow.IsChecked == true ).Normalize() ),
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( SourceEditingText.SourceFormattingWidth ), width, Text( SourceEditingText.IndentationSizeInColumns ), indentation, tabs, reflow
                }
            } );
    }
}
