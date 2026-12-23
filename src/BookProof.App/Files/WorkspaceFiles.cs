namespace Vipl.BookProof.App.Files;

internal sealed class WorkspaceFiles( PdfCacheOptions pdf )
{
    internal PdfInputReader Scans { get; } = new( pdf );

    internal static Task<Book> ReadBookAsync( string path, CancellationToken cancellationToken )
        => Task.Run( () => Book.LoadAsync( path, cancellationToken ), cancellationToken );

    internal async Task<( ReviewProject Project, PdfSourceInfo? Pdf )> ReadProjectAsync( string path, string? scan, CancellationToken cancellationToken )
    {
#if BOOKPROOF_REFERENCES
        var project = await Task.Run( () => ReferenceProject.LoadAsync( path, scan, cancellationToken ), cancellationToken );
#else
        var project = await Task.Run( () => ReviewProject.LoadAsync( path, scan, cancellationToken ), cancellationToken );
#endif

        // Core carries the saved rules files and automation plan as text; their owner drops one that no longer reads (#585, #598).
        SavedRuleFiles.Restore( project.Workspace );

        // The same holds for the print profile: its owner rereads it and drops one that no longer reads (#444, #649).
        PrintProfileFile.RestoreSaved( project.Workspace );
        var prepared = project.PdfContent.IsDefault ? null : await Scans.PrepareAsync( project.PdfContent, cancellationToken );
        return ( project, prepared );
    }
}
