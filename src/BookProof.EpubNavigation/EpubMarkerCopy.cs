using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.BookModel.Localization;
using System.Xml.Linq;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Stages markers at committed XHTML offsets in an export copy, leaving the book and its source buffers alone.</summary>
public sealed class EpubMarkerCopy
{
    private readonly BookSnapshot _snapshot;
    private readonly Lazy<bool> _hasPagination;
    private readonly Func<string, string> _nextId;
    private readonly Dictionary<string, List<( int Start, int Length, string Text )>> _edits = new( StringComparer.Ordinal );
    private readonly List<PageListEntry> _entries = [];

    public EpubMarkerCopy( Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        if ( !revision.IsEpub )
        {
            throw new BookOperationRefusedException( BookModelErrors.ExportEPUBRequiresARevisionEPUB );
        }

        _snapshot = BookSnapshot.Capture( revision, ct );
        _nextId = CitationLinks.ElementIds( revision, [] );
        _hasPagination = new( () => _snapshot.NavigationPath is { } navigation &&
            ( PageList.Exists( revision.GetDocumentSource( navigation ) ) || SourcePages.Read( revision ).Pages.Length > 0 ) );
    }

    public bool HasNavigation => _snapshot.NavigationPath is not null;

    public bool HasPagination => _hasPagination.Value;

    public int PageListEntries => _entries.Count;

    /// <summary>Insert a marker in reading order. A page label also adds an accessible page break and its navigation entry.</summary>
    public void Insert( string path, int offset, string idStem, XElement marker, string? pageLabel )
    {
        var id = _nextId( idStem );
        var element = new XElement( marker.Name, new XAttribute( MarkupAttributes.Id, id ) );
        if ( pageLabel is not null )
        {
            if ( _snapshot.NavigationPath is not { } navigation || HasPagination )
            {
                throw new BookOperationRefusedException( EpubNavigationErrors.PageListCreationUnavailable );
            }
            element.Add( PageSemantics.Attributes(), new XAttribute( MarkupAttributes.AriaLabel, pageLabel ) );
            _entries.Add( new( pageLabel, SourceNavigation.Relative( navigation, path ) + "#" + id ) );
        }

        element.Add( marker.Attributes(), marker.Nodes() );
        if ( element.IsEmpty && !marker.IsEmpty )
        {
            // An empty marker written with a closing tag keeps it, so that an HTML parser does not open it over the following text (#686).
            element.Value = string.Empty;
        }

        if ( !_edits.TryGetValue( path, out var document ) )
        {
            document = [];
            _edits.Add( path, document );
        }

        document.Add( ( offset, 0, element.ToString( SaveOptions.DisableFormatting ) ) );
    }

    public Task<byte[]> ExportAsync( CancellationToken ct = default )
    {
        var sources = _edits.ToDictionary( entry => entry.Key,
            entry => SourceText.ApplyEdits( Source( entry.Key ), entry.Value.OrderBy( edit => edit.Start ), ct ),
            StringComparer.Ordinal );
        AddPageList( sources );
        return _snapshot.WithDocuments( sources ).ExportAsync( ct );
    }

    private void AddPageList( Dictionary<string, string> sources )
    {
        if ( _entries.Count == 0 || _snapshot.NavigationPath is not { } path )
            return;

        var navigation = sources.TryGetValue( path, out var marked ) ? marked : Source( path );
        if ( PageList.WithEntries( navigation, _entries ) is { } listed )
        {
            sources[ path ] = listed;
        }
    }

    private string Source( string path ) => Book.Decode( _snapshot.Resources[ path ] );
}
