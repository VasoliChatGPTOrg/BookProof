namespace Vipl.BookProof.Findings;

/// <summary>Audits the revision in reading order and publishes the exact rows shared by Review and the audit dialog.</summary>
public static class AccessibilityFindings
{
    /// <summary>
    /// Capture the spine on the session thread. Only immutable text crosses the worker boundary.
    /// A listener may withdraw or replace the result during publication, before the host opens the dialog.
    /// </summary>
    public static async Task<FindingsSnapshot?> AuditAccessibilityAsync( this FindingsRegistry registry, EditingSession session,
        Func<bool> isCurrent, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( session.Project.After is not { } book || !isCurrent() )
            return null;

        var run = registry.Begin( FindingSource.Accessibility, FindingsInput.Of( session ) );
        try
        {
            var documents = CaptureSpine( session, book, ct );
            var stylesheets = CaptureStylesheets( session, book );
            var excluded = book.Documents.Count - documents.Length;
            var package = book.PackagePath;
            var language = book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
            var findings = await Task.Run( () => AccessibilityAudit.Run( documents, package, language, stylesheets, ct ), ct );
            if ( !isCurrent() )
                return null;
            ct.ThrowIfCancellationRequested();

            var result = FindingsSnapshot.ForAccessibility( run, findings ) with
            {
                ExcludedDrafts = excluded
            };
            return registry.Publish( result ) && !ct.IsCancellationRequested && isCurrent() && registry.IsCurrent( session, result ) ? result : null;
        }
        catch ( Exception failure ) when ( failure is not OperationCanceledException )
        {
            registry.Fail( run );
            throw;
        }
        finally
        {
            registry.Cancel( run );
        }
    }

    private static ImmutableArray<( string Path, string Source )> CaptureSpine( EditingSession session, Book book, CancellationToken ct )
    {
        var drafts = session.Buffers
            .Where( buffer => buffer.Side == BookSide.Revision )
            .ToDictionary( buffer => buffer.Path, StringComparer.Ordinal );
        var documents = ImmutableArray.CreateBuilder<( string, string )>( book.Documents.Count );
        foreach ( var document in book.Documents )
        {
            ct.ThrowIfCancellationRequested();
            var draft = drafts.GetValueOrDefault( document.Path );
            if ( draft?.Error is not null )
                continue;

            documents.Add( ( document.Path, draft?.Draft ?? book.GetDocumentSource( document.Path ) ) );
        }
        return documents.DrainToImmutable();
    }

    /// <summary>The stylesheets as the reader sees them: the draft of an open one while it can be read, otherwise the book's own text.</summary>
    private static Dictionary<string, string> CaptureStylesheets( EditingSession session, Book book )
    {
        var stylesheets = book.Resources.Snapshot()
            .Where( resource => resource.Key.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) )
            .ToDictionary( resource => resource.Key, resource => Book.DecodeStylesheet( resource.Value ), StringComparer.Ordinal );
        foreach ( var buffer in session.Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true, Error: null } && stylesheets.ContainsKey( buffer.Path ) ) )
        {
            stylesheets[ buffer.Path ] = buffer.Draft;
        }

        return stylesheets;
    }
}
