namespace Vipl.BookProof.RichContent.Tests;

internal sealed partial class RichContentSuite
{
    private async Task Markers()
    {
        // #646, #471 and #632. RichContent owns the five marker handlers. The scan marker reports the editing state
        // before the missing PDF, as the host did, and resolves that reason in the current language (#477).
        await Test( "Marker commands need a content position and the scan marker also needs a loaded PDF",
            async () =>
        {
            var editing = "read-only";
            var scan = false;
            var locale = "en";
            MarkerCommands commands = new( () => editing, () => scan, key => locale + key );
            var ( router, record, last ) = Recorder();
            const string scanPage = "page-from-pdf";
            string[] all = [ "insert-page", "page-auto-increment", scanPage, "insert-thematic-break", "insert-anchor" ];
            commands.Register( router,
                new( record( all[ 0 ] ), record( all[ 1 ] ), record( all[ 2 ] ), record( all[ 3 ] ), record( all[ 4 ] ) ) );

            Check( all.All( id => router.Unavailable( id ) == editing ) );
            Check( await router.ExecuteAsync( scanPage ) == editing && last() is null );
            editing = null;
            locale = "sr";
            Check( await router.ExecuteAsync( scanPage ) == "srPageFromPdfRequiresScan" && last() is null );
            Check( all.Where( id => id != scanPage ).All( id => router.Unavailable( id ) is null ) );
            scan = true;
            foreach ( var id in all )
            {
                Check( await router.ExecuteAsync( id ) is null && last() == id );
            }
        } );
    }
}
