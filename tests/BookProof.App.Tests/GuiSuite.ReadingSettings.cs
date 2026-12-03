using Avalonia.Media;
using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void ReadingSettingsPreview() => Test( "Reading settings show the values in use, follow the book per field, preview a whole page and apply locally without touching the book",
        () =>
    {
        var studio = OpenDemoDesign();
        var revision = Snapshot( studio.Session.Project.After! );
        var book = new DocumentPresentation
        {
            Width = 900,
            Left = 30
        };
        ReadingSettingsDialog Open( ReadingPreferences current, out Task<ReadingPreferences?> result )
        {
            var dialog = Track( new ReadingSettingsDialog( current, book ) );
            result = dialog.ShowDialog<ReadingPreferences?>( studio );
            Dispatcher.UIThread.RunJobs();
            return dialog;
        }

        NumericUpDown Number( Window dialog, string label ) => dialog.GetVisualDescendants().OfType<NumericUpDown>().Single( input => AutomationProperties.GetName( input ) == label );
        CheckBox Follows( Window dialog, string label ) => dialog.GetVisualDescendants().OfType<CheckBox>().Single( box => AutomationProperties.GetName( box ) == UiText.Format( UiText.TwoPartDetail, label, UiText.FollowBookCss ) );
        string Shown( NumericUpDown input ) => input.GetVisualDescendants().OfType<TextBox>().Single().Text ?? "";
        Button Primary( Window dialog ) => dialog.GetVisualDescendants().OfType<Button>().Single( button => button.IsDefault );
        string[] Labels = [ UiText.LineSpacing, UiText.PaperWidth, UiText.ReadingMargins ];

        // Fields that follow the book show the book's own numbers, not an empty box.
        var dialog = Open( new(), out var untouched );
        Check( Shown( Number( dialog, UiText.LineSpacing ) ) == 1.5.ToString( "0.0" ) && Shown( Number( dialog, UiText.PaperWidth ) ) == "900" && Shown( Number( dialog, UiText.ReadingMargins ) ) == "30",
            "A followed field does not show the book's value: " + string.Join( " | ", Labels.Select( label => Shown( Number( dialog, label ) ) ) ) );
        Check( Labels.All( label => Follows( dialog, label ).IsChecked == true ), "A field of the default preferences does not follow the book" );
        var sample = dialog.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-reading-sample" ) );
        var blocks = sample.Children.OfType<TextBlock>().ToArray();
        Check( blocks.Length == 4 && blocks[ 0 ].FontSize > blocks[ 1 ].FontSize && blocks[ 3 ].FontSize < blocks[ 1 ].FontSize && blocks[ 1 ].Bounds.Height > blocks[ 1 ].LineHeight * 1.5,
            "The preview is not a heading, two wrapping paragraphs and a smaller footnote" );
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( untouched );
        Check( untouched.Result == new ReadingPreferences(), "Applying untouched fields overrode the book" );

        // An edit is the reader's own value and shows at once; following the book again restores the book's number.
        dialog = Open( new(), out var edited );
        var width = Number( dialog, UiText.PaperWidth );
        width.Value = 600;
        Number( dialog, UiText.LineSpacing ).Value = 2;
        Dispatcher.UIThread.RunJobs();
        var paper = dialog.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-design-paper" ) );
        var paragraph = ( ( StackPanel ) paper.Child! ).Children.OfType<TextBlock>().ElementAt( 1 );
        Check( Follows( dialog, UiText.PaperWidth ).IsChecked == false && paper.MaxWidth == 600 && Math.Abs( paragraph.LineHeight - paragraph.FontSize * 2 ) < .01, "An edited value did not become the reader's and reach the preview" );
        Follows( dialog, UiText.PaperWidth ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Check( width.Value == 900 && paper.MaxWidth == 900, "Following the book again kept the reader's width" );
        width.Value = 640;
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( edited );
        Check( edited.Result == new ReadingPreferences( Leading: 2, Width: 640 ), "The applied preferences are not the edited fields alone: " + edited.Result );

        // Follow book CSS resets every field in place; the dialog stays open and Cancel still discards.
        var custom = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42, TextAlignment.Justify );
        dialog = Open( custom, out var reset );
        Check( Shown( Number( dialog, UiText.PaperWidth ) ) == "760" && Labels.All( label => Follows( dialog, label ).IsChecked == false ), "Saved values are not shown as the reader's own" );
        dialog.FindControl<Button>( "ResetReadingPreferences" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Check( dialog.IsVisible && Labels.All( label => Follows( dialog, label ).IsChecked == true ) && Number( dialog, UiText.PaperWidth ).Value == 900, "Follow book CSS did not reset the fields in place" );

        // A narrow dialog keeps every field and its value inside the window.
        dialog.Width = dialog.MinWidth;
        Dispatcher.UIThread.RunJobs();
        Check( Labels.All( label => Number( dialog, label ) is var input && input.TranslatePoint( new( input.Bounds.Width, 0 ), dialog )!.Value.X <= dialog.ClientSize.Width && input.Bounds.Width >= StudioLayout.Number( "ReadingDialog.NumberMinWidth", dialog ) ),
            "A numeric field is clipped in the narrow dialog" );
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( reset );
        Check( reset.Result == new ReadingPreferences(), "The reset dialog did not return the book's presentation" );

        // The command hands the dialog the active pane's presentation; Cancel changes nothing and Apply changes only this computer's view.
        var before = studio.Reading;
        DocumentPresentation? offered = null;
        studio.DialogAnswers.Reading = ( _, presentation ) =>
        {
            offered = presentation;
            return Task.FromResult<ReadingPreferences?>( null );
        };
        Execute( studio, "reading-settings" );
        Check( ReferenceEquals( offered, studio.State.PresentationFor( studio.State.ActiveSide ) ) && studio.Reading == before, "Cancel changed the reading preferences or the dialog did not get the pane's presentation" );
        studio.DialogAnswers.Reading = ( _, _ ) => Task.FromResult<ReadingPreferences?>( custom );
        Execute( studio, "reading-settings" );
        Settle( studio );
        Check( studio.Reading == custom && Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Reading preferences touched the book or made a draft" );
        studio.DialogAnswers.Reading = ( _, _ ) => Task.FromResult<ReadingPreferences?>( before );
        Execute( studio, "reading-settings" );
        studio.CloseTestSession();
    } );
}
