namespace Vipl.BookProof.Preparation;

/// <summary>
/// How the print output marks each detected chapter start. The members follow the choices of the <c>chapterMark</c>
/// print setting: <c>none</c>, <c>page-break</c>, <c>rule</c>, <c>both</c>, <c>recto</c> and <c>verso</c>.
/// </summary>
public enum ChapterMark
{
    /// <summary>Chapters are detected and listed, but the output adds no break and no rule for them.</summary>
    None,

    /// <summary>Each chapter starts on a new page.</summary>
    PageBreak,

    /// <summary>A horizontal rule is drawn above each chapter start, which stays on the page where it falls.</summary>
    Rule,

    /// <summary>Each chapter starts on a new page, below a horizontal rule.</summary>
    Both,

    /// <summary>Each chapter starts on the next right-hand (odd) page; a blank left-hand page is added when needed.</summary>
    Recto,

    /// <summary>Each chapter starts on the next left-hand (even) page; a blank right-hand page is added when needed.</summary>
    Verso
}

/// <summary>The break the print output places before an element.</summary>
public enum OutputBreak
{
    None,

    /// <summary>The element starts the next page.</summary>
    Page,

    /// <summary>The element starts the next right-hand (odd) page.</summary>
    Recto,

    /// <summary>The element starts the next left-hand (even) page.</summary>
    Verso
}

/// <summary>
/// The structure detection settings of a print profile, named after their settings: <c>chapterXpath</c> finds chapter
/// starts, <c>chapterMark</c> says how the output marks them, <c>breakXpath</c> finds further elements that start a new
/// page, <c>startXpath</c> finds where reading starts and <c>removeFirstImage</c> leaves the first image out of the
/// output. An empty expression or <see cref="StructureXPath.Off"/> turns its detection off.
/// </summary>
public sealed record StructureDetectionOptions( string ChapterXpath, ChapterMark ChapterMark, string BreakXpath, string StartXpath, bool RemoveFirstImage );

/// <summary>
/// An element the print output marks: a chapter start, an element that starts a new page, or both. An element that is
/// both receives one break, the chapter's when its mark has one, so that a recto or verso start keeps its side.
/// </summary>
public sealed record OutputMark( StructureMatch Element, bool Chapter, bool Rule, OutputBreak Break )
{
    internal static OutputMark Of( StructureMatch element, bool chapter, bool breakBefore, ChapterMark mark )
    {
        var chapterBreak = !chapter ? OutputBreak.None : mark switch
        {
            ChapterMark.PageBreak or ChapterMark.Both => OutputBreak.Page,
            ChapterMark.Recto => OutputBreak.Recto,
            ChapterMark.Verso => OutputBreak.Verso,
            _ => OutputBreak.None
        };
        var outputBreak = chapterBreak == OutputBreak.None && breakBefore ? OutputBreak.Page : chapterBreak;
        return new( element, chapter, chapter && mark is ChapterMark.Rule or ChapterMark.Both, outputBreak );
    }
}

/// <summary>The first image of the book that the output leaves out, with its source reference as written.</summary>
public sealed record OutputImageRemoval( StructureMatch Image, string Source );

/// <summary>
/// The structure the print output applies, derived from the book without changing it: the marked elements in reading
/// order, where reading starts, the image left out and the documents that could not be read. The book's own table of
/// contents, navigation and sources stay as they are; only the print pipeline reads this model.
/// </summary>
public sealed record OutputStructure( ImmutableArray<OutputMark> Marks, StructureMatch? Start, OutputImageRemoval? RemovedImage, ImmutableArray<StructureDocumentProblem> Unreadable )
{
    /// <summary>The detected chapter starts in reading order.</summary>
    public IEnumerable<OutputMark> Chapters => Marks.Where( mark => mark.Chapter );
}
