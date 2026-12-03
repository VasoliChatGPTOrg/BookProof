namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class SourceFormatOptionsDialog : StudioDialog
{
    internal SourceFormatOptionsDialog( SourceLineFormat current )
    {
        Title = UiText.SourceFormattingOptions;
        Classes.Add( "studio-presentation-dialog" );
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
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.SourceFormattingHelp ) ],
            PrimaryButton( UiText.Preview,
                () => new SourceLineFormat( ( int ) ( width.Value ?? current.Width ),
                    ( int ) ( indentation.Value ?? current.Indentation ), tabs.IsChecked == true, reflow.IsChecked == true ).Normalize() ),
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    StudioControls.Text( UiText.SourceFormattingWidth ), width, StudioControls.Text( UiText.IndentationSizeInColumns ), indentation, tabs, reflow
                }
            } );
    }
}
