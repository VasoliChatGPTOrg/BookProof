namespace Vipl.BookProof.Formatting;

/// <summary>
/// A merge of styles into a surviving one: one replacement preview per merged style and the merged user definitions that
/// leave the catalog because every reference to them moves to the survivor.
/// </summary>
public sealed class StyleMergePreview
{
    public NamedStyle Survivor { get; }

    public ImmutableArray<StyleReplacementPreview> Replacements { get; }

    public ImmutableArray<NamedStyle> Removed { get; }

    public ImmutableArray<string> DraftConflicts => [ .. Replacements.SelectMany( replacement => replacement.DraftConflicts ).Distinct( StringComparer.Ordinal ) ];

    public int Replaced => Replacements.Sum( replacement => replacement.Replaced );

    internal long Version { get; }

    internal StyleMergePreview( NamedStyle survivor, ImmutableArray<StyleReplacementPreview> replacements, ImmutableArray<NamedStyle> removed, long version )
    {
        Survivor = survivor;
        Replacements = replacements;
        Removed = removed;
        Version = version;
    }
}

/// <summary>
/// Finds styles that define the same tag with the same properties and merges chosen styles into a survivor. Styles of
/// different tags, such as a heading level and a quotation that look alike, are never proposed together; a user may still
/// select them explicitly.
/// </summary>
internal static class StyleMerge
{
    internal static ImmutableArray<ImmutableArray<NamedStyle>> Candidates( Book book ) =>
    [
        .. BookStyles.Catalog( book )
            .GroupBy( style => ( style.Tag, Properties: string.Join( ';', style.Properties.OrderBy( pair => pair.Key, StringComparer.Ordinal ).Select( pair => pair.Key + ':' + pair.Value ) ) ) )
            .Where( group => group.Count() > 1 )
            .Select( group => group.ToImmutableArray() )
    ];

    internal static StyleMergePreview Preview( Book book, string survivorId, IReadOnlyCollection<string> mergedIds, IEnumerable<string> draftPaths, long version )
    {
        if ( mergedIds.Count == 0 || mergedIds.Contains( survivorId ) )
        {
            throw new BookOperationRefusedException( FormattingText.ChooseStylesToMerge );
        }

        var drafts = draftPaths.ToArray();
        var replacements = mergedIds.Select( id => StyleReplacement.Preview( book, id, survivorId, null, drafts, version ) ).ToImmutableArray();
        var removed = replacements
            .Where( replacement => BookStyles.IsUserStyle( replacement.Source ) && replacement.Matches.All( match => match.Replaced ) )
            .Select( replacement => replacement.Source )
            .ToImmutableArray();
        return new( replacements[ 0 ].Target, replacements, removed, version );
    }

    internal static void Apply( Book book, StyleMergePreview preview )
    {
        StyleReplacement.RequireChange( preview.DraftConflicts, preview.Replaced > 0 || !preview.Removed.IsEmpty );
        foreach ( var replacement in preview.Replacements.Where( replacement => replacement.Replaced > 0 ) )
        {
            StyleReplacement.Replace( book, replacement );
        }

        if ( !preview.Removed.IsEmpty )
        {
            BookStyles.RemoveDefinitions( book, [ .. preview.Removed.Select( style => style.Id ) ] );
        }
    }
}
