using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Preparation;

/// <summary>What a match of a structure review stands for in the print output.</summary>
public enum StructureReviewRole
{
    /// <summary>A chapter start that <c>chapterXpath</c> selects, marked as <c>chapterMark</c> says.</summary>
    Chapter,

    /// <summary>An element that <c>breakXpath</c> selects and no chapter start shares: the output breaks the page before it.</summary>
    PageBreak,

    /// <summary>The first element <c>startXpath</c> selects: where reading starts.</summary>
    Start,

    /// <summary>The first image, which <c>removeFirstImage</c> proposes to leave out of the output.</summary>
    RemovedImage,

    /// <summary>An element a contents level expression (<c>tocLevel1</c> to <c>tocLevel3</c>) selects.</summary>
    ContentsLevel
}

/// <summary>
/// One match a structure review lists, numbered from 1 in reading order: its role, the element with its source anchor, the
/// output mark of a chapter start or page break, and the contents level of a level match (0 for any other role).
/// </summary>
public sealed record StructureReviewEntry( int Number, StructureReviewRole Role, StructureMatch Match, OutputMark? Mark, int Level );

/// <summary>
/// The structure settings of a print profile that a structure review (#453) previews and stores: the detection options of
/// the output (<c>chapterXpath</c>, <c>chapterMark</c>, <c>breakXpath</c>, <c>startXpath</c>, <c>removeFirstImage</c>) and
/// the contents level expressions <c>tocLevel1</c> to <c>tocLevel3</c>. Two options are equal when every setting is.
/// </summary>
public sealed record StructureReviewOptions( StructureDetectionOptions Detection, ImmutableArray<string> LevelXPaths )
{
    private const string ChapterXPathKey = "chapterXpath", ChapterMarkKey = "chapterMark", BreakXPathKey = "breakXpath", StartXPathKey = "startXpath",
        RemoveFirstImageKey = "removeFirstImage";

    /// <summary>The <c>chapterMark</c> choices in the order of <see cref="ChapterMark"/>.</summary>
    public static ImmutableArray<string> ChapterMarkChoices { get; } = [ "none", "page-break", "rule", "both", "recto", "verso" ];

    /// <summary>The settings as <paramref name="profile"/> resolves them, expressions without surrounding whitespace.</summary>
    public static StructureReviewOptions Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var mark = ChapterMarkChoices.IndexOf( Text( ChapterMarkKey ) );
        var detection = new StructureDetectionOptions( Text( ChapterXPathKey ),
            mark < 0 ? ChapterMark.None : ( ChapterMark ) mark,
            Text( BreakXPathKey ),
            Text( StartXPathKey ),
            PrintProfiles.Value( profile, RemoveFirstImageKey ).Flag );
        return new( detection, [ .. PrintContentsSettings.LevelKeys.Select( Text ) ] );

        string Text( string key ) => PrintProfiles.Value( profile, key ).Text.Trim();
    }

    /// <summary>
    /// <paramref name="profile"/> stating these settings as a person's edits. A setting the profile already resolves to the
    /// same value is left as it is, so the same instance returns when nothing differs.
    /// </summary>
    /// <exception cref="InvalidDataException">A setting does not accept its value; the message names the setting.</exception>
    public PrintProfile WriteTo( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        List<( string Key, PrintSettingValue Value )> settings =
        [
            ( ChapterXPathKey, PrintSettingValue.Of( Detection.ChapterXpath ) ),
            ( ChapterMarkKey, PrintSettingValue.Of( ChapterMarkChoices[ ( int ) Detection.ChapterMark ] ) ),
            ( BreakXPathKey, PrintSettingValue.Of( Detection.BreakXpath ) ),
            ( StartXPathKey, PrintSettingValue.Of( Detection.StartXpath ) ),
            ( RemoveFirstImageKey, PrintSettingValue.Of( Detection.RemoveFirstImage ) ),
            .. PrintContentsSettings.LevelKeys.Zip( LevelXPaths, ( key, expression ) => ( key, PrintSettingValue.Of( expression ) ) )
        ];
        return settings
            .Where( setting => PrintProfiles.Value( profile, setting.Key ) != setting.Value )
            .Aggregate( profile, ( edited, setting ) => PrintProfiles.Edit( edited, setting.Key, setting.Value ) );
    }

    public bool Equals( StructureReviewOptions? other ) => other is not null && Detection == other.Detection && LevelXPaths.SequenceEqual( other.LevelXPaths );

    public override int GetHashCode() => LevelXPaths.Aggregate( Detection.GetHashCode(), HashCode.Combine );
}

/// <summary>
/// What a structure review found in copies of the Revision's spine documents, without changing the book: the output
/// structure, the elements each contents level selects, every match in reading order and the documents that could not be
/// read. The sources stay with the preview so that each match can be shown in its source.
/// </summary>
public sealed record StructureReviewPreview( StructureReviewOptions Options,
    OutputStructure Output,
    ImmutableArray<int> LevelCounts,
    ImmutableArray<StructureReviewEntry> Entries,
    ImmutableArray<StructureSource> Sources,
    ImmutableArray<StructureDocumentProblem> Unreadable )
{
    public int Count( StructureReviewRole role ) => Entries.Count( entry => entry.Role == role );

    /// <summary>
    /// The source around the start tag of match <paramref name="number"/>, with <paramref name="context"/> characters on each
    /// side, and the start tag inside it.
    /// </summary>
    public ( string Text, SourceTextRange StartTag ) SourceAround( int number, int context )
    {
        ArgumentOutOfRangeException.ThrowIfNegative( context );
        var match = Entries[ number - 1 ].Match;
        var source = Sources.First( candidate => candidate.Path == match.Anchor.Path ).Source;
        var close = source.IndexOf( '>', match.SourceOffset );
        return TextTransformSelection.Excerpt( source, match.SourceOffset, close < 0 ? source.Length : close + 1, context );
    }
}

/// <summary>
/// Previews the structure settings of a print profile over the spine documents of a book (#453): the chapter starts and page
/// breaks the output marks, where reading starts, the image the output leaves out and the contents entries of each level,
/// all anchored in their source. It reads captured copies and never changes the book, its drafts or its table of contents.
/// Every expression is refused with its localized reason when it is invalid or matches more elements than a limit of
/// <see cref="StructureDetection"/> keeps, because the output would need every one.
/// </summary>
public static class StructureReview
{
    /// <exception cref="InvalidDataException">An expression is refused or reaches a limit; the message names it.</exception>
    public static StructureReviewPreview Preview( ImmutableArray<StructureSource> sources, StructureReviewOptions options, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( options );
        var output = StructureDetection.Detect( sources, options.Detection, ct );
        List<( StructureReviewRole Role, StructureMatch Match, OutputMark? Mark, int Level )> found =
            [ .. output.Marks.Select( mark => ( mark.Chapter ? StructureReviewRole.Chapter : StructureReviewRole.PageBreak, mark.Element, ( OutputMark? ) mark, 0 ) ) ];
        if ( output.Start is { } start )
        {
            found.Add( ( StructureReviewRole.Start, start, null, 0 ) );
        }

        if ( output.RemovedImage is { } image )
        {
            found.Add( ( StructureReviewRole.RemovedImage, image.Image, null, 0 ) );
        }

        var unreadable = output.Unreadable.ToList();
        var counts = ImmutableArray.CreateBuilder<int>();
        for ( var level = 1; level <= options.LevelXPaths.Length; level ++ )
        {
            var selected = StructureDetection.Preview( sources, options.LevelXPaths[ level - 1 ], ct );
            if ( selected.LimitReached )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.XPathMatchLimitReached, selected.Selector.Expression, StructureDetection.MaximumMatchesPerDocument,
                    StructureDetection.MaximumMatches ) );
            }

            var depth = level;
            counts.Add( selected.Total );
            found.AddRange( selected.Matches.Select( match => ( StructureReviewRole.ContentsLevel, match, ( OutputMark? ) null, depth ) ) );
            unreadable.AddRange( selected.Unreadable );
        }

        var order = sources.Select( ( source, index ) => ( source.Path, index ) ).ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );
        var entries = found
            .OrderBy( item => order[ item.Match.Anchor.Path ] )
            .ThenBy( item => item.Match.SourceOffset )
            .ThenBy( item => item.Role )
            .ThenBy( item => item.Level )
            .Select( ( item, index ) => new StructureReviewEntry( index + 1, item.Role, item.Match, item.Mark, item.Level ) );
        return new( options, output, counts.ToImmutable(), [ .. entries ], sources, [ .. unreadable.DistinctBy( problem => problem.Path ) ] );
    }
}
