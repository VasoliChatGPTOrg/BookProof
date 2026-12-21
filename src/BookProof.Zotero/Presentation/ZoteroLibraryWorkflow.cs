using System.Globalization;

namespace Vipl.BookProof.Zotero.Presentation;

/// <summary>Imports the selected records as one library edit in the revision that opened the picker.</summary>
public sealed class ZoteroLibraryWorkflow( ReferenceProviders providers, Func<EditingSession?> currentSession,
    Func<ImmutableArray<ReferenceSourceLibrary>, CitationLibrary, Task<BibliographicItem[]?>> choose )
{
    /// <summary>A closed, cancelled or superseded picker has no message for the current workspace.</summary>
    public async Task<string?> RunAsync( CancellationToken ct )
    {
        if ( ZoteroRevisionScope.Open( currentSession, ct ) is not { } scope )
            return null;

        var libraries = await providers.LibrariesAsync( ct );
        if ( !Current() )
            return null;
        if ( libraries.IsEmpty )
            return ZoteroUiText.ZoteroLibraryUnreachable;

        var session = scope.Session;
        var project = session.Project.Citations;
        if ( await choose( libraries, project ) is not { Length: > 0 } chosen || !Current() )
            return null;
        var preview = new ReferenceImport( [ .. chosen ], 0 ).Preview( project, ct );
        ct.ThrowIfCancellationRequested();
        session.ChangeCitations( project, preview.Apply( project ) );
        return Current() ? string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroRecordsAdded, preview.Added.Length, preview.Duplicates, preview.Conflicts ) : null;

        bool Current() => scope.IsCurrent( ct );
    }
}
