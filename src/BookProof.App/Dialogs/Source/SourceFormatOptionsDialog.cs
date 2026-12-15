namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class SourceFormatOptionsDialog : StudioDialog
{
    internal SourceFormatOptionsDialog( SourceLineFormat current )
    {
        Title = UiText.SourceFormattingOptions;
        Classes.Add( StudioClasses.PresentationDialog );
        var width = Register( "SourceFormatWidth", new NumericUpDown
        {
            Minimum = SourceLineFormat.MinimumWidth,
            Maximum = SourceLineFormat.MaximumWidth,
            Value = current.Width
        }, UiText.SourceFormattingWidth );
        var indentation = Register( "SourceFormatIndentation", new NumericUpDown
        {
            Minimum = DocumentViewState.MinimumIndentation,
            Maximum = DocumentViewState.MaximumIndentation,
            Value = current.Indentation
        }, UiText.IndentationSizeInColumns );
        var tabs = new CheckBox
        {
            Content = UiText.SourceFormattingUseTabs,
            IsChecked = current.Tabs
        };
        var reflow = new CheckBox
        {
            Content = UiText.SourceFormattingReflow,
            IsChecked = current.Reflow
        };
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.SourceFormattingHelp ) ],
            PrimaryButton( ControlsText.Preview,
                () => new SourceLineFormat( ( int ) ( width.Value ?? current.Width ),
                    ( int ) ( indentation.Value ?? current.Indentation ), tabs.IsChecked == true, reflow.IsChecked == true ).Normalize() ),
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( UiText.SourceFormattingWidth ), width, Text( UiText.IndentationSizeInColumns ), indentation, tabs, reflow
                }
            } );
    }
}
