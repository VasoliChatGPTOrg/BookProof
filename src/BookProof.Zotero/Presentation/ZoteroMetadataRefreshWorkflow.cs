using System.Globalization;

namespace Vipl.BookProof.Zotero.Presentation;

/// <summary>
/// Re-reads the project's Zotero records from the connected sources on the reader's explicit request (#687, transferred from #394) and
/// replaces the changed snapshots as one Undo step once the reader confirmed the comparison. Records imported from files are not
/// Zotero's and are not read. A closed, cancelled or superseded comparison has no message for the current workspace.
/// </summary>
public sealed class ZoteroMetadataRefreshWorkflow( ReferenceProviders providers, Func<EditingSession?> currentSession,
    Func<ReferenceMetadataRefresh, Task<bool>> confirm )
{
    public async Task<string?> RunAsync( CancellationToken ct )
    {
        if ( ZoteroRevisionScope.Open( currentSession, ct ) is not { } scope )
            return null;

        var session = scope.Session;
        var project = session.Project.Citations;
        BibliographicKey[] records = [ .. project.Items
            .Select( item => item.Key )
            .Where( ZoteroItems.IsZoteroKey ) ];
        if ( records.Length == 0 )
            return ZoteroUiText.ZoteroMetadataNoRecords;
        if ( ConnectedSources.Of( providers ) is not { } sources )
            return ZoteroUiText.ZoteroConnectFirst;

        var refresh = await Task.Run( () => ReferenceMetadataRefresh.ReadAsync( project, records, sources, ct ), ct );
        if ( !Current() || !await confirm( refresh ) || !Current() )
            return null;

        var changed = refresh.Count( ReferenceMetadataStatus.Changed );
        if ( changed > 0 )
        {
            refresh.Commit( session );
        }
        return string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroMetadataUpdated, changed,
            refresh.Count( ReferenceMetadataStatus.Missing ), refresh.Count( ReferenceMetadataStatus.Unavailable ) );

        bool Current() => scope.IsCurrent( ct ) && ReferenceEquals( project, session.Project.Citations );
    }

    /// <summary>
    /// The live providers of the connected sources, Zotero Desktop first. Both name a library by Zotero's own identifier, so a library
    /// is read from the first source that answers for it and the rest of its pages come from that source. The readers' remembered pages
    /// are never used: a library no source can read leaves its records unavailable instead of comparing them with an old page.
    /// </summary>
    private sealed class ConnectedSources( ImmutableArray<IReferenceProvider> sources ) : IReferenceProvider
    {
        private readonly Dictionary<string, IReferenceProvider> _answered = new( StringComparer.Ordinal );

        public static ConnectedSources? Of( ReferenceProviders providers )
        {
            ImmutableArray<IReferenceProvider> sources = [ .. ( ( ReferenceLibraryReader?[] ) [ providers.Desktop.Connected ? providers.Desktop.Reader : null, providers.Web.Reader ] )
                .OfType<ReferenceLibraryReader>()
                .Select( reader => reader.Provider ) ];
            return sources.IsEmpty ? null : new( sources );
        }

        public Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default ) => sources[ 0 ].CheckAsync( ct );

        public Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct = default ) => sources[ 0 ].LibrariesAsync( ct );

        public Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default ) => sources[ 0 ].CollectionsAsync( library, ct );

        public async Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default )
        {
            if ( _answered.TryGetValue( query.Library, out var answered ) )
                return await answered.ItemsAsync( query, ct ).ConfigureAwait( false );

            ReferenceProviderException? failure = null;
            foreach ( var source in sources )
            {
                try
                {
                    var page = await source.ItemsAsync( query, ct ).ConfigureAwait( false );
                    _answered[ query.Library ] = source;
                    return page;
                }
                catch ( ReferenceProviderException error )
                {
                    ct.ThrowIfCancellationRequested();
                    failure = error;
                }
            }
            throw failure!;
        }
    }
}
