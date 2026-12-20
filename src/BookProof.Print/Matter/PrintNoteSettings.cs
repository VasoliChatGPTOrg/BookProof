namespace Vipl.BookProof.Print;

/// <summary>
/// Where a print sets the footnotes of the book (<c>footnotePlacement</c>, #460, #594). A footnote is a note the book marks
/// as one (<c>epub:type="footnote"</c> or <c>role="doc-footnote"</c>) that a note reference of its own document calls.
/// Policy (#594): a profile that states nothing sets footnotes at the foot of the page of their call, the behaviour #522
/// specified and the registry's default names; <see cref="AtSource"/> applies only where a profile states it. Endnotes,
/// uncalled notes and notes in another document are never moved: an endnote is already where its author collected it.
/// </summary>
public enum PrintNotePlacement
{
    /// <summary>A footnote is set at the foot of the page its call lands on; the default.</summary>
    BottomOfPage,

    /// <summary>Every note stays where the book has it.</summary>
    AtSource,

    /// <summary>The footnotes of a document follow its text, in the order of their calls, under the notes heading.</summary>
    EndOfChapter,

    /// <summary>The footnotes of every document follow the last document, in the order of their calls, under the notes heading and the title of their chapter.</summary>
    EndOfBook
}

/// <summary>How a print numbers the footnotes it sets (<c>footnoteNumbering</c>, #594).</summary>
public enum PrintNoteNumbering
{
    /// <summary>Every call keeps the label the book gives it; the default.</summary>
    Source,

    /// <summary>The numbered calls of each chapter count again from one.</summary>
    PerChapter,

    /// <summary>The numbered calls count on through the book.</summary>
    Continuous
}

/// <summary>
/// The footnote settings of a print profile (#460, #594), named after their settings: <c>footnotePlacement</c> places the
/// footnotes, <c>footnoteNumbering</c> numbers them and <c>footnoteTitle</c> is the heading of the notes a print collects
/// behind a chapter or behind the book, which an empty title leaves out. Numbering follows the canonical renumbering of
/// <see cref="FootnoteNumbering"/>, only in the print's copy: the first run of digits of each call changes, a note called
/// several times keeps one number, its backlinks to the call show the same number, and a call without digits keeps its
/// symbol and takes no number. The book itself is never changed.
/// </summary>
public sealed record PrintNoteSettings( PrintNotePlacement Placement, PrintNoteNumbering Numbering, string Title )
{
    /// <summary>The setting that heads the notes a print collects.</summary>
    public const string TitleKey = "footnoteTitle";

    private const string PlacementKey = "footnotePlacement", NumberingKey = "footnoteNumbering";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ PlacementKey, NumberingKey, TitleKey ];

    /// <summary>Whether the footnotes leave the text for a collection behind their chapter or behind the book.</summary>
    public bool Collects => Placement is PrintNotePlacement.EndOfChapter or PrintNotePlacement.EndOfBook;

    public static PrintNoteSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var placement = PrintProfiles.Value( profile, PlacementKey ).Text switch
        {
            "at-source" => PrintNotePlacement.AtSource,
            "end-of-chapter" => PrintNotePlacement.EndOfChapter,
            "end-of-book" => PrintNotePlacement.EndOfBook,
            _ => PrintNotePlacement.BottomOfPage
        };
        var numbering = PrintProfiles.Value( profile, NumberingKey ).Text switch
        {
            "per-chapter" => PrintNoteNumbering.PerChapter,
            "continuous" => PrintNoteNumbering.Continuous,
            _ => PrintNoteNumbering.Source
        };
        return new( placement, numbering, PrintProfiles.Value( profile, TitleKey ).Text.Trim() );
    }
}
