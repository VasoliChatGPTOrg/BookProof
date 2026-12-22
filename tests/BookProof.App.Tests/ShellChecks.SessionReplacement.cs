

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>A delay far beyond the longest wait of a check: work queued with it cannot end by itself while the check runs.</summary>
    private const int DelayBeyondAnyWait = 60_000;

    // TD-81 (#634), verification: "A GUI regression that replaces the session while draft review, find and live proofing are
    // pending keeps its current outcome." The three are queued with a delay no wait reaches, so each can end only because the
    // replacement cancels it. Live proofing is cancelled both by its view and by its reaction to a change, so this check states
    // the outcome for the user; SessionLifecycleTests checks that every single reset is registered (#648, #661).
    [ AvaloniaFact( DisplayName = "Opening a project while a find, a draft review and live proofing are pending cancels them and shows none of their results" ) ]
    public void SessionReplacementChecks()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Pending</title></head><body><p>An office.</p></body></html>";
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        var path = Path.Combine( TempDirectory, "pending-work.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );

        // The draft review takes its delay when its session opens, so the project opens once with the long delays.
        var timing = studio.Options.Timing;
        var ( preview, find ) = ( timing.DraftPreviewMilliseconds, timing.FindMilliseconds );
        timing.DraftPreviewMilliseconds = timing.FindMilliseconds = DelayBeyondAnyWait;
        Pump( studio.LoadProjectLiveAsync( path ) );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "office", 1 );
        Execute( studio, "proof-live" );
        Execute( studio, "find" );
        var previous = studio.Session;

        code.Text = code.Text.Replace( "office", "oﬃce zzqx", StringComparison.Ordinal );
        Find<TextBox>( studio, "StudioFind" ).Text = "zzqx";
        Dispatcher.UIThread.RunJobs();
        var review = studio.DraftReviewTask;
        var proofing = studio.LiveProofingTask;
        var idleWithFind = studio.WhenIdleAsync();
        var searching = Find<TextBlock>( studio, "StudioFindStatus" ).Text;
        Assert.True( !review.IsCompleted && !proofing.IsCompleted && !idleWithFind.IsCompleted, "The draft review, live proofing or find was not pending before the replacement" );

        // The saved project has no draft and no live proofing; its own find runs with the usual delay.
        ( timing.DraftPreviewMilliseconds, timing.FindMilliseconds ) = ( preview, find );
        Pump( studio.LoadProjectLiveAsync( path ) );
        Settle( studio );
        Assert.True( !ReferenceEquals( previous, studio.Session ) && !studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "zzqx", StringComparison.Ordinal ),
            "The project did not replace the edited session" );
        Assert.True( review.IsCompleted && studio.CurrentDraftReview is null, "The draft review of the replaced session was left pending or shown" );
        Assert.True( proofing.IsCompleted && !Find<TextBlock>( studio, "StudioLiveProofingStatus" ).IsVisible, "Live proofing of the replaced session was left pending or still reports" );
        Assert.True( idleWithFind.IsCompleted, "The find of the replaced session was left pending" );
        Assert.True( Find<TextBox>( studio, "StudioFind" ).Text == "zzqx" && Find<ListBox>( studio, "StudioFindResults" ).ItemCount == 0
            && Find<TextBlock>( studio, "StudioFindStatus" ).Text != searching,
            "The find did not search the new document for the kept query" );
    }
}
