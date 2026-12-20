using System.Globalization;
using System.Xml.Linq;
using Vipl.BookProof.Notes.Localization;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.Notes;

internal sealed record NoteLocation( string Path, SourceElement Span );

/// <summary>Owns the note index, lazily opened private XML trees and the changed fragments of one edit.</summary>
internal sealed class FootnoteSources : IDisposable
{
    private readonly FootnoteCatalog _catalog;
    private readonly CancellationToken _ct;
    private readonly Dictionary<string, SourceElement[]> _elements = new( StringComparer.Ordinal );
    private readonly Dictionary<string, XhtmlSourceEdit> _trees = new( StringComparer.Ordinal );
    private readonly Dictionary<string, HashSet<XElement>> _changed = new( StringComparer.Ordinal );
    private readonly HashSet<string> _ids = new( StringComparer.Ordinal );

    internal FootnoteSources( FootnoteCatalog catalog, string path, int anchor, int active, CancellationToken ct )
    {
        _catalog = catalog;
        _ct = ct;
        foreach ( var ( sourcePath, source ) in catalog.Sources )
        {
            ct.ThrowIfCancellationRequested();
            SourceText.ValidateXhtml( source );
            var elements = SourceXml.Read( source, ct ).ToArray();
            _elements.Add( sourcePath, elements );
            _ids.UnionWith( elements.Select( element => element.Id ).OfType<string>() );
        }
        SourceStructure.CheckRange( Source( path ), anchor, active, ct );
    }

    internal string Source( string path ) => _catalog.Sources[ path ];

    /// <summary>The note references of one document in source order.</summary>
    internal IEnumerable<NoteLocation> ReferencesIn( string path ) => _elements[ path ].Where( IsReference ).Select( element => new NoteLocation( path, element ) );

    private IEnumerable<NoteLocation> References => _elements.SelectMany( document => document.Value.Where( IsReference ).Select( element => new NoteLocation( document.Key, element ) ) );

    internal int NoteCount => _elements.Values.Sum( elements => elements.Count( IsNote ) );

    internal XhtmlSourceEdit Tree( string path )
    {
        if ( _trees.TryGetValue( path, out var tree ) )
            return tree;
        tree = new( Source( path ), _ct );
        _trees.Add( path, tree );
        return tree;
    }

    internal XElement Element( NoteLocation location ) => Tree( location.Path ).Document.Descendants().Single( element => element.Annotation<SourceElement>()?.Start == location.Span.Start );

    internal NoteLocation? At( string path, int anchor, int active ) => SourceXml.At( _elements[ path ].Where( element => IsNote( element ) || IsReference( element ) || IsBacklink( element ) ), anchor, active ) is { } span ? new( path, span ) : null;

    /// <summary>The elements nested inside a located element, in source order.</summary>
    internal IEnumerable<SourceElement> Within( NoteLocation container ) => _elements[ container.Path ]
        .Where( element => element.Start > container.Span.Start && element.End <= container.Span.End );

    internal NoteLocation Resolve( string path, string reference )
    {
        if ( _elements[ path ].Any( SourceNavigation.DeclaresBase ) )
        {
            throw new InvalidDataException( SourceModelErrors.ThisSourceDeclaresABaseURIUseBookTo );
        }
        var target = SourceNavigation.Resolve( _catalog.Paths, path, reference );
        if ( target.Fragment is not { } id || !_elements.TryGetValue( target.Path, out var elements ) )
        {
            throw new InvalidDataException( NotesErrors.FootnoteTargetRequiresContentId );
        }
        SourceNavigation.FindId( Source( target.Path ), id, ct: _ct );
        return new( target.Path, elements.Single( element => element.Id == id ) );
    }

    private bool Targets( string from, string? href, NoteLocation target )
    {
        if ( href is null )
            return false;
        try
        {
            var resolved = Resolve( from, href );
            return resolved.Path == target.Path && resolved.Span.Start == target.Span.Start;
        }
        catch ( InvalidDataException )
        {
            return false;
        }
    }

    internal NoteLocation[] Incoming( NoteLocation note ) => [ .. References.Where( reference => Targets( reference.Path, reference.Span.Attribute( MarkupAttributes.Href, "" ), note ) ) ];

    internal bool Matches( string from, string? href, string path, string id )
    {
        if ( href is null )
            return false;
        try
        {
            var target = SourceNavigation.Resolve( _catalog.Paths, from, href );
            return target.Path == path && target.Fragment == id;
        }
        catch ( InvalidDataException )
        {
            return false;
        }
    }

    internal string UniqueId( string stem )
    {
        var ordinal = 1;
        string id;
        do
        {
            id = stem + "-" + ordinal.ToString( CultureInfo.InvariantCulture );
            ordinal ++;
        } while ( !_ids.Add( id ) );
        return id;
    }

    internal void Mark( string path, XElement element )
    {
        if ( element.DescendantsAndSelf().Attributes().Any( attribute => attribute.Name.NamespaceName == XmlNamespaces.Epub ) )
        {
            element.SetAttributeValue( XNamespace.Xmlns + "epub", XmlNamespaces.Epub );
        }
        if ( !_changed.TryGetValue( path, out var roots ) )
        {
            roots = [];
            _changed.Add( path, roots );
        }
        roots.Add( element );
    }

    internal IReadOnlyList<TextResourceEdit> Complete( string activePath, XhtmlSourceEdit.Selection selection, out SourceStructureResult active )
    {
        var edits = new List<TextResourceEdit>();
        SourceStructureResult? activeResult = null;
        foreach ( var ( path, roots ) in _changed )
        {
            var outer = roots.Where( root => !root.Ancestors().Any( roots.Contains ) ).ToArray();
            var fragments = outer.Select( root => new XhtmlSourceEdit.Fragment( root, XhtmlSourceEdit.Span( root ).Start, XhtmlSourceEdit.Span( root ).End ) );
            var pointer = new XhtmlSourceEdit.Pointer( outer[ 0 ], 0 );
            var result = Tree( path ).Complete( fragments, path == activePath ? selection : new( pointer, pointer, false ), _ct );
            edits.Add( new( path, result.Text ) );
            if ( path == activePath )
            {
                activeResult = result;
            }
        }
        active = activeResult ?? Tree( activePath ).Complete( [], selection, _ct );
        return edits;
    }

    internal static bool IsNote( SourceElement element ) => element.IsNote;

    internal static bool IsReference( SourceElement element ) => element.IsNoteReference;

    internal static bool IsBacklink( SourceElement element ) => element.IsNoteBacklink;

    internal static bool IsBacklink( XElement element ) => NoteSemantics.IsBacklink( ( string? ) element.Attribute( XName.Get( MarkupAttributes.Type, XmlNamespaces.Epub ) ), ( string? ) element.Attribute( MarkupAttributes.Role ) );

    public void Dispose()
    {
        foreach ( var tree in _trees.Values )
        {
            tree.Dispose();
        }
    }
}
