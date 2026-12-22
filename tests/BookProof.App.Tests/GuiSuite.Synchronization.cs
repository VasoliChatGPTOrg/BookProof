using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    /// <summary>The sample original with its second printed page relabelled ii, and the sample revision, in manual synchronization.</summary>
    private protected StudioWindow OpenRomanBooks()
    {
        var studio = OpenStudio();
        Execute( studio, "sync-manual" );
        LoadRomanBooks( studio );
        return studio;
    }

    /// <summary>Loads the sample original with its second printed page relabelled ii, and the sample revision.</summary>
    private protected void LoadRomanBooks( StudioWindow studio )
    {
        var source = File.ReadAllText( Path.Combine( RepositoryRoot, "samples/original.html" ) ).Replace( "aria-label=\"2\"", "aria-label=\"ii\"" );
        LoadOriginalSource( studio, "roman.html", source );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
    }

    // The helpers below are shared by the checks of this file: one owner for each repeated step, required by the duplicate-code gate
    // (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.

    /// <summary>Loads an original book from the source text of its one HTML document.</summary>
    private protected static void LoadOriginalSource( StudioWindow studio, string name, string source ) =>
        Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( source ) ) ).GetAwaiter().GetResult() ) );

    /// <summary>Chooses the physical PDF page of the alignment and calibrates the selected printed page to it.</summary>
    private protected static void AnchorPdfPage( StudioWindow studio, int page )
    {
        Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = page;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "set-anchor" );
    }

    /// <summary>Selects the book tree's heading at a location and lets the selection take effect.</summary>
    private protected static void SelectTreeHeading( TreeView tree, Func<DocumentLocation, bool> at )
    {
        tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading heading && at( heading.Location ) );
        Dispatcher.UIThread.RunJobs();
    }

    private protected static void SelectTreeHeading( TreeView tree, BookSide side, string path, string id ) =>
        SelectTreeHeading( tree, location => location.Side == side && location.Path == path && location.ElementId == id );

    /// <summary>Opens the sample scan in three-way comparison and calibrates its second page to the selected printed page.</summary>
    private protected void AnchorRomanPdfPage( StudioWindow studio )
    {
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
        Execute( studio, "three-way" );
        AnchorPdfPage( studio, 2 );
    }

    /// <summary>Calibrates the first printed page to the same PDF page, so that page has two printed labels.</summary>
    private protected static void CalibrateFirstRomanPageToo( StudioWindow studio ) =>
        studio.Session.Project.PageMapping.Calibrate( TextProjection.Build( studio.Session.Project.Before!, new() ).Pages[ 0 ], 2 );

    /// <summary>Removes every calibration and moves the offset so far that no printed label falls on a PDF page.</summary>
    private protected static void UnmapRomanPdfPages( StudioWindow studio )
    {
        studio.Session.Project.PageMapping.Anchors.Clear();
        studio.Session.Project.PageMapping.Offset = - 99;
    }

    /// <summary>Runs every animation frame that becomes due within <paramref name="duration"/>.</summary>
    private protected static void PumpFramesFor( TimeSpan duration )
    {
        var watch = Stopwatch.StartNew();
        while ( watch.Elapsed < duration )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }
}
