using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Which OCR heuristics run and how they are tuned. Every rule is off unless it is enabled here; <see cref="FromProfile"/> reads
/// the print profile's heuristic settings, whose master switch is off by default as well.
/// </summary>
/// <param name="UnwrapFactor">
/// The share of the median block length (0 to 1) a block must reach before its missing sentence end counts as a line that ran to
/// the margin; lower values unwrap shorter lines with full confidence.
/// </param>
/// <param name="SceneReplacement">
/// The marker text a detected scene break is rewritten to inside its own paragraph; empty writes a thematic break
/// (<c>hr</c>) with <paramref name="SceneBreakClass"/> instead.
/// </param>
/// <param name="SceneBreakClass">The class of a written thematic break; empty writes none.</param>
public sealed record OcrHeuristicOptions( bool Unwrap = false,
    double UnwrapFactor = OcrHeuristicOptions.DefaultUnwrapFactor,
    bool Dehyphenate = false,
    bool BlankParagraphs = false,
    bool SceneBreaks = false,
    string SceneReplacement = "",
    string SceneBreakClass = OcrHeuristicOptions.DefaultSceneBreakClass,
    bool DetectHeadings = false,
    bool EntityIndent = false,
    bool RenumberHeadings = false,
    bool Italicize = false )
{
    /// <summary>The print profile's default, just below the median line length.</summary>
    public const double DefaultUnwrapFactor = 0.4;

    private const string DefaultSceneBreakClass = "scene-break";

    /// <summary>A scene break marker is a short ornament, not a passage.</summary>
    public const int MaximumSceneReplacementLength = 32;

    private const string HeuristicsKey = "heuristics";
    private const string UnwrapKey = "unwrap";
    private const string UnwrapFactorKey = "unwrapFactor";
    private const string DehyphenateKey = "dehyphenate";
    private const string BlankParagraphsKey = "blankParas";
    private const string SceneBreaksKey = "sceneBreaks";
    private const string SceneReplacementKey = "sceneReplacement";
    private const string DetectHeadingsKey = "detectHeadings";
    private const string EntityIndentKey = "entityIndent";
    private const string RenumberHeadingsKey = "renumberHeadings";
    private const string ItalicizeKey = "italicize";

    public static OcrHeuristicOptions Disabled { get; } = new();

    public bool Enables( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => Unwrap,
        HeuristicRule.Dehyphenate => Dehyphenate,
        HeuristicRule.BlankParagraphs => BlankParagraphs,
        HeuristicRule.SceneBreaks => SceneBreaks,
        HeuristicRule.Headings => DetectHeadings,
        HeuristicRule.EntityIndent => EntityIndent,
        HeuristicRule.RenumberHeadings => RenumberHeadings,
        HeuristicRule.Italicize => Italicize,
        _ => false
    };

    public bool AnyEnabled => Enum.GetValues<HeuristicRule>().Any( Enables );

    /// <summary>
    /// The heuristics a print profile states: none while its heuristic processing switch is off, otherwise each rule's own
    /// toggle with the unwrap factor and scene break replacement it holds.
    /// </summary>
    public static OcrHeuristicOptions FromProfile( PrintProfile profile )
    {
        if ( !PrintProfiles.Value( profile, HeuristicsKey ).Flag )
            return Disabled;

        return new( Unwrap: Flag( UnwrapKey ),
            UnwrapFactor: ( double ) PrintProfiles.Value( profile, UnwrapFactorKey ).Number,
            Dehyphenate: Flag( DehyphenateKey ),
            BlankParagraphs: Flag( BlankParagraphsKey ),
            SceneBreaks: Flag( SceneBreaksKey ),
            SceneReplacement: PrintProfiles.Value( profile, SceneReplacementKey ).Text.Trim(),
            DetectHeadings: Flag( DetectHeadingsKey ),
            EntityIndent: Flag( EntityIndentKey ),
            RenumberHeadings: Flag( RenumberHeadingsKey ),
            Italicize: Flag( ItalicizeKey ) );

        bool Flag( string key ) => PrintProfiles.Value( profile, key ).Flag;
    }

    /// <exception cref="ArgumentOutOfRangeException">The unwrap factor is outside 0 to 1.</exception>
    /// <exception cref="ArgumentException">The scene break class holds a control character.</exception>
    /// <exception cref="InvalidDataException">The scene break replacement is too long or holds a control character.</exception>
    internal void Validate()
    {
        if ( UnwrapFactor is not ( >= 0 and <= 1 ) )
        {
            throw new ArgumentOutOfRangeException( nameof( UnwrapFactor ), UnwrapFactor, null );
        }

        if ( SceneReplacement.Length > MaximumSceneReplacementLength || SceneReplacement.Any( char.IsControl ) )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.HeuristicSceneReplacementInvalid, MaximumSceneReplacementLength ) );
        }

        if ( SceneBreakClass.Any( char.IsControl ) )
        {
            throw new ArgumentException( null, nameof( SceneBreakClass ) );
        }
    }
}
