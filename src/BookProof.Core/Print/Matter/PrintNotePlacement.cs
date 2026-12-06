namespace Vipl.BookProof.Core;

/// <summary>Where a print sets the footnotes of the book (<c>footnotePlacement</c>, #460).</summary>
public enum PrintNotePlacement
{
    /// <summary>
    /// The profile states nothing: footnotes are set at the foot of the page of their call, as the print engine has done
    /// since #522. The registry's default value names <c>at-source</c> instead; until that is decided, an unstated
    /// profile keeps the behaviour its tests describe.
    /// </summary>
    Unstated,

    /// <summary>Every note stays where the book has it.</summary>
    AtSource,

    /// <summary>A footnote is set at the foot of the page its call lands on.</summary>
    BottomOfPage,

    /// <summary>The footnotes of a document follow its text, in the order of their calls.</summary>
    EndOfChapter,

    /// <summary>The footnotes of every document follow the last document, in the order of their calls.</summary>
    EndOfBook
}

/// <summary>Reads where a profile sets footnotes.</summary>
public static class PrintNotePlacements
{
    private const string SettingKey = "footnotePlacement";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ SettingKey ];

    public static PrintNotePlacement Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        if ( !PrintProfiles.States( profile, SettingKey ) )
            return PrintNotePlacement.Unstated;
        return PrintProfiles.Value( profile, SettingKey ).Text switch
        {
            "bottom-of-page" => PrintNotePlacement.BottomOfPage,
            "end-of-chapter" => PrintNotePlacement.EndOfChapter,
            "end-of-book" => PrintNotePlacement.EndOfBook,
            _ => PrintNotePlacement.AtSource
        };
    }
}
