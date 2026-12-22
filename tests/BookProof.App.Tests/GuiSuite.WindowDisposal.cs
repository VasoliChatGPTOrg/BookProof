using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>How many times a window is opened and closed to show that closing releases the same holders every time.</summary>
    private const int RepeatedWindowCloses = 3;

    // #484 (4303454a): closing a window releases every holder it owns. #581 (TD-28): the owners that the features create on first use
    // are released through the window's owned resources, and an operation of a closed window must also refuse another start.
    private void WindowDisposalChecks()
    {
        Test( "Closing a studio window repeatedly while its work runs leaves no running operation, open worker slot or retained scan",
            () =>
        {
            for ( var round = 0; round < RepeatedWindowCloses; round ++ )
            {
                var studio = StartupDemo();
                Check( studio.PdfPages.Scan.PageCount > 0, "The demo did not load its PDF scan." );
                _ = studio.ExecuteAsync( "sync-pdf-revision" );
                _ = studio.ExecuteAsync( "pdf-next" );
                studio.CloseTestSession();
                Dispatcher.UIThread.RunJobs();
                var held = OwnedDisposables( studio ).ToArray();
                Check( held.Length > 20, $"Only {held.Length} disposable fields were found on the window." );
                foreach ( var ( name, value ) in held )
                {
                    Check( Released( value ), $"Round {round}: {name} still holds work after the window closed." );
                }
            }
        } );
    }

    /// <summary>Whether a holder the window owned keeps no work, slot or raster, and starts none again.</summary>
    private static bool Released( object? holder ) => holder switch
    {
        LatestOperation operation => Ended( operation ),
        OwnedResources resources => Ended( resources.Add( new LatestOperation() ) ),
        WorkerSlots slots => slots.Retired,
        LivePdfScan scan => scan.Raster is null,
        _ => true
    };

    private static bool Ended( LatestOperation operation )
    {
        try
        {
            using var request = operation.Begin();
            return false;
        }
        catch ( ObjectDisposedException )
        {
            return true;
        }
    }

    /// <summary>Every disposable field the window declares, read after it closed.</summary>
    private static IEnumerable<( string Name, object? Value )> OwnedDisposables( StudioWindow studio ) =>
        typeof( StudioWindow ).GetFields( BindingFlags.Instance | BindingFlags.NonPublic )
            .Where( field => typeof( IDisposable ).IsAssignableFrom( field.FieldType ) )
            .Select( field => ( field.Name, field.GetValue( studio ) ) );
}
