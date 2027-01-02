namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #745 ("Cancel settings without changes"). Settings offers Document view preferences.
    // Edit valid fields in the real dialog so validation cannot mask an accidental Apply on Cancel.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Cancelling document settings keeps the presentation, zoom, theme and pending revision unchanged" ) ]
    public void CancelDocumentSettings()
    {
        var ( studio, buffer, _ ) = StartupThreeWayRevision( "view-split" );
        var draft = ReplaceDemoError( studio, buffer, "Pending revision" );
        var before = Snapshot( studio.Session.Project.After! );
        var history = studio.Session.HistoryCount;
        var appearance = StudioAppearance.Current;
        var paper = studio.State.PresentationFor( BookSide.Revision );
        var left = paper.Left;
        var zoom = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom;

        var ( dialog, operation ) = OpenViewDialog<PresentationDialog>( studio, "document-view-preferences" );
        Find<NumericUpDown>( dialog, "PresentationLeft" ).Value = 60;
        Find<NumericUpDown>( dialog, "PresentationZoom" ).Value = 150;
        Dispatcher.UIThread.RunJobs();
        Assert.True( Find<Button>( dialog, "PresentationApply" ).IsEnabled );
        SaveCapture( dialog, "win19-745-before-cancel.png" );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, operation );

        Assert.Equal( left, studio.State.PresentationFor( BookSide.Revision ).Left );
        Assert.Equal( zoom, studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom );
        Assert.Equal( appearance, StudioAppearance.Current );
        Assert.Equal( history, studio.Session.HistoryCount );
        Assert.True( buffer.Modified );
        Assert.Equal( draft, buffer.Draft );
        Assert.True( Preserved( studio.Session.Project.After!, before ) );
        studio.CloseTestSession();
    }
}
