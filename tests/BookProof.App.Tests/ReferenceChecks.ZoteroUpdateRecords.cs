using Avalonia.Automation;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // #687, transferred from #394: "re-read selected provider metadata only when explicitly requested, compare snapshots and show
    // missing/deleted/changed entries". The References ribbon offers the re-read in its Zotero group once a source is connected; the
    // comparison dialog shows every Zotero record before anything changes, and Update replaces only the changed snapshot as one Undo
    // step while a record Zotero no longer has keeps its saved snapshot and the book is untouched.
    [ AvaloniaFact( DisplayName = "Update records compares the project's Zotero records with the connected library and replaces only the changed ones in one Undo step" ) ]
    public void ZoteroUpdateRecordsWorkflow()
    {
        var ( studio, initial ) = OpenDisconnectedZoteroRevision();
        try
        {
            var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
            var zotero = references.Children.OfType<RibbonGroup>().Single( group => AutomationProperties.GetName( group ) == RibbonText.RibbonZotero );
            Assert.True( studio.Commands[ "zotero-update-records" ].Any( control => control.GetVisualAncestors().Contains( zotero ) ), "Update records is not in the Zotero group" );
            Assert.True( studio.CommandUnavailable( "zotero-update-records" ) == ZoteroUiText.ZoteroConnectFirst, "Update records is offered before Zotero is connected" );
            SetZoteroConnected( studio, true );

            var session = studio.Session;
            BibliographicItem kant = new( new( "zotero", "user:7001", "KANT1781" ), new()
            {
                Title = "Kritik",
                Type = "book"
            }, "1" );
            BibliographicItem gone = new( new( "zotero", "user:7001", "GONE0001" ), new()
            {
                Title = "Deleted in Zotero",
                Type = "book"
            }, "1" );
            session.ChangeCitations( session.Project.Citations, session.Project.Citations with
            {
                Items = [ kant, gone ]
            } );
            var saved = session.Project.Citations;
            var history = session.HistoryCount;
            SelectRibbonPage( studio, StudioRibbonTab.References );
            SaveCapture( studio, "references-zotero-update.png" );

            var ( dialog, command ) = OpenViewDialog<ZoteroMetadataDialog>( studio, "zotero-update-records" );
            var records = Find<ListBox>( dialog, "ZoteroMetadataRecords" );
            var update = Find<Button>( dialog, "ZoteroMetadataUpdate" );
            Assert.True( records.ItemCount == 2 && update.IsEnabled && update.Content as string == UiText.Format( ZoteroUiText.ZoteroMetadataUpdateCount, 1 )
                && Find<TextBlock>( dialog, "ZoteroMetadataSummary" ).Text == UiText.Format( ZoteroUiText.ZoteroMetadataSummary, 1, 0, 1, 0 ),
                "The comparison does not list both records with one change" );
            SaveCapture( dialog, "zotero-update-records.png" );
            Assert.True( ReferenceEquals( saved, session.Project.Citations ) && session.HistoryCount == history, "Showing the comparison changed the project" );

            var status = studio.GlobalStatus.Text;
            dialog.Close();
            Pump( command );
            Assert.Equal( status, studio.GlobalStatus.Text );
            Assert.Same( saved, session.Project.Citations );
            Assert.Equal( history, session.HistoryCount );

            ( dialog, command ) = OpenViewDialog<ZoteroMetadataDialog>( studio, "zotero-update-records" );
            update = Find<Button>( dialog, "ZoteroMetadataUpdate" );
            update.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            var items = session.Project.Citations.Items;
            Assert.True( items[ 0 ] is { Metadata.Title: "Kritik der reinen Vernunft", Version: "7" } && ReferenceEquals( items[ 1 ], gone ) && session.HistoryCount == history + 1
                && studio.GlobalStatus.Text == UiText.Format( ZoteroUiText.ZoteroMetadataUpdated, 1, 1, 0 ),
                "Update did not replace only the changed record in one step: " + studio.GlobalStatus.Text );
            Assert.True( Preserved( session.Project.After!, initial ) && !session.HasDrafts, "Updating records changed the book" );
            Execute( studio, "undo" );
            Assert.True( session.Project.Citations.HasSameContent( saved ), "Undo did not restore the saved records" );
        }
        finally
        {
            CloseZoteroLibraryWorkspace( studio );
        }
    }
}
