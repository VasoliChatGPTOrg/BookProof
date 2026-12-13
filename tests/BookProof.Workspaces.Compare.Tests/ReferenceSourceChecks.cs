using Vipl.BookProof.Core;

namespace Vipl.BookProof.Workspaces.Compare.Tests;

internal static class ReferenceSourceChecks
{
    // #646 and #433 (8ee06a55). Both actions read the current book at invocation. They can never detach a
    // source or hide the last reference. An omitted source must not stay checked after a project change.
    internal static async Task<int> RunAsync()
    {
        WorkspaceState workspace = new();
        ReferenceSourceState current = new( workspace, HasOriginal: true, HasPdf: true );
        List<ReferenceVisibility> changes = [];
        var language = "en-";
        ReferenceSourceCommands commands = new( () => current, Apply, key => language + key );
        const string original = ReferenceSourceCommands.Original;
        const string pdf = ReferenceSourceCommands.Pdf;

        if ( !ReferenceSourceCommands.Definitions.SequenceEqual( [ ( "reference-original", "ShowOriginalReference" ), ( "reference-pdf", "ShowPdfReference" ) ] ) ||
            !current.IsChecked( original ) || current.IsChecked( pdf ) )
            return 1;

        await commands.ExecuteAsync( original );
        if ( current.IsChecked( original ) || !current.IsChecked( pdf ) )
            return 1;
        language = "sr-";
        await commands.ExecuteAsync( pdf );
        if ( !current.IsChecked( original ) || current.IsChecked( pdf ) )
            return 1;
        await commands.ExecuteAsync( pdf );
        await commands.ExecuteAsync( original );
        await commands.ExecuteAsync( original );
        if ( !current.IsChecked( original ) || !current.IsChecked( pdf ) || !changes.SequenceEqual( [
            new( true, true, "en-OriginalReferenceHiddenStatus" ),
            new( false, false, "sr-PdfReferenceHiddenStatus" ),
            new( false, true, "sr-PdfReferenceShownStatus" ),
            new( true, true, "sr-OriginalReferenceHiddenStatus" ),
            new( false, true, "sr-OriginalReferenceShownStatus" )
            ] ) )
            return 1;
        Console.WriteLine( "PASS Reference commands exchange the visible source and resolve status in the active language" );

        current = new( new()
        {
            ThreeWay = true
        }, HasOriginal: false, HasPdf: true );
        if ( current.IsChecked( original ) || !current.IsChecked( pdf ) ||
            commands.Unavailable( original ) != "sr-AttachOriginalToShowIt" || commands.Unavailable( pdf ) != "sr-KeepOneReferenceVisible" )
            return 1;
        await commands.ExecuteAsync( pdf );
        current = new( new()
        {
            ThreeWay = true
        }, HasOriginal: true, HasPdf: false );
        if ( current.IsChecked( pdf ) || commands.Unavailable( original ) != "sr-KeepOneReferenceVisible" || commands.Unavailable( pdf ) != "sr-AttachPdfToShowIt" )
            return 1;
        await commands.ExecuteAsync( original );
        current = new( new()
        {
            Mode = WorkMode.Edit
        }, HasOriginal: true, HasPdf: true );
        if ( current.IsChecked( original ) || current.IsChecked( pdf ) || commands.Unavailable( original ) != "sr-ReferenceSourcesNeedComparison" )
            return 1;
        await commands.ExecuteAsync( pdf );
        if ( changes.Count != 5 )
            return 1;
        Console.WriteLine( "PASS Refused source commands leave the host untouched after project and mode changes" );
        return 0;

        Task Apply( ReferenceVisibility change )
        {
            changes.Add( change );
            current.Workspace.OriginalReferenceHidden = change.HideOriginal;
            current.Workspace.ThreeWay = change.ShowPdf;
            return Task.CompletedTask;
        }
    }
}
