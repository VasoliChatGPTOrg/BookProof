

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #600 (Publishing workspace ribbon placement of the V17 reference without breaking its geometry; no second export
    // engine), following #465: the Publishing workspace opens on its Publishing ribbon, whose Publication, Preflight and Export
    // groups place the existing commands, fit from 480 to 1440 DIP, keep each command's own availability and reason, and make
    // Export EPUB the primary action; running nothing here changes the book.
    [ AvaloniaFact( DisplayName = "The Publishing workspace opens on a Publishing ribbon that places the existing publication, preflight and export commands with their own availability and fits from 480 to 1440 DIP" ) ]
    public void PublishingRibbon()
    {
        var studio = OpenRevision( NavigationBook() );
        var revision = Snapshot( studio.Session.Project.After! );
        CheckWorkspaceRibbon( studio,
            "workspace-publishing",
            StudioRibbonTab.Publishing,
            [ StudioRibbonTab.Epub, StudioRibbonTab.View, StudioRibbonTab.Validation ],
            [ "metadata", "book-cover", "manage-languages", "validation-epubcheck", "optimize-styles", "accessibility-audit", "export", "workspace-print", "publication-readiness" ] );

        // Each command keeps its own availability: EPUBCheck says why it waits, Export follows the export rules and is primary.
        ResizeStudio( studio, 1440 );
        studio.Ribbon.SelectedItem = RibbonTab( studio, StudioRibbonTab.Publishing );
        studio.UpdateLayout();
        var epubCheck = CommandControls<Button>( studio, "validation-epubcheck", StudioRibbonTab.Publishing ).Single();
        var export = CommandControls<Button>( studio, "export", StudioRibbonTab.Publishing ).Single();
        Assert.True( !epubCheck.IsEnabled && studio.CommandUnavailable( "validation-epubcheck" ) == FindingsText.EpubCheckUnavailable, "EPUBCheck does not wait with its reason" );
        Assert.True( export.IsEnabled == studio.CommandUnavailable( "export" ) is null && export.Classes.Contains( "studio-primary" ), "Export does not follow the export rules as the primary action" );
        SaveCapture( studio, "publishing-ribbon.png" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "Placing the ribbon changed the book" );
    }

    // Issue #600 (dashboard pane in the Publishing workspace, refreshed after commands, committed versus pending package metadata
    // shown explicitly, cover preview; no second export engine), following #465's dashboard dialog: the Publication panel reads
    // the same readiness of the committed revision, says how many drafts are pending, previews the committed cover, refreshes
    // after commands and settles a check or exports through the existing commands only.
    [ AvaloniaFact( DisplayName = "The Publication panel shows the committed revision's readiness, cover and pending drafts, refreshes after commands and settles checks through the existing commands" ) ]
    public void PublicationPanel()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-publishing", "panel-publication" );
        Settle( studio );
        var checks = Find<ListBox>( studio, "StudioPublicationChecks" );
        var readiness = studio.ShownPublicationReadiness!;
        Assert.True( checks.IsEffectivelyVisible && checks.ItemCount == readiness.Checks.Length
            && Find<TextBlock>( studio, "StudioPublicationTitle" ).Text == readiness.Checks.Single( check => check.Kind == PublicationCheckKind.Title ).Value,
            "The Publication panel does not show the readiness of the committed revision" );
        var committed = Find<TextBlock>( studio, "StudioPublicationState" ).Text;

        // A pending draft is named as pending, not as published metadata, once a command has run.
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- pending publication draft -->" );
        Execute( studio, "panel-publication", "panel-publication" );
        Settle( studio );
        Assert.True( studio.ShownPublicationReadiness!.Checks.Single( check => check.Kind == PublicationCheckKind.Drafts ).Finding == PublicationFinding.PendingDrafts
            && Find<TextBlock>( studio, "StudioPublicationState" ).Text != committed,
            "The panel did not refresh to the pending draft: " + Find<TextBlock>( studio, "StudioPublicationState" ).Text );

        // Settle runs the existing command that settles the chosen check: Apply for the pending draft.
        checks.SelectedItem = checks.Items.OfType<ViewChoice<PublicationCheck>>().Single( row => row.Value.Kind == PublicationCheckKind.Drafts );
        var settle = Find<Button>( studio, "StudioPublicationSettle" );
        Assert.True( settle.IsEnabled, "Settle is not offered for the pending draft" );
        settle.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Settle( studio );
        Assert.True( !buffer.Modified && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "pending publication draft", StringComparison.Ordinal ),
            "Settle did not apply the pending draft through Apply" );
        SaveCapture( studio, "publication-panel.png" );
        Assert.False( Preserved( studio.Session.Project.After!, revision ), "The applied draft did not reach the revision" );
    }

    // Issue #600 (verify save/export/reopen through the existing export; no second export engine): after validation the
    // Publication panel's Export writes the committed revision through the existing export command, and the exported book
    // reopens with the same title, creator, language, chapters and cover the panel showed; the project reopens with the panel's
    // readiness unchanged.
    [ AvaloniaFact( DisplayName = "Export from the Publication panel writes the committed revision, which reopens with the readiness the panel showed" ) ]
    public void PublicationRoundTrip()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "validation", "workspace-publishing", "panel-publication" );
        Settle( studio );
        var shown = studio.ShownPublicationReadiness!;
        var directory = Directory.CreateTempSubdirectory( "bookproof-publication-" ).FullName;
        var path = Path.Combine( directory, "published.epub" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        var export = Find<Button>( studio, "StudioPublicationExport" );
        Assert.True( export.IsEnabled, "The panel does not offer Export for a validated revision: " + studio.CommandUnavailable( "export" ) );
        export.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        // The export writes through a temporary file and moves it into place, so the file appears only once it is whole.
        WaitForUi( () => File.Exists( path ), () => studio.GlobalStatus.Text ?? "" );
        Settle( studio );

        // The exported file opens in a new window as any EPUB would, which reads its readiness the same way.
        var reopenedStudio = OpenRevision( Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult() );
        var reopened = reopenedStudio.Session.Project.After!;
        var again = reopenedStudio.ReadPublicationReadiness();
        reopenedStudio.CloseTestSession();
        PublicationCheckKind[] kept = [ PublicationCheckKind.Title, PublicationCheckKind.Creator, PublicationCheckKind.Language, PublicationCheckKind.Cover ];
        Assert.True( kept.All( kind => again.Checks.Single( check => check.Kind == kind ).Value == shown.Checks.Single( check => check.Kind == kind ).Value )
               && reopened.Documents.Count == studio.Session.Project.After!.Documents.Count,
            "The exported book did not reopen with what the panel showed" );

        ReopenProject( studio, "publication-round-trip.bookproof" );
        Execute( studio, "workspace-publishing", "panel-publication" );
        Settle( studio );
        Assert.True( Find<TextBlock>( studio, "StudioPublicationTitle" ).Text == shown.Checks.Single( check => check.Kind == PublicationCheckKind.Title ).Value,
            "The reopened project's panel does not show the same title" );
        studio.CloseTestSession();
        Directory.Delete( directory, true );
    }
}
