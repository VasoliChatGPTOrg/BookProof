using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Stages markers at committed XHTML offsets in an export copy, leaving the book and its source buffers alone.</summary>
public sealed class EpubMarkerCopy
{
    private readonly BookSnapshot _snapshot;
    private readonly Lazy<bool> _hasPagination;
    private readonly Func<string, string> _nextId;
    private readonly Dictionary<string, List<( int Start, int Length, string Text )>> _edits = new( StringComparer.Ordinal );
    private readonly List<PageListEntry> _entries = [];
    private readonly List<( string Property, string Value )> _metadata = [];
    private readonly string? _packagePath;

    public EpubMarkerCopy( Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        if ( !revision.IsEpub )
        {
            throw new BookOperationRefusedException( BookModelErrors.ExportEPUBRequiresARevisionEPUB );
        }

        _snapshot = BookSnapshot.Capture( revision, ct );
        _packagePath = revision.PackagePath;
        _nextId = EpubElementIds.Create( revision, [] );
        _hasPagination = new( () => _snapshot.NavigationPath is { } navigation &&
            ( PageList.Exists( revision.GetDocumentSource( navigation ) ) || SourcePages.Read( revision ).Pages.Length > 0 ) );
    }

    public bool HasNavigation => _snapshot.NavigationPath is not null;

    public bool HasPagination => _hasPagination.Value;

    public int PageListEntries => _entries.Count;

    /// <summary>Whether the copy's package is EPUB 3, the version whose <c>meta property</c> elements <see cref="AddPackageMetadata"/> writes.</summary>
    public bool HasEpub3Package => PackageVersion( PackageSource( null ) )?.StartsWith( '3' ) == true;

    /// <summary>
    /// Stages a <c>meta</c> element with the property and value in the package metadata of an EPUB 3 copy (#686), unless the package
    /// already states that property with that value. False, and nothing staged, for a package that is not EPUB 3.
    /// </summary>
    public bool AddPackageMetadata( string property, string value )
    {
        if ( !HasEpub3Package )
            return false;

        _metadata.Add( ( property, value ) );
        return true;
    }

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
        AddMetadata( sources, ct );
        return _snapshot.WithDocuments( sources ).ExportAsync( ct );
    }

    /// <summary>Writes the staged package metadata before the end of the package's metadata element, leaving the rest of the package as written.</summary>
    private void AddMetadata( Dictionary<string, string> sources, CancellationToken ct )
    {
        if ( _metadata.Count == 0 || _packagePath is not { } path )
            return;

        var package = PackageSource( sources );
        var elements = SourceXml.Read( package, ct ).ToArray();
        if ( elements.FirstOrDefault( element => element.Local == EpubElements.Metadata ) is not { } metadata )
            return;

        var stated = elements
            .Where( element => element.Local == EpubElements.Meta && element.Attribute( MarkupAttributes.Property, "" ) is not null && !element.Empty )
            .Select( element => ( element.Attribute( MarkupAttributes.Property, "" )!, package[ element.OpenEnd .. element.CloseStart ].Trim() ) )
            .ToHashSet();
        var written = string.Concat( _metadata
            .Distinct()
            .Where( item => !stated.Contains( item ) )
            .Select( item => $"<{EpubElements.Meta} {MarkupAttributes.Property}=\"{XmlSyntax.EscapeAttribute( item.Property )}\">{XmlSyntax.EscapeText( item.Value )}</{EpubElements.Meta}>\n" ) );
        if ( written.Length == 0 )
            return;

        sources[ path ] = metadata.Empty ? package[ .. metadata.Start ] + Opened( package[ metadata.Start .. metadata.End ], written ) + package[ metadata.End .. ]
            : package.Insert( metadata.CloseStart, written );
    }

    /// <summary>An empty element written as <c>&lt;name …/&gt;</c> opened around the content, with its attributes and qualified name as written.</summary>
    private static string Opened( string emptyTag, string content )
    {
        var open = emptyTag[ .. ^ 2 ].TrimEnd();
        var name = open[ 1 .. ].Split( [ ' ', '\t', '\r', '\n' ], 2 )[ 0 ];
        return $"{open}>{content}</{name}>";
    }

    private string PackageSource( IReadOnlyDictionary<string, string>? sources ) => _packagePath is not { } path ? ""
        : sources is not null && sources.TryGetValue( path, out var edited ) ? edited
        : Source( path );

    private static string? PackageVersion( string package ) => package.Length == 0 ? null
        : SourceXml.Read( package, CancellationToken.None ).FirstOrDefault( element => element.Local == EpubElements.Package )?.Attribute( MarkupAttributes.Version, "" );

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
