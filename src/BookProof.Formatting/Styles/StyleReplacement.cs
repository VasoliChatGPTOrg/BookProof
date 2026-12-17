using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>An element whose class reference a style replacement changes, or skips because the target style needs another tag.</summary>
public sealed record StyleReplacementMatch( string Path, int BlockIndex, string Tag, string Excerpt, bool Replaced );

/// <summary>
/// The elements of the scope that carry the source style's class and the documents whose pending drafts block the
/// replacement. A null path means the entire book.
/// </summary>
public sealed class StyleReplacementPreview
{
    public NamedStyle Source { get; }

    public NamedStyle Target { get; }

    public string? Path { get; }

    public ImmutableArray<StyleReplacementMatch> Matches { get; }

    public ImmutableArray<string> DraftConflicts { get; }

    public int Replaced => Matches.Count( match => match.Replaced );

    internal long Version { get; }

    internal StyleReplacementPreview( NamedStyle source, NamedStyle target, string? path, ImmutableArray<StyleReplacementMatch> matches,
        ImmutableArray<string> draftConflicts, long version )
    {
        Source = source;
        Target = target;
        Path = path;
        Matches = matches;
        DraftConflicts = draftConflicts;
        Version = version;
    }
}

/// <summary>
/// Replaces one style's class with another's on the elements that carry it. Other classes, inline style attributes and
/// generated overrides stay on each element; an element whose tag the target selector does not match is left alone.
/// </summary>
internal static class StyleReplacement
{
    internal static StyleReplacementPreview Preview( Book book, string sourceId, string targetId, string? path, IEnumerable<string> draftPaths, long version )
    {
        var catalog = BookStyles.Catalog( book );
        var source = catalog.FirstOrDefault( style => style.Id == sourceId ) ?? throw new BookOperationRefusedException( StyleEngineErrors.TheNamedStyleNoLongerExists );
        var target = catalog.FirstOrDefault( style => style.Id == targetId ) ?? throw new BookOperationRefusedException( StyleEngineErrors.TheNamedStyleNoLongerExists );
        if ( source.ClassName == target.ClassName )
        {
            throw new BookOperationRefusedException( FormattingText.ChooseADifferentReplacementStyle );
        }

        var documents = Scope( book, path ).ToArray();
        var matches = documents.SelectMany( document => Matches( document, source, target ) );
        var conflicts = draftPaths.Where( draft => documents.Any( document => document.Path == draft ) ).Order( StringComparer.Ordinal );
        return new( source, target, path, [ .. matches ], [ .. conflicts ], version );
    }

    internal static void Apply( Book book, StyleReplacementPreview preview )
    {
        RequireChange( preview.DraftConflicts, preview.Replaced > 0 );
        Replace( book, preview );
    }

    /// <summary>Refuses a replacement or merge whose scope has pending drafts or that would change nothing.</summary>
    internal static void RequireChange( ImmutableArray<string> draftConflicts, bool changes )
    {
        if ( !draftConflicts.IsEmpty )
        {
            throw new BookOperationRefusedException( ErrorText.Format( FormattingText.StyleReplacementBlockedByDrafts, string.Join( ", ", draftConflicts ) ) );
        }

        if ( !changes )
        {
            throw new BookOperationRefusedException( FormattingText.NoStyleReferencesToReplace );
        }
    }

    /// <summary>Changes the previewed class references; callers have already refused drafts and empty replacements.</summary>
    internal static void Replace( Book book, StyleReplacementPreview preview )
    {
        foreach ( var document in Scope( book, preview.Path ).Where( document => preview.Matches.Any( match => match.Replaced && match.Path == document.Path ) ) )
        {
            document.Edit( dom =>
            {
                foreach ( var element in Replaceable( DocumentBlocks.GetBlocks( dom ), preview.Source, preview.Target ).Select( entry => entry.Element ) )
                {
                    element.ClassList.Remove( preview.Source.ClassName );
                    element.ClassList.Add( preview.Target.ClassName );
                }
            } );
        }
    }

    private static IEnumerable<ContentDocument> Scope( Book book, string? path ) => path is null
        ? book.AllDocuments
        : [ book.FindDocument( path ) ?? throw new BookOperationRefusedException( StyleEngineErrors.SelectAnXHTMLParagraph ) ];

    private static IEnumerable<StyleReplacementMatch> Matches( ContentDocument document, NamedStyle source, NamedStyle target )
    {
        var blocks = DocumentBlocks.GetBlocks( document.Dom );
        var replaceable = Replaceable( blocks, source, target ).Select( entry => entry.Element ).ToHashSet();
        return Carriers( blocks, source ).Select( entry => new StyleReplacementMatch( document.Path, entry.Block, entry.Element.LocalName,
            StyleUsage.Excerpt( entry.Element ), replaceable.Contains( entry.Element ) ) );
    }

    private static IEnumerable<( int Block, IElement Element )> Replaceable( IReadOnlyList<IElement> blocks, NamedStyle source, NamedStyle target ) =>
        Carriers( blocks, source ).Where( entry => target.Tag is null || entry.Element.LocalName == target.Tag );

    private static IEnumerable<( int Block, IElement Element )> Carriers( IReadOnlyList<IElement> blocks, NamedStyle source )
    {
        var seen = new HashSet<IElement>();
        for ( var index = 0; index < blocks.Count; index ++ )
        {
            foreach ( var element in blocks[ index ].Descendants<IElement>().Prepend( blocks[ index ] ) )
            {
                if ( element.ClassList.Contains( source.ClassName ) && seen.Add( element ) )
                {
                    yield return ( index, element );
                }
            }
        }
    }
}
