using System.Globalization;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>A row of a list in the Structure pane. It holds only its text, so a reading that changes no row leaves the list as it is.</summary>
internal sealed record StructureRow( string Id, string Text, int Depth = 0, string? Problem = null )
{
    public override string ToString() => Problem is null ? Text : ControlsText.Format( EpubStructureText.StructureOverviewProblemRow, Text, Problem );
}

/// <summary>What the Structure pane says about a reading of the book (#463).</summary>
internal static class StructureRows
{
    /// <summary>The nodes of one structure. A file of the manifest also says how many of its links are broken.</summary>
    public static StructureRow[] Nodes( StructureReading reading, StructureNodeKind kind )
    {
        var broken = reading.References.All
            .Where( reference => reference.Broken is not null )
            .CountBy( reference => reference.From )
            .ToDictionary( StringComparer.Ordinal );
        return [ .. reading.Structure.Of( kind ).Select( ( node, index ) => new StructureRow( node.Id,
            kind == StructureNodeKind.Spine ? ControlsText.Format( EpubStructureText.StructureOverviewSpineRow, index + 1, node.Label ) : node.Label,
            node.Depth,
            node.Problem ?? ( kind == StructureNodeKind.Manifest && node.Path is { } path && broken.TryGetValue( path, out var count )
                ? ControlsText.Format( EpubStructureText.StructureBrokenLinks, count )
                : null ) ) ) ];
    }

    public static StructureRow[] Blocks( ChapterContent content ) =>
        [ .. content.Blocks.Select( ( block, index ) => new StructureRow( index.ToString( CultureInfo.InvariantCulture ), Joined( DomNode.Of( block, 0 ).Label, content.Excerpt( block ) ) ) ) ];

    /// <summary>
    /// The links of a file with their places: the broken ones that concern it one by one, and then all links between it and each file that it uses
    /// or that uses it.
    /// </summary>
    public static ImmutableArray<( StructureRow Row, FileReference[] Places )> Links( StructureReading reading, string path )
    {
        var links = reading.References.All
            .Where( reference => reference.From == path || reference.Target == path )
            .ToLookup( reference => reference.Broken is null );
        return
        [
            .. links[ false ].Select( reference => ( new StructureRow( $"broken:{reference.From}:{reference.Start}",
                reference.From == path ? reference.Value : ControlsText.Format( EpubStructureText.StructureLinkFrom, reference.Value, reference.From ),
                Problem: Problem( reference ) ), new[] { reference } ) ),
            .. Files( "uses:", EpubStructureText.StructureUses, links[ true ].Where( reference => reference.From == path ).GroupBy( reference => reference.Target ) ),
            .. Files( "used:", EpubStructureText.StructureUsedBy, links[ true ].Where( reference => reference.Target == path ).GroupBy( reference => reference.From ) )
        ];

        static IEnumerable<( StructureRow, FileReference[] )> Files( string id, string text, IEnumerable<IGrouping<string, FileReference>> files ) => files
            .OrderBy( file => file.Key, StringComparer.Ordinal )
            .Select( file => ( new StructureRow( id + file.Key, ControlsText.Format( text, file.Key, file.Count() ) ), file.ToArray() ) );
    }

    private static string Problem( FileReference reference ) => reference.Broken == BrokenReference.File
        ? ErrorText.Format( EpubStructureErrors.StructureFileMissing, reference.Target )
        : ErrorText.Format( EpubStructureErrors.StructureElementMissing, reference.Target, reference.ElementId );

    /// <summary>What the package says about a file, and the title and the language that a document is read with.</summary>
    public static string Details( StructureReading reading, string path, ChapterContent? content )
    {
        var file = Joined( path,
            reading.Structure.Leading( StructureNodeKind.Manifest, path ).FirstOrDefault()?.Detail,
            reading.Structure.Leading( StructureNodeKind.Spine, path ).FirstOrDefault()?.Detail );
        if ( reading.Book.FindDocument( path ) is not { } document )
            return file;
        var language = content?.Language ?? reading.Book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value;
        return Joined( file,
            ControlsText.Format( EpubStructureText.StructureTitle, document.Title ),
            language is null ? null : ControlsText.Format( EpubStructureText.StructureLanguage, language ) );
    }

    private static string Joined( params string?[] parts ) => string.Join( " · ", parts.Where( part => !string.IsNullOrEmpty( part ) ) );
}
