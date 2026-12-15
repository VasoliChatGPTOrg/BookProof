using System.Collections.Frozen;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Finds running-text paragraphs that hold only a scene break ornament, such as <c>***</c>, <c>* * *</c>, <c>⁂</c>, <c>#</c> or
/// <c>~</c>, and proposes the configured replacement: a thematic break that keeps the paragraph's ID and other attributes, or
/// the configured marker text inside the unchanged paragraph. A paragraph whose descendants carry an ID, a link or a page
/// marker is left alone, because neither replacement could keep them.
/// </summary>
/// <remarks>
/// A marker of three or more ornaments, an asterism, a fleuron or a lone <c>#</c> is unambiguous; a shorter marker could be
/// ordinary text and lowers the confidence, as does a marker that does not stand between two text paragraphs.
/// </remarks>
internal static class SceneBreakHeuristic
{
    /// <summary>An ornament line is short; a longer run of symbols is a rule drawn with characters or ordinary text.</summary>
    private const int MaximumMarkerLength = 16;

    /// <summary>Repeating this many ornaments is a deliberate scene break.</summary>
    private const int UnambiguousRepetition = 3;

    private static readonly FrozenSet<char> Ornaments = "*∗✱✲✳✴✵✶✷✸✹✺✻✼✽❋⁂#~∼•◦·⋅◊◇◆♦❖❦❧☙⸙★☆".ToFrozenSet();

    private static readonly FrozenSet<char> UnambiguousOrnaments = "⁂❦❧☙⸙#".ToFrozenSet();

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, HeuristicBookContext context, CancellationToken ct )
    {
        var options = context.Options;
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( !IsMarker( block ) )
                continue;

            var source = document.Source;
            var element = block.Element;
            var before = source[ element.Start .. element.End ];
            var after = options.SceneReplacement.Length == 0
                ? HeuristicMarkup.ThematicBreak( source, element, options.SceneBreakClass )
                : HeuristicMarkup.ReplaceContent( source, element, options.SceneReplacement );
            if ( after == before )
                continue;

            var marker = block.VisibleText;
            List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.SceneMarker, true, marker ) ];
            if ( !IsUnambiguous( marker.Replace( " ", "", StringComparison.Ordinal ) ) )
            {
                evidence.Add( new( HeuristicEvidenceKind.AmbiguousMarker, false, marker ) );
            }

            evidence.Add( IsText( document.BlockAt( document.PreviousSibling( block.Index ) ) ) && IsText( document.BlockAt( document.NextSibling( block.Index ) ) )
                ? new( HeuristicEvidenceKind.BetweenParagraphs, true )
                : new( HeuristicEvidenceKind.NotBetweenParagraphs, false ) );
            yield return new( HeuristicRule.SceneBreaks,
                HeuristicAction.ReplaceSceneBreak,
                document.Path,
                element.Start,
                element.End - element.Start,
                before,
                after,
                HeuristicEvidence.Grade( evidence ),
                [ .. evidence ],
                marker );
        }
    }

    /// <summary>A running-text paragraph or text division whose visible text is only ornaments and spaces.</summary>
    private static bool IsMarker( HeuristicTextBlock block )
    {
        if ( block is not { RunningText: true, IsLine: true, IsBlank: false, HasEmbeddedContent: false, HasMarkedDescendant: false, HasOpaqueMarkup: false } )
            return false;

        var ornaments = block.VisibleText.Replace( " ", "", StringComparison.Ordinal );
        return ornaments.Length <= MaximumMarkerLength && ornaments.All( Ornaments.Contains );
    }

    private static bool IsUnambiguous( string ornaments ) => ornaments.Length >= UnambiguousRepetition || ornaments.Length == 1 && UnambiguousOrnaments.Contains( ornaments[ 0 ] );

    private static bool IsText( HeuristicTextBlock? block ) => block is { RunningText: true, IsLine: true, IsBlank: false } && !IsMarker( block );
}
