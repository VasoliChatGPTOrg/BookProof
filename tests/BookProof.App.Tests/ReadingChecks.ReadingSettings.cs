using System.Globalization;
using Avalonia.Automation;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #655 and #671. Reflow uses the actual theme and book without creating source or paragraph editors.
    [ AvaloniaFact( DisplayName = "A Reading chapter applies the chosen paper without adding an editor" ) ]
    public void ReadOnlyChapter()
    {
        var studio = OpenDemoDesign();
        var session = studio.Session;
        var version = session.ChangeVersion;
        using var chapter = ReadingChapter.Open( session, new( BookSide.Revision, "book.xhtml" ) );
        var scroll = chapter!.Render( studio, studio.Events, new( Width: 760, Columns: 2 ), int.MaxValue, 1 );
        var flow = ( DocumentFlowPanel ) scroll!.Content!;
        Assert.True( flow.Presentation is { Width: 760, Columns: 2 } );
        Assert.True( flow.Children.OfType<SelectableTextBlock>().Any() );
        Assert.False( flow.Children.OfType<EditableDesignParagraph>().Any() );
        // #655 and #671, d11da37b. Restoring a reader anchor must respect chapter and side without editing the book.
        Assert.True( chapter.CapturePosition() is null );
        var reader = Track( new Window
        {
            Width = 820,
            Height = 360,
            Content = scroll
        } );
        reader.Show( studio );
        reader.UpdateLayout();
        var position = chapter.CapturePosition() ?? throw new InvalidOperationException( "The reading chapter captured no position" );
        var location = position.Location;
        Assert.True( location is { Side: BookSide.Revision, Path: "book.xhtml", BlockIndex: not null } );
        Assert.True( chapter.RestorePosition( position ) );
        Assert.False( chapter.RestorePosition( new( location with
        {
            Side = BookSide.Original
        } ) ) );
        Assert.False( chapter.RestorePosition( new( location with
        {
            Path = "other.xhtml"
        } ) ) );
        Assert.False( chapter.RestorePosition( new( location, double.NaN ) ) );
        reader.Close();
        Assert.True( !session.HasDrafts && session.ChangeVersion == version );
    }

    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    [ AvaloniaFact( DisplayName = "Reading settings show the values in use, follow the book per field, preview a whole page and apply locally without touching the book" ) ]
    public void ReadingSettingsPreview()
    {
        var studio = OpenDemoDesign();
        var revision = Snapshot( studio.Session.Project.After! );
        var book = new DocumentPresentation
        {
            Width = 900,
            Left = 30
        };

        string[] labels = [ ControlsText.LineSpacing, DocumentSurfacesText.PaperWidth, DocumentSurfacesText.ReadingMargins ];

        // Fields that follow the book show the book's own numbers, not an empty box.
        var dialog = Open( new(), out var untouched );
        Assert.True( Shown( Number( dialog, ControlsText.LineSpacing ) ) == 1.5.ToString( "0.0", CultureInfo.InvariantCulture ) && Shown( Number( dialog, DocumentSurfacesText.PaperWidth ) ) == "900" && Shown( Number( dialog, DocumentSurfacesText.ReadingMargins ) ) == "30",
            "A followed field does not show the book's value: " + string.Join( " | ", labels.Select( label => Shown( Number( dialog, label ) ) ) ) );
        Assert.True( labels.All( label => Follows( dialog, label ).IsChecked == true ), "A field of the default preferences does not follow the book" );
        var sample = dialog.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-reading-sample" ) );
        var blocks = sample.Children.OfType<TextBlock>().ToArray();
        Assert.True( blocks.Length == 4 && blocks[ 0 ].FontSize > blocks[ 1 ].FontSize && blocks[ 3 ].FontSize < blocks[ 1 ].FontSize && blocks[ 1 ].Bounds.Height > blocks[ 1 ].LineHeight * 1.5,
            "The preview is not a heading, two wrapping paragraphs and a smaller footnote" );
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( untouched );
        Assert.True( untouched.Result == new ReadingPreferences(), "Applying untouched fields overrode the book" );

        // An edit is the reader's own value and shows at once; following the book again restores the book's number.
        dialog = Open( new(), out var edited );
        var width = Number( dialog, DocumentSurfacesText.PaperWidth );
        width.Value = 600;
        Number( dialog, ControlsText.LineSpacing ).Value = 2;
        Dispatcher.UIThread.RunJobs();
        var paper = dialog.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-design-paper" ) );
        var paragraph = ( ( StackPanel ) paper.Child! ).Children.OfType<TextBlock>().ElementAt( 1 );
        Assert.True( Follows( dialog, DocumentSurfacesText.PaperWidth ).IsChecked == false && paper.MaxWidth == 600 && Math.Abs( paragraph.LineHeight - paragraph.FontSize * 2 ) < .01, "An edited value did not become the reader's and reach the preview" );
        Follows( dialog, DocumentSurfacesText.PaperWidth ).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True( width.Value == 900 && paper.MaxWidth == 900, "Following the book again kept the reader's width" );
        width.Value = 640;
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( edited );
        Assert.True( edited.Result == new ReadingPreferences( Leading: 2, Width: 640 ), "The applied preferences are not the edited fields alone: " + edited.Result );

        // Follow book CSS resets every field in place; the dialog stays open and Cancel still discards.
        var custom = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42, TextAlignment.Justify );
        dialog = Open( custom, out var reset );
        Assert.True( Shown( Number( dialog, DocumentSurfacesText.PaperWidth ) ) == "760" && labels.All( label => Follows( dialog, label ).IsChecked == false ), "Saved values are not shown as the reader's own" );
        dialog.FindControl<Button>( "ResetReadingPreferences" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( dialog.IsVisible && labels.All( label => Follows( dialog, label ).IsChecked == true ) && Number( dialog, DocumentSurfacesText.PaperWidth ).Value == 900, "Follow book CSS did not reset the fields in place" );

        // A narrow dialog keeps every field and its value inside the window.
        dialog.Width = dialog.MinWidth;
        Dispatcher.UIThread.RunJobs();
        Assert.True( labels.All( label => Number( dialog, label ) is var input && input.TranslatePoint( new( input.Bounds.Width, 0 ), dialog )!.Value.X <= dialog.ClientSize.Width && input.Bounds.Width >= StudioLayout.Number( "ReadingDialog.NumberMinWidth", dialog ) ),
            "A numeric field is clipped in the narrow dialog" );
        Primary( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( reset );
        Assert.True( reset.Result == new ReadingPreferences(), "The reset dialog did not return the book's presentation" );

        // The command hands the dialog the active pane's presentation; Cancel changes nothing and Apply changes only this computer's view.
        var before = studio.Reading;
        DocumentPresentation? offered = null;
        studio.DialogAnswers.Reading = ( _, presentation ) =>
        {
            offered = presentation;
            return Task.FromResult<ReadingPreferences?>( null );
        };
        Execute( studio, "reading-settings" );
        Assert.True( ReferenceEquals( offered, studio.State.PresentationFor( studio.State.ActiveSide ) ) && studio.Reading == before, "Cancel changed the reading preferences or the dialog did not get the pane's presentation" );
        studio.DialogAnswers.Reading = ( _, _ ) => Task.FromResult<ReadingPreferences?>( custom );
        Execute( studio, "reading-settings" );
        Settle( studio );
        Assert.True( studio.Reading == custom && Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Reading preferences touched the book or made a draft" );
        studio.DialogAnswers.Reading = ( _, _ ) => Task.FromResult<ReadingPreferences?>( before );
        Execute( studio, "reading-settings" );
        studio.CloseTestSession();
        return;

        DialogViewWindow Open( ReadingPreferences current, out Task<ReadingPreferences?> result )
        {
            var opened = Track( new DialogViewWindow( new ReadingSettingsDialog( current, book ) ) );
            result = opened.ShowDialog<ReadingPreferences?>( studio );
            Dispatcher.UIThread.RunJobs();
            return opened;
        }

        NumericUpDown Number( Window window, string label ) => window.GetVisualDescendants().OfType<NumericUpDown>().Single( input => AutomationProperties.GetName( input ) == label );

        CheckBox Follows( Window window, string label ) => window.GetVisualDescendants().OfType<CheckBox>().Single( box => AutomationProperties.GetName( box ) == UiText.Format( ControlsText.TwoPartDetail, label, DocumentSurfacesText.FollowBookCss ) );
        string Shown( NumericUpDown input ) => input.GetVisualDescendants().OfType<TextBox>().Single().Text ?? "";
        Button Primary( Window window ) => window.GetVisualDescendants().OfType<Button>().Single( button => button.IsDefault );
    }

    [ AvaloniaFact( DisplayName = "Form dialogs share one shell: equal side insets, fields that scroll inside them, right-aligned Cancel and primary actions and Escape to cancel" ) ]
    public void SharedDialogShell()
    {
        var studio = OpenDemoDesign();
        Func<Window>[] dialogs =
        [
            () => new DialogViewWindow( new ReadingSettingsDialog( new() ) ),
            () => new DialogViewWindow( new DesignDefinitionDialog( BookThemes.Presets[ 0 ], false ) ),
            () => new DialogViewWindow( new TocLevelDialog() ),
            () => new DialogViewWindow( new LayoutNameDialog( new( [], [] ) ) ),
            () => new DialogViewWindow( new TextChoiceDialog( ControlsText.Alignment, [ new( "left", ControlsText.AlignLeft ), new( "right", ControlsText.AlignRight ) ], ControlsText.Apply ) )
        ];
        foreach ( var create in dialogs )
        {
            var dialog = Track( create() );
            dialog.Show( studio );
            Dispatcher.UIThread.RunJobs();
            var name = dialog.GetType().Name;
            var inset = ( ( Thickness ) dialog.FindResource( "Studio.Layout.Dialog.ContentInset" )! ).Left;

            CheckShell( "default" );
            dialog.Width = Math.Max( dialog.MinWidth, 380 );
            dialog.Height = Math.Max( dialog.MinHeight, 300 );
            Dispatcher.UIThread.RunJobs();
            CheckShell( "narrow" );
            dialog.Width = 900;
            Dispatcher.UIThread.RunJobs();
            CheckShell( "wide" );

            // The press alone cancels; the window is gone before a release could reach it.
            dialog.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            Dispatcher.UIThread.RunJobs();
            Assert.False( dialog.IsVisible, $"{name}: Escape did not cancel the dialog" );
            continue;

            double Left( Visual visual ) => visual.TranslatePoint( default, dialog )!.Value.X;

            double Right( Visual visual ) => visual.TranslatePoint( new( visual.Bounds.Width, 0 ), dialog )!.Value.X;

            void CheckShell( string width )
            {
                var ( actions, buttons ) = ShellActions( dialog );
                Assert.True( buttons.Length == 2 && buttons[ 0 ].IsCancel && buttons[ 1 ].IsDefault && buttons[ 1 ].Classes.Contains( "studio-primary" ), $"{name}: the actions are not Cancel and then the primary button" );
                Assert.True( Math.Abs( Right( actions ) - ( dialog.ClientSize.Width - inset ) ) < 1 && Left( actions ) >= inset - 1,
                    $"{name} at {width} width: the actions are not right-aligned inside the inset" );
                var title = dialog.GetVisualDescendants().OfType<TextBlock>().First( text => text.Classes.Contains( "studio-dialog-title" ) );
                var fields = ( Control ) dialog.GetVisualDescendants().OfType<ScrollViewer>().Single( scroll => scroll.Classes.Contains( "studio-dialog-scroll" ) ).Content!;
                Assert.True( Math.Abs( Left( title ) - inset ) < 1 && Math.Abs( Left( fields ) - inset ) < 1 && Right( fields ) <= dialog.ClientSize.Width - inset + 1,
                    $"{name} at {width} width: the title and fields do not share the side inset ({Left( title )}, {Left( fields )}–{Right( fields )} of {dialog.ClientSize.Width})" );
                Assert.True( fields.GetVisualDescendants().OfType<TextBox>().Where( box => box is { AcceptsReturn: false, IsEffectivelyVisible: true } ).All( box => box.Bounds.Height is >= 28 and <= 36 ),
                    $"{name}: a single-line field is not 28 to 36 DIP high" );
            }
        }
    }
}
