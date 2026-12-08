namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #600 (Publishing workspace ribbon placement of the V17 reference without breaking its geometry; no second export
    // engine), following #465: the Publishing workspace opens on its Publishing ribbon, whose Publication, Preflight and Export
    // groups place the existing commands, fit from 480 to 1440 DIP, keep each command's own availability and reason, and make
    // Export EPUB the primary action; running nothing here changes the book.
    private void PublishingRibbon() => Test( "The Publishing workspace opens on a Publishing ribbon that places the existing publication, preflight and export commands with their own availability and fits from 480 to 1440 DIP",
        () =>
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
        Check( !epubCheck.IsEnabled && studio.CommandUnavailable( "validation-epubcheck" ) == UiText.EpubCheckUnavailable, "EPUBCheck does not wait with its reason" );
        Check( export.IsEnabled == ( studio.CommandUnavailable( "export" ) is null ) && export.Classes.Contains( "studio-primary" ), "Export does not follow the export rules as the primary action" );
        SaveCapture( studio, "publishing-ribbon.png" );
        Check( Preserved( studio.Session.Project.After!, revision ), "Placing the ribbon changed the book" );
        studio.CloseTestSession();
    } );

    // Issue #600 (dashboard pane in the Publishing workspace, refreshed after commands, committed versus pending package metadata
    // shown explicitly, cover preview; no second export engine), following #465's dashboard dialog: the Publication panel reads
    // the same readiness of the committed revision, says how many drafts are pending, previews the committed cover, refreshes
    // after commands and settles a check or exports through the existing commands only.
    private void PublicationPanel() => Test( "The Publication panel shows the committed revision's readiness, cover and pending drafts, refreshes after commands and settles checks through the existing commands",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-publishing", "panel-publication" );
        Settle( studio );
        var checks = Find<ListBox>( studio, "StudioPublicationChecks" );
        var readiness = studio.ShownPublicationReadiness!;
        Check( checks.IsEffectivelyVisible && checks.ItemCount == readiness.Checks.Length
            && Find<TextBlock>( studio, "StudioPublicationTitle" ).Text == readiness.Checks.Single( check => check.Kind == PublicationCheckKind.Title ).Value,
            "The Publication panel does not show the readiness of the committed revision" );
        var committed = Find<TextBlock>( studio, "StudioPublicationState" ).Text;

        // A pending draft is named as pending, not as published metadata, once a command has run.
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- pending publication draft -->" );
        Execute( studio, "panel-publication", "panel-publication" );
        Settle( studio );
        Check( studio.ShownPublicationReadiness!.Checks.Single( check => check.Kind == PublicationCheckKind.Drafts ).Finding == PublicationFinding.PendingDrafts
            && Find<TextBlock>( studio, "StudioPublicationState" ).Text != committed,
            "The panel did not refresh to the pending draft: " + Find<TextBlock>( studio, "StudioPublicationState" ).Text );

        // Settle runs the existing command that settles the chosen check: Apply for the pending draft.
        checks.SelectedItem = checks.Items.OfType<ViewChoice<PublicationCheck>>().Single( row => row.Value.Kind == PublicationCheckKind.Drafts );
        var settle = Find<Button>( studio, "StudioPublicationSettle" );
        Check( settle.IsEnabled, "Settle is not offered for the pending draft" );
        settle.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Settle( studio );
        Check( !buffer.Modified && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "pending publication draft", StringComparison.Ordinal ),
            "Settle did not apply the pending draft through Apply" );
        SaveCapture( studio, "publication-panel.png" );
        Check( !Preserved( studio.Session.Project.After!, revision ), "The applied draft did not reach the revision" );
        studio.CloseTestSession();
    } );

    // Issue #600 (verify save/export/reopen through the existing export; no second export engine): after validation the
    // Publication panel's Export writes the committed revision through the existing export command, and the exported book
    // reopens with the same title, creator, language, chapters and cover the panel showed; the project reopens with the panel's
    // readiness unchanged.
    private void PublicationRoundTrip() => Test( "Export from the Publication panel writes the committed revision, which reopens with the readiness the panel showed",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "validation", "workspace-publishing", "panel-publication" );
        Settle( studio );
        var shown = studio.ShownPublicationReadiness!;
        var directory = Directory.CreateTempSubdirectory( "bookproof-publication-" ).FullName;
        var path = Path.Combine( directory, "published.epub" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        var export = Find<Button>( studio, "StudioPublicationExport" );
        Check( export.IsEnabled, "The panel does not offer Export for a validated revision: " + studio.CommandUnavailable( "export" ) );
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
        Check( kept.All( kind => again.Checks.Single( check => check.Kind == kind ).Value == shown.Checks.Single( check => check.Kind == kind ).Value )
               && reopened.Documents.Count == studio.Session.Project.After!.Documents.Count,
            "The exported book did not reopen with what the panel showed" );

        ReopenProject( studio, "publication-round-trip.bookproof" );
        Execute( studio, "workspace-publishing", "panel-publication" );
        Settle( studio );
        Check( Find<TextBlock>( studio, "StudioPublicationTitle" ).Text == shown.Checks.Single( check => check.Kind == PublicationCheckKind.Title ).Value,
            "The reopened project's panel does not show the same title" );
        studio.CloseTestSession();
        Directory.Delete( directory, true );
    } );

    /// <summary>
    /// Issues #600 (Publishing) and #598 (Automation), V17 workspace ribbons placed without breaking their geometry: the workspace
    /// command opens the workspace on its own ribbon beside exactly the other given tabs, and that ribbon places every given
    /// command without a clipped, overlapping or unnamed control from 1440 to 480 DIP. The window is left at 1440 DIP.
    /// </summary>
    private static void CheckWorkspaceRibbon( StudioWindow studio, string workspace, StudioRibbonTab own, StudioRibbonTab[] beside, string[] placed )
    {
        Execute( studio, workspace );
        ResizeStudio( studio, 1440 );
        Check( ShownRibbonTabs( studio ).Order().SequenceEqual( beside.Append( own ).Order() ) && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, own ),
            $"{workspace} does not open on the {own} ribbon with {string.Join( ", ", beside )}: " + string.Join( ", ", ShownRibbonTabs( studio ) ) );
        var faults = new List<string>();
        var controls = new List<Control>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            controls.AddRange( RibbonGroupFaultsAt( studio, width, tab => tab == own, control => control is Button && control.Tag is string, false, faults ) );
        }

        Check( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Check( placed.All( id => controls.Any( control => Equals( control.Tag, id ) ) ),
            $"The {own} ribbon lacks " + string.Join( ", ", placed.Where( id => !controls.Any( control => Equals( control.Tag, id ) ) ) ) );
        ResizeStudio( studio, 1440 );
    }
}
