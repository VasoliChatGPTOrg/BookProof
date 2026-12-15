namespace Vipl.BookProof.Preparation;

/// <summary>An OCR heuristic that can be turned on and tuned on its own; every rule is off unless the options enable it.</summary>
public enum HeuristicRule
{
    Unwrap, Dehyphenate, BlankParagraphs, SceneBreaks, Headings, EntityIndent, RenumberHeadings, Italicize
}

/// <summary>What an accepted proposal does to its source range.</summary>
public enum HeuristicAction
{
    JoinParagraphs, JoinWord, KeepCompoundHyphen, RemoveBlankParagraph, ReplaceSceneBreak, MarkHeading, ReplaceEntityIndent, RenumberHeading, Italicize
}

/// <summary>How strongly the evidence supports a proposal: each piece of opposing or missing evidence lowers it.</summary>
public enum HeuristicConfidence
{
    Low, Medium, High
}

/// <summary>An observation a rule used to make or grade a proposal.</summary>
public enum HeuristicEvidenceKind
{
    OpenSentence,
    WeakEnding,
    LowercaseContinuation,
    DigitContinuation,
    LongLine,
    ShortLine,
    UnknownLineLength,
    LineEndHyphen,
    JoinedWordFound,
    JoinedWordMissing,
    HyphenatedFormFound,
    HyphenatedFormMissing,
    CompoundPrefix,
    EmptyParagraph,
    ContainerEdge,
    RepeatedBlank,
    BlankSeparators,
    SoftSceneBreak,
    StyledSpacer,
    SceneMarker,
    AmbiguousMarker,
    BetweenParagraphs,
    NotBetweenParagraphs,
    HeadingKeyword,
    HeadingNumber,
    MayBePageNumber,
    Capitals,
    BodyTextFollows,
    IsolatedBlock,
    NotIsolated,
    HeadingLevelFromBook,
    DefaultHeadingLevel,
    TypedIndent,
    RepeatedIndent,
    SingleIndent,
    IndentedLines,
    SkippedHeadingLevel,
    SkipAcrossDocuments,
    ItalicMarkers,
    RepeatedItalicMarkers,
    SingleItalicMarkers,
    AsteriskMarkers
}

/// <summary>
/// One observation behind a proposal: whether it supports or opposes the proposed edit, the text it is about, and a measure
/// with the threshold it was compared with (a ratio, a count or a level) where the observation has one.
/// </summary>
public sealed record HeuristicEvidence( HeuristicEvidenceKind Kind, bool Supports, string Subject = "", double Measure = 0, double Threshold = 0 )
{
    /// <summary>The observation in the current interface language.</summary>
    public string Description => Kind switch
    {
        HeuristicEvidenceKind.OpenSentence => ErrorText.Format( PreparationText.HeuristicEvidenceOpenSentence, Subject ),
        HeuristicEvidenceKind.WeakEnding => PreparationText.HeuristicEvidenceWeakEnding,
        HeuristicEvidenceKind.LowercaseContinuation => ErrorText.Format( PreparationText.HeuristicEvidenceLowercaseContinuation, Subject ),
        HeuristicEvidenceKind.DigitContinuation => ErrorText.Format( PreparationText.HeuristicEvidenceDigitContinuation, Subject ),
        HeuristicEvidenceKind.LongLine => ErrorText.Format( PreparationText.HeuristicEvidenceLongLine, Measure, Threshold ),
        HeuristicEvidenceKind.ShortLine => ErrorText.Format( PreparationText.HeuristicEvidenceShortLine, Measure, Threshold ),
        HeuristicEvidenceKind.UnknownLineLength => PreparationText.HeuristicEvidenceUnknownLineLength,
        HeuristicEvidenceKind.LineEndHyphen => ErrorText.Format( PreparationText.HeuristicEvidenceLineEndHyphen, Subject ),
        HeuristicEvidenceKind.JoinedWordFound => ErrorText.Format( PreparationText.HeuristicEvidenceJoinedWordFound, Subject, Count ),
        HeuristicEvidenceKind.JoinedWordMissing => ErrorText.Format( PreparationText.HeuristicEvidenceJoinedWordMissing, Subject ),
        HeuristicEvidenceKind.HyphenatedFormFound => ErrorText.Format( PreparationText.HeuristicEvidenceHyphenatedFormFound, Subject, Count ),
        HeuristicEvidenceKind.HyphenatedFormMissing => ErrorText.Format( PreparationText.HeuristicEvidenceHyphenatedFormMissing, Subject ),
        HeuristicEvidenceKind.CompoundPrefix => ErrorText.Format( PreparationText.HeuristicEvidenceCompoundPrefix, Subject ),
        HeuristicEvidenceKind.EmptyParagraph => PreparationText.HeuristicEvidenceEmptyParagraph,
        HeuristicEvidenceKind.ContainerEdge => PreparationText.HeuristicEvidenceContainerEdge,
        HeuristicEvidenceKind.RepeatedBlank => PreparationText.HeuristicEvidenceRepeatedBlank,
        HeuristicEvidenceKind.BlankSeparators => ErrorText.Format( PreparationText.HeuristicEvidenceBlankSeparators, Measure ),
        HeuristicEvidenceKind.SoftSceneBreak => PreparationText.HeuristicEvidenceSoftSceneBreak,
        HeuristicEvidenceKind.StyledSpacer => ErrorText.Format( PreparationText.HeuristicEvidenceStyledSpacer, Subject ),
        HeuristicEvidenceKind.SceneMarker => ErrorText.Format( PreparationText.HeuristicEvidenceSceneMarker, Subject ),
        HeuristicEvidenceKind.AmbiguousMarker => ErrorText.Format( PreparationText.HeuristicEvidenceAmbiguousMarker, Subject ),
        HeuristicEvidenceKind.BetweenParagraphs => PreparationText.HeuristicEvidenceBetweenParagraphs,
        HeuristicEvidenceKind.NotBetweenParagraphs => PreparationText.HeuristicEvidenceNotBetweenParagraphs,
        HeuristicEvidenceKind.HeadingKeyword => ErrorText.Format( PreparationText.HeuristicEvidenceHeadingKeyword, Subject ),
        HeuristicEvidenceKind.HeadingNumber => ErrorText.Format( PreparationText.HeuristicEvidenceHeadingNumber, Subject ),
        HeuristicEvidenceKind.MayBePageNumber => PreparationText.HeuristicEvidenceMayBePageNumber,
        HeuristicEvidenceKind.Capitals => PreparationText.HeuristicEvidenceCapitals,
        HeuristicEvidenceKind.BodyTextFollows => PreparationText.HeuristicEvidenceBodyTextFollows,
        HeuristicEvidenceKind.IsolatedBlock => PreparationText.HeuristicEvidenceIsolatedBlock,
        HeuristicEvidenceKind.NotIsolated => PreparationText.HeuristicEvidenceNotIsolated,
        HeuristicEvidenceKind.HeadingLevelFromBook => ErrorText.Format( PreparationText.HeuristicEvidenceHeadingLevelFromBook, Count ),
        HeuristicEvidenceKind.DefaultHeadingLevel => ErrorText.Format( PreparationText.HeuristicEvidenceDefaultHeadingLevel, Count ),
        HeuristicEvidenceKind.TypedIndent => ErrorText.Format( PreparationText.HeuristicEvidenceTypedIndent, Count, Subject ),
        HeuristicEvidenceKind.RepeatedIndent => ErrorText.Format( PreparationText.HeuristicEvidenceRepeatedIndent, Subject, Count ),
        HeuristicEvidenceKind.SingleIndent => ErrorText.Format( PreparationText.HeuristicEvidenceSingleIndent, Subject ),
        HeuristicEvidenceKind.IndentedLines => PreparationText.HeuristicEvidenceIndentedLines,
        HeuristicEvidenceKind.SkippedHeadingLevel => ErrorText.Format( PreparationText.HeuristicEvidenceSkippedHeadingLevel, Count, ( int ) Threshold ),
        HeuristicEvidenceKind.SkipAcrossDocuments => PreparationText.HeuristicEvidenceSkipAcrossDocuments,
        HeuristicEvidenceKind.ItalicMarkers => ErrorText.Format( PreparationText.HeuristicEvidenceItalicMarkers, Subject ),
        HeuristicEvidenceKind.RepeatedItalicMarkers => ErrorText.Format( PreparationText.HeuristicEvidenceRepeatedItalicMarkers, Subject, Count ),
        HeuristicEvidenceKind.SingleItalicMarkers => ErrorText.Format( PreparationText.HeuristicEvidenceSingleItalicMarkers, Subject ),
        HeuristicEvidenceKind.AsteriskMarkers => PreparationText.HeuristicEvidenceAsteriskMarkers,
        _ => throw new ArgumentOutOfRangeException( nameof( Kind ) )
    };

    private int Count => ( int ) Measure;

    /// <summary>Grades a proposal whose required evidence is present: no opposing evidence is high, one is medium, more is low.</summary>
    internal static HeuristicConfidence Grade( IEnumerable<HeuristicEvidence> evidence ) => evidence.Count( item => !item.Supports ) switch
    {
        0 => HeuristicConfidence.High,
        1 => HeuristicConfidence.Medium,
        _ => HeuristicConfidence.Low
    };
}

/// <summary>
/// A proposed edit of one content document: the exact source range it replaces (with the text it expects there, so a changed
/// source is detected before anything is applied), the replacement, its confidence and the evidence behind it. A proposal
/// never edits a book by itself; <see cref="OcrHeuristics.Apply"/> writes the accepted ones into a new source.
/// </summary>
public sealed record HeuristicProposal( HeuristicRule Rule,
    HeuristicAction Action,
    string Path,
    int Offset,
    int Length,
    string Before,
    string After,
    HeuristicConfidence Confidence,
    ImmutableArray<HeuristicEvidence> Evidence,
    string Subject,
    int Level = 0 )
{
    public int End => Offset + Length;

    /// <summary>The proposed edit in the current interface language.</summary>
    public string Description => Action switch
    {
        HeuristicAction.JoinParagraphs => ErrorText.Format( PreparationText.HeuristicJoinParagraphs, Subject ),
        HeuristicAction.JoinWord => ErrorText.Format( PreparationText.HeuristicJoinWord, Subject ),
        HeuristicAction.KeepCompoundHyphen => ErrorText.Format( PreparationText.HeuristicKeepCompoundHyphen, Subject ),
        HeuristicAction.RemoveBlankParagraph => PreparationText.HeuristicRemoveBlankParagraph,
        HeuristicAction.ReplaceSceneBreak => ErrorText.Format( PreparationText.HeuristicReplaceSceneBreak, Subject ),
        HeuristicAction.MarkHeading => ErrorText.Format( PreparationText.HeuristicMarkHeading, Subject, Level ),
        HeuristicAction.ReplaceEntityIndent => ErrorText.Format( PreparationText.HeuristicReplaceEntityIndent, Subject ),
        HeuristicAction.RenumberHeading => ErrorText.Format( PreparationText.HeuristicRenumberHeading, Subject, Level ),
        HeuristicAction.Italicize => ErrorText.Format( PreparationText.HeuristicItalicize, Subject ),
        _ => throw new ArgumentOutOfRangeException( nameof( Action ) )
    };

    internal bool Overlaps( HeuristicProposal other ) => Offset < other.End && other.Offset < End;

    public bool Equals( HeuristicProposal? other ) => other is not null && Rule == other.Rule && Action == other.Action && Path == other.Path &&
        Offset == other.Offset && Length == other.Length && Before == other.Before && After == other.After && Confidence == other.Confidence &&
        Subject == other.Subject && Level == other.Level && Evidence.SequenceEqual( other.Evidence );

    public override int GetHashCode() => HashCode.Combine( Rule, Path, Offset, Length, After, Confidence, Evidence.Length );
}
