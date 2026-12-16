using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #656. Verify the labels provided by the Review module on the registered Studio controls.
    private void MergeDirectionChecks()
    {
        Test( "Accept, Restore and Apply state which way text moves, and Restore copies the Original text into the revision without changing the Original",
            () =>
        {
            var studio = OpenStudio();
            var original = Sample( "original.html" );
            var originalBytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            foreach ( var ( id, direction ) in new[]
            {
                ( "accept", ReviewText.AcceptKeepsTheRevision ),
                ( "restore", ReviewText.RestoreCopiesTheOriginalIntoTheRevision ),
                ( "apply-next", ReviewText.ApplyWritesTheCorrectionIntoTheRevision )
            } )
            {
                foreach ( var control in studio.Commands[ id ] )
                {
                    Check( AutomationProperties.GetHelpText( control ) == direction && AutomationProperties.GetName( control )?.EndsWith( direction, StringComparison.Ordinal ) == true
                        && ToolTip.GetTip( control ) as string == direction,
                        $"The {id} control does not state its direction" );
                }
            }

            var list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedItem = list.Items.OfType<TextChange>().First( change => change.BeforeText.Contains( "eror", StringComparison.Ordinal ) );
            Pump( studio.SelectedChangeTask );
            Execute( studio, "restore" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR eror", StringComparison.Ordinal ) && Preserved( studio.Session.Project.Before!, originalBytes ),
                "Restore did not copy the Original text into the revision, or it changed the Original" );
        } );
    }
}
