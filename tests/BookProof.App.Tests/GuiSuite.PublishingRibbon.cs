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
        Execute( studio, "workspace-publishing" );
        ResizeStudio( studio, 1440 );
        Check( ShownRibbonTabs( studio ).Order().SequenceEqual( [ StudioRibbonTab.Epub, StudioRibbonTab.View, StudioRibbonTab.Validation, StudioRibbonTab.Publishing ] )
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Publishing ),
            "Publishing does not open on its ribbon with EPUB, Validation and View: " + string.Join( ", ", ShownRibbonTabs( studio ) ) );

        string[] placed = [ "metadata", "book-cover", "manage-languages", "validation-epubcheck", "optimize-styles", "accessibility-audit", "export", "workspace-print", "publication-readiness" ];
        var faults = new List<string>();
        var controls = new List<Control>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            controls.AddRange( RibbonGroupFaultsAt( studio, width, tab => tab == StudioRibbonTab.Publishing, control => control is Button && control.Tag is string, false, faults ) );
        }

        Check( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Check( placed.All( id => controls.Any( control => Equals( control.Tag, id ) ) ),
            "The Publishing ribbon lacks " + string.Join( ", ", placed.Where( id => !controls.Any( control => Equals( control.Tag, id ) ) ) ) );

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
}
