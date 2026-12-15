namespace Vipl.BookProof.Preparation;

/// <summary>
/// Weighs the split words that the OCR line-wrap review (<see cref="OcrHyphenation"/>) finds against the rest of the book, and
/// applies the same detection where an OCR split ended a paragraph inside a word. Each split word is either joined or keeps its
/// hyphen; the line end itself is always repaired.
/// </summary>
/// <remarks>
/// The form that occurs more often elsewhere in the book wins: the joined word drops the hyphen and the hyphenated form keeps
/// it, with high confidence when the other form never occurs and medium confidence when both do or a compound prefix speaks
/// against joining. Equal non-zero counts keep the hyphen with low confidence. When neither form occurs, a compound prefix keeps
/// the hyphen with medium confidence; otherwise only the absence of the hyphenated form supports joining, which is reported with
/// low confidence. As in the line-wrap review, a cut that markup interrupts is left alone.
/// </remarks>
internal static class DehyphenationHeuristic
{
    private sealed record Decision( HeuristicAction Action, HeuristicConfidence Confidence, ImmutableArray<HeuristicEvidence> Evidence, string Word );

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, HeuristicBookContext context, CancellationToken ct )
    {
        var source = document.Source;
        foreach ( var group in TypographyText.Read( source, 0, source.Length, "", ct ) )
        {
            foreach ( var wrap in OcrHyphenation.LineWraps( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                var cut = group.Ranges( wrap.Start, wrap.Length );
                if ( cut.Length == 1 )
                {
                    yield return Proposal( document, Decide( context, wrap ), group.Origins[ wrap.Start ], cut[ 0 ].Offset + cut[ 0 ].Length, "" );
                }
            }
        }

        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( HeuristicMarkup.SplitContinuation( document, block, context ) is { } next && AcrossBlocks( document, context, block, next ) is { } joined )
            {
                yield return joined;
            }
        }
    }

    /// <summary>
    /// A paragraph that ends inside a word and the next one that continues it: the paragraph boundary reads as the line end the
    /// line-wrap review looks for. The inline markup around the boundary and the second paragraph's IDs stay.
    /// </summary>
    private static HeuristicProposal? AcrossBlocks( HeuristicDocumentModel document, HeuristicBookContext context, HeuristicTextBlock first, HeuristicTextBlock second )
    {
        var last = first.LastNonSpace;
        var continuation = second.FirstNonSpace;
        if ( last < 0 || continuation < 0 ||
            OcrHyphenation.LineWraps( first.Text[ .. ( last + 1 ) ] + "\n" + second.Text[ continuation .. ] ).FirstOrDefault( candidate => candidate.Start == last ) is not { } wrap )
            return null;

        var hyphen = first.Origins[ last ];
        var start = second.Origins[ continuation ].Offset;
        var tail = HeuristicMarkup.Bridge( document, hyphen.Offset + hyphen.Length, first.Element.CloseStart );
        var head = HeuristicMarkup.Bridge( document, second.Element.OpenEnd, start );
        if ( tail is null || head is null )
            return null;

        return Proposal( document, Decide( context, wrap ), hyphen, start, tail + SourceParagraphKeys.IdentityAnchor( document.Source, second.Element ) + head );
    }

    /// <summary>Replaces the source from the hyphen to the continuation with the hyphen, when it stays, and the markup to keep.</summary>
    private static HeuristicProposal Proposal( HeuristicDocumentModel document, Decision decision, SourceTextRange hyphen, int end, string kept )
    {
        var source = document.Source;
        var keptHyphen = decision.Action == HeuristicAction.KeepCompoundHyphen ? source.Substring( hyphen.Offset, hyphen.Length ) : "";
        return new( HeuristicRule.Dehyphenate,
            decision.Action,
            document.Path,
            hyphen.Offset,
            end - hyphen.Offset,
            source[ hyphen.Offset .. end ],
            keptHyphen + kept,
            decision.Confidence,
            decision.Evidence,
            decision.Word );
    }

    private static Decision Decide( HeuristicBookContext context, OcrLineWrap wrap )
    {
        var joined = wrap.Prefix + wrap.Suffix;
        var hyphenated = wrap.Prefix + "-" + wrap.Suffix;
        var joinedCount = context.Occurrences( joined );
        var hyphenatedCount = context.Occurrences( hyphenated );
        var ( action, confidence ) = Choose( joinedCount, hyphenatedCount, wrap.CompoundPrefix );
        var keep = action == HeuristicAction.KeepCompoundHyphen;
        var evidence = ImmutableArray.CreateBuilder<HeuristicEvidence>();
        evidence.Add( new( HeuristicEvidenceKind.LineEndHyphen, true, wrap.Prefix + "-" ) );
        evidence.Add( joinedCount > 0
            ? new( HeuristicEvidenceKind.JoinedWordFound, !keep, joined, joinedCount )
            : new( HeuristicEvidenceKind.JoinedWordMissing, keep, joined ) );
        evidence.Add( hyphenatedCount > 0
            ? new( HeuristicEvidenceKind.HyphenatedFormFound, keep, hyphenated, hyphenatedCount )
            : new( HeuristicEvidenceKind.HyphenatedFormMissing, !keep, hyphenated ) );
        if ( wrap.CompoundPrefix )
        {
            evidence.Add( new( HeuristicEvidenceKind.CompoundPrefix, keep, wrap.Prefix ) );
        }

        return new( action, confidence, evidence.ToImmutable(), keep ? hyphenated : joined );
    }

    /// <summary>
    /// Weighs how often each form occurs elsewhere. A compound prefix lowers a join to medium confidence and keeps the hyphen when
    /// neither form occurs.
    /// </summary>
    private static ( HeuristicAction Action, HeuristicConfidence Confidence ) Choose( int joinedCount, int hyphenatedCount, bool compoundPrefix )
    {
        if ( joinedCount > hyphenatedCount )
            return ( HeuristicAction.JoinWord, hyphenatedCount == 0 && !compoundPrefix ? HeuristicConfidence.High : HeuristicConfidence.Medium );
        if ( hyphenatedCount > joinedCount )
            return ( HeuristicAction.KeepCompoundHyphen, joinedCount == 0 ? HeuristicConfidence.High : HeuristicConfidence.Medium );
        if ( joinedCount > 0 )
            return ( HeuristicAction.KeepCompoundHyphen, HeuristicConfidence.Low );

        return compoundPrefix ? ( HeuristicAction.KeepCompoundHyphen, HeuristicConfidence.Medium ) : ( HeuristicAction.JoinWord, HeuristicConfidence.Low );
    }
}
