using System.Runtime.CompilerServices;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>How many times a window is opened and closed to show that closing releases the same holders every time.</summary>
    private const int RepeatedWindowCloses = 3;

    /// <summary>How many renderings follow the one whose pages must be gone.</summary>
    private const int RepeatedRenderings = 3;

    // #484 (4303454a): closing a window releases every holder it owns. #581 (TD-28): the owners that the features create on first use
    // are released through the window's owned resources, and an operation of a closed window must also refuse another start.
    [ AvaloniaFact( DisplayName = "Closing a studio window repeatedly while its work runs leaves no running operation, open worker slot or retained scan" ) ]
    public void ClosingStudioWindowRepeatedly()
    {
        for ( var round = 0; round < RepeatedWindowCloses; round ++ )
        {
            var studio = StartupDemo();
            Assert.True( studio.PdfPages.Scan.PageCount > 0, "The demo did not load its PDF scan." );
            _ = studio.ExecuteAsync( "sync-pdf-revision" );
            _ = studio.ExecuteAsync( "pdf-next" );
            studio.CloseTestSession();
            Dispatcher.UIThread.RunJobs();
            var held = OwnedDisposables( studio ).ToArray();
            Assert.True( held.Length > 20, $"Only {held.Length} disposable fields were found on the window." );
            foreach ( var ( name, value ) in held )
            {
                Assert.True( Released( value ), $"Round {round}: {name} still holds work after the window closed." );
            }
        }
    }

    // #63: "Exercise core workflows with keyboard, scaling, supported platforms, and representative large local documents." The window
    // held the pages of every earlier rendering, and with them the book, until it closed: through brushes that they took from its
    // resources, and through the icons of their scroll bars, whose styles listened to its classes.
    [ AvaloniaFact( DisplayName = "Pages that a new rendering has replaced leave the memory while the window stays open" ) ]
    public void ReplacedPagesLeaveMemory()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "view-design" );
        var shown = ShownPages( studio );
        foreach ( var kind in new[] { nameof( DocumentFlowPanel ), nameof( DesignTextBlock ), nameof( PdfReferenceImage ) } )
        {
            Assert.Contains( shown, page => page.Kind == kind );
        }

        // The window may keep what it showed last, for example the control that had the focus.
        for ( var rendering = 0; rendering < RepeatedRenderings; rendering ++ )
        {
            Pump( studio.RefreshLiveAsync() );
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.Empty( shown.Where( page => page.Reference.IsAlive ).Select( page => page.Kind ) );
    }

    /// <summary>The pages and paragraphs that the window shows, held so weakly that they can leave the memory.</summary>
    [ MethodImpl( MethodImplOptions.NoInlining ) ]
    private static ( string Kind, WeakReference Reference )[] ShownPages( StudioWindow studio ) =>
        [ .. studio.GetVisualDescendants()
            .Where( control => control is DocumentFlowPanel or DesignTextBlock or PdfReferenceImage )
            .Select( control => ( control.GetType().Name, new WeakReference( control ) ) ) ];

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
