namespace BookProof.Core;

/// <summary>An immutable view of packaged resources and current drafts, safe to inspect away from the UI thread.</summary>
public sealed class LinkTargets
{
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly ImmutableDictionary<string, string> _sources;
    private readonly ImmutableHashSet<string> _xmlPaths;

    private LinkTargets( EditingSession session )
    {
        var book = session.Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        _resources = book.Resources.Snapshot();
        _sources = book.AllDocuments
            .ToDictionary( document => document.Path, document => document.Serialize(), StringComparer.Ordinal )
            .Concat( session.Buffers.Where( buffer => buffer.Side == BookSide.Revision ).Select( buffer => new KeyValuePair<string, string>( buffer.Path, buffer.Draft ) ) )
            .GroupBy( entry => entry.Key, StringComparer.Ordinal )
            .ToImmutableDictionary( group => group.Key, group => group.Last().Value, StringComparer.Ordinal );
        _xmlPaths = book.GetResourceCatalog()
            .Where( resource => resource.IsContent || resource.IsText && ResourceSource.SyntaxFor( resource ) == ResourceSyntax.Xml )
            .Select( resource => resource.Path )
            .ToImmutableHashSet( StringComparer.Ordinal );
    }

    public static LinkTargets Capture( EditingSession session ) => new( session );

    public IReadOnlyList<string> Suggestions( string from, CancellationToken ct = default )
    {
        var result = ImmutableArray.CreateBuilder<string>();
        foreach ( var path in _xmlPaths.Order( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var ids = SourceXml.Read( Source( path ), ct )
                    .Where( element => !string.IsNullOrEmpty( element.Id ) )
                    .GroupBy( element => element.Id, StringComparer.Ordinal );
                result.AddRange( ids
                    .Where( group => group.Count() == 1 )
                    .Select( group =>
                    ( path == from ? "" : SourceNavigation.Relative( from, path ) ) + "#" + Uri.EscapeDataString( group.Key! ) ) );
            }
            catch ( System.Xml.XmlException )
            {
                // Invalid drafts remain intact and do not contribute guessed targets.
            }
        }
        return result.ToImmutable();
    }

    public void Validate( string from, string reference, string? currentSource = null, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( string.IsNullOrWhiteSpace( reference ) || reference != reference.Trim() || reference.Any( char.IsControl ) )
        {
            throw new InvalidDataException( ErrorText.LinkReferenceRequired );
        }
        if ( reference.StartsWith( "//", StringComparison.Ordinal ) || Uri.TryCreate( reference, UriKind.Absolute, out _ ) )
        {
            if ( !LinkUris.IsAllowedExternal( reference ) || LinkUris.IsExecutable( reference ) || !Uri.IsWellFormedUriString( reference, UriKind.Absolute ) )
            {
                throw new InvalidDataException( ErrorText.LinkProtocolNotAllowed );
            }
            return;
        }
        var target = SourceNavigation.Resolve( _resources.Keys.ToImmutableHashSet( StringComparer.Ordinal ), from, reference );
        if ( target.Fragment is not { } fragment )
            return;
        if ( !_xmlPaths.Contains( target.Path ) )
        {
            throw new InvalidDataException( ErrorText.LinkFragmentRequiresXml );
        }
        SourceNavigation.FindId( target.Path == from && currentSource is not null ? currentSource : Source( target.Path ), fragment, ct: ct );
    }

    private string Source( string path ) => _sources.GetValueOrDefault( path ) ?? Book.Decode( _resources[ path ] );
}
