using System.Reflection;
using Vipl.BookProof.App.Pdf;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>How many times a window is opened and closed to show that closing releases the same holders every time.</summary>
    private const int RepeatedWindowCloses = 3;

    private void WindowDisposalChecks()
    {
        Test( "Closing a studio window repeatedly while its work runs leaves no running operation, open worker slot or retained scan",
            () =>
        {
            for ( var round = 0; round < RepeatedWindowCloses; round ++ )
            {
                var studio = StartupDemo();
                Check( studio.LivePdfCount > 0, "The demo did not load its PDF scan." );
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

        Test( "Worker slots retired while jobs hold them let those jobs finish, hand a waiting slot on and refuse new jobs",
            () =>
        {
            var slots = new WorkerSlots( 1 );
            var first = slots.EnterAsync( CancellationToken.None );
            Pump( first );
            var waiting = slots.EnterAsync( CancellationToken.None );
            Check( !waiting.IsCompleted, "A second job entered a single slot." );
            slots.Dispose();
            Check( slots.Retired );
            first.Result.Dispose();
            Pump( waiting );
            waiting.Result.Dispose();
            waiting.Result.Dispose();
            var refused = false;
            try
            {
                Pump( slots.EnterAsync( CancellationToken.None ) );
            }
            catch ( ObjectDisposedException )
            {
                refused = true;
            }

            Check( refused, "Retired slots accepted a new job." );
        } );
    }

    /// <summary>Whether a holder the window owned keeps no work, slot or raster.</summary>
    private static bool Released( object? holder ) => holder switch
    {
        LatestOperation operation => !operation.IsRunning,
        WorkerSlots slots => slots.Retired,
        LivePdfScan scan => scan.Raster is null,
        _ => true
    };

    /// <summary>Every disposable field the window declares, read after it closed.</summary>
    private static IEnumerable<( string Name, object? Value )> OwnedDisposables( StudioWindow studio ) =>
        typeof( StudioWindow ).GetFields( BindingFlags.Instance | BindingFlags.NonPublic )
            .Where( field => typeof( IDisposable ).IsAssignableFrom( field.FieldType ) )
            .Select( field => ( field.Name, field.GetValue( studio ) ) );
}
