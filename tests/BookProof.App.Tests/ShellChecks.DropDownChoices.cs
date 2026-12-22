

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    [ AvaloniaFact( DisplayName = "Picking from an open drop-down whose choice rebuilds the box's own items closes the popup before the rebuild and keeps the choice" ) ]
    public void PickingClosesPopupBeforeRebuild()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-manual", "focus-pdf-alignment" );
        studio.UpdateLayout();
        var markers = Find<ComboBox>( studio, "StudioPdfMarkers" );
        var items = markers.ItemsSource;
        var chosen = markers.Items[ 1 ];
        var rebuiltWhileOpen = false;
        markers.SelectionChanged += ( _, _ ) => rebuiltWhileOpen |= markers.IsDropDownOpen && !ReferenceEquals( markers.ItemsSource, items );
        markers.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var item = ( ComboBoxItem ) markers.ContainerFromIndex( 1 )!;
        var point = item.TranslatePoint( new Point( item.Bounds.Width / 2, item.Bounds.Height / 2 ), studio )!.Value;
        ClickAt( studio, point );
        Assert.True( !rebuiltWhileOpen && !markers.IsDropDownOpen, "The marker choice rebuilt its items while its popup was closing" );
        Assert.True( !ReferenceEquals( markers.ItemsSource, items ) && Equals( markers.SelectedItem, chosen ), "The picked marker was not kept after its items were rebuilt" );
    }

    [ AvaloniaFact( DisplayName = "A paragraph style picked in the open Inspector drop-down applies after the popup closes and stays selected" ) ]
    public void ParagraphStylePickedInOpenInspectorDropDownApplies()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.SelectParagraph( buffer, 1 );
        Dispatcher.UIThread.RunJobs();
        var inspector = Find<ComboBox>( studio, "StudioInspectorStyle" );
        Assert.True( inspector.IsEnabled, "The Inspector style choice was not available for the selected paragraph" );
        var catalog = inspector.ItemsSource;
        var rebuiltWhileOpen = false;
        inspector.SelectionChanged += ( _, _ ) => rebuiltWhileOpen |= inspector.IsDropDownOpen && !ReferenceEquals( inspector.ItemsSource, catalog );
        inspector.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        inspector.SelectedItem = inspector.Items.OfType<NamedStyle>().Single( style => style.Id == "heading-2" );
        inspector.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        PumpCommand( studio );
        Dispatcher.UIThread.RunJobs();
        Assert.True( !rebuiltWhileOpen && buffer.Draft.Contains( "bp-heading-2", StringComparison.Ordinal ) && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "h2",
            "The style picked in the open drop-down was not applied after the popup closed" );
        Assert.True( inspector.SelectedItem is NamedStyle { Id: "heading-2" }, "The Inspector did not keep the applied style selected" );
    }
}
