using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Which of the book's structures a node belongs to.</summary>
public enum StructureNodeKind
{
    Contents, Spine, Manifest
}

/// <summary>
/// One node of a structure: a table-of-contents entry, a spine item or a manifest item. <paramref name="Id"/> is stable
/// while the node keeps its place in its own structure's terms: a manifest item by its ID, a spine item by the item it
/// names (and its turn when named again), a contents entry by its target (and its turn among entries with that target).
/// <paramref name="Path"/> is the book file the node leads to and is what links the nodes of different structures.
/// </summary>
public sealed record StructureNode( StructureNodeKind Kind, string Id, string Label, string Detail, string? Path, string? ElementId = null, int Depth = 0, string? Problem = null );

/// <summary>
/// The table of contents, spine and manifest of a revision as three distinct lists whose nodes are linked by the file
/// they lead to (#463), with the reference that is broken stated on the node that holds it. It reads the committed book
/// and changes nothing; reordering and editing stay with the operations that own them.
/// </summary>
public sealed record BookStructure( ImmutableArray<StructureNode> Contents, ImmutableArray<StructureNode> Spine, ImmutableArray<StructureNode> Manifest )
{
    private const string ContentsPrefix = "toc:", SpinePrefix = "spine:", ManifestPrefix = "manifest:", FilePrefix = "file:";
    private static readonly ImmutableHashSet<string> ContainerFiles = [ "mimetype" ];
    private const string ContainerFolder = "META-INF/";

    private static BookStructure Empty { get; } = new( [], [], [] );

    public IEnumerable<StructureNode> Nodes => Contents.Concat( Spine ).Concat( Manifest );

    public int Problems => Nodes.Count( node => node.Problem is not null );

    public ImmutableArray<StructureNode> Of( StructureNodeKind kind ) => kind switch
    {
        StructureNodeKind.Contents => Contents,
        StructureNodeKind.Spine => Spine,
        _ => Manifest
    };

    /// <summary>The nodes of the other structures that lead to the same file as <paramref name="node"/>.</summary>
    public ImmutableArray<StructureNode> Linked( StructureNode node ) => node.Path is null ? [] :
        [ .. Nodes.Where( other => other.Kind != node.Kind && other.Path == node.Path ) ];

    /// <summary>The first node of <paramref name="kind"/> that leads to <paramref name="path"/>, such as the active document.</summary>
    public StructureNode? Find( StructureNodeKind kind, string? path ) => path is null ? null : Of( kind ).FirstOrDefault( node => node.Path == path );

    public static BookStructure Read( Book book )
    {
        if ( !book.IsEpub || book.PackagePath is null )
            return Empty;
        var items = PackageManifest.Read( book ).Items;
        return new( ReadContents( book ), ReadSpine( book, items ), ReadManifest( book, items ) );
    }

    private static ImmutableArray<StructureNode> ReadManifest( Book book, ImmutableArray<ManifestItem> items )
    {
        var listed = items.Select( item => item.Path ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        var unlisted = book.Resources.Keys
            .Where( path => path != book.PackagePath && !ContainerFiles.Contains( path ) && !path.StartsWith( ContainerFolder, StringComparison.Ordinal ) && !listed.Contains( path ) )
            .Order( StringComparer.Ordinal )
            .Select( path => new StructureNode( StructureNodeKind.Manifest, FilePrefix + path, path, "", path, Problem: EpubStructureErrors.StructureFileNotInManifest ) );
        return [ .. items
            .Select( item => new StructureNode( StructureNodeKind.Manifest, ManifestPrefix + item.Id, item.Href, item.Id + " · " + item.MediaType, item.Path, Problem: MissingFile( book, item.Path ) ) )
            .Concat( unlisted ) ];
    }

    private static ImmutableArray<StructureNode> ReadSpine( Book book, ImmutableArray<ManifestItem> items )
    {
        var turns = new Dictionary<string, int>( StringComparer.Ordinal );
        var nodes = ImmutableArray.CreateBuilder<StructureNode>();
        foreach ( var reference in EpubFormat.PackageChildren( PackageDocument.Read( book ), EpubElements.Spine ) )
        {
            var idref = ( string? ) reference.Attribute( MarkupAttributes.Idref ) ?? "";
            var turn = turns[ idref ] = turns.GetValueOrDefault( idref ) + 1;
            var item = items.FirstOrDefault( candidate => candidate.Id == idref );
            var problem = item is null ? ErrorText.Format( EpubStructureErrors.StructureSpineItemNotInManifest, idref )
                : turn > 1 ? ErrorText.Format( EpubStructureErrors.StructureSpineItemRepeated, item.Href )
                : MissingFile( book, item.Path ) ?? ( item.Path is { } path && book.FindDocument( path ) is null ? ErrorText.Format( EpubStructureErrors.StructureSpineItemNotADocument, item.Href ) : null );
            nodes.Add( new( StructureNodeKind.Spine, SpinePrefix + idref + ( turn > 1 ? "#" + turn : "" ), item?.Href ?? idref, idref, item?.Path, Problem: problem ) );
        }

        return nodes.ToImmutable();
    }

    /// <summary>The entries of the table of contents with the problem the contents editor states for each; none without a table.</summary>
    private static ImmutableArray<StructureNode> ReadContents( Book book )
    {
        if ( TableOfContents.TryRead( book ) is not { } form )
            return [];
        var navigation = form.NavigationPath;

        var turns = new Dictionary<string, int>( StringComparer.Ordinal );
        return [ .. TableOfContents.Rows( book, form, form.Entries ).Select( row =>
        {
            var href = row.Entry.Href;
            var turn = turns[ href ] = turns.GetValueOrDefault( href ) + 1;
            var mark = href.IndexOf( '#' );
            var file = mark < 0 ? href : href[ .. mark ];
            var path = file.Length == 0 || Book.IsRemote( href ) ? null : Target( navigation, file );
            var fragment = mark < 0 || mark == href.Length - 1 ? null : Uri.UnescapeDataString( href[ ( mark + 1 ) .. ] );
            return new StructureNode( StructureNodeKind.Contents,
                ContentsPrefix + href + ( turn > 1 ? "#" + turn : "" ),
                row.Entry.Label,
                href,
                path,
                fragment,
                row.Entry.Depth,
                row.Problem );
        } ) ];
    }

    private static string? Target( string navigation, string file )
    {
        try
        {
            return Book.ResolvePath( navigation, file );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static string? MissingFile( Book book, string? path ) => path is null || book.Resources.ContainsKey( path ) ? null : ErrorText.Format( EpubStructureErrors.StructureFileMissing, path );
}
