namespace Vipl.BookProof.Core;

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
        HeuristicEvidenceKind.OpenSentence => ErrorText.Format( ErrorText.HeuristicEvidenceOpenSentence, Subject ),
        HeuristicEvidenceKind.WeakEnding => ErrorText.HeuristicEvidenceWeakEnding,
        HeuristicEvidenceKind.LowercaseContinuation => ErrorText.Format( ErrorText.HeuristicEvidenceLowercaseContinuation, Subject ),
        HeuristicEvidenceKind.DigitContinuation => ErrorText.Format( ErrorText.HeuristicEvidenceDigitContinuation, Subject ),
        HeuristicEvidenceKind.LongLine => ErrorText.Format( ErrorText.HeuristicEvidenceLongLine, Measure, Threshold ),
        HeuristicEvidenceKind.ShortLine => ErrorText.Format( ErrorText.HeuristicEvidenceShortLine, Measure, Threshold ),
        HeuristicEvidenceKind.UnknownLineLength => ErrorText.HeuristicEvidenceUnknownLineLength,
        HeuristicEvidenceKind.LineEndHyphen => ErrorText.Format( ErrorText.HeuristicEvidenceLineEndHyphen, Subject ),
        HeuristicEvidenceKind.JoinedWordFound => ErrorText.Format( ErrorText.HeuristicEvidenceJoinedWordFound, Subject, Count ),
        HeuristicEvidenceKind.JoinedWordMissing => ErrorText.Format( ErrorText.HeuristicEvidenceJoinedWordMissing, Subject ),
        HeuristicEvidenceKind.HyphenatedFormFound => ErrorText.Format( ErrorText.HeuristicEvidenceHyphenatedFormFound, Subject, Count ),
        HeuristicEvidenceKind.HyphenatedFormMissing => ErrorText.Format( ErrorText.HeuristicEvidenceHyphenatedFormMissing, Subject ),
        HeuristicEvidenceKind.CompoundPrefix => ErrorText.Format( ErrorText.HeuristicEvidenceCompoundPrefix, Subject ),
        HeuristicEvidenceKind.EmptyParagraph => ErrorText.HeuristicEvidenceEmptyParagraph,
        HeuristicEvidenceKind.ContainerEdge => ErrorText.HeuristicEvidenceContainerEdge,
        HeuristicEvidenceKind.RepeatedBlank => ErrorText.HeuristicEvidenceRepeatedBlank,
        HeuristicEvidenceKind.BlankSeparators => ErrorText.Format( ErrorText.HeuristicEvidenceBlankSeparators, Measure ),
        HeuristicEvidenceKind.SoftSceneBreak => ErrorText.HeuristicEvidenceSoftSceneBreak,
        HeuristicEvidenceKind.StyledSpacer => ErrorText.Format( ErrorText.HeuristicEvidenceStyledSpacer, Subject ),
        HeuristicEvidenceKind.SceneMarker => ErrorText.Format( ErrorText.HeuristicEvidenceSceneMarker, Subject ),
        HeuristicEvidenceKind.AmbiguousMarker => ErrorText.Format( ErrorText.HeuristicEvidenceAmbiguousMarker, Subject ),
        HeuristicEvidenceKind.BetweenParagraphs => ErrorText.HeuristicEvidenceBetweenParagraphs,
        HeuristicEvidenceKind.NotBetweenParagraphs => ErrorText.HeuristicEvidenceNotBetweenParagraphs,
        HeuristicEvidenceKind.HeadingKeyword => ErrorText.Format( ErrorText.HeuristicEvidenceHeadingKeyword, Subject ),
        HeuristicEvidenceKind.HeadingNumber => ErrorText.Format( ErrorText.HeuristicEvidenceHeadingNumber, Subject ),
        HeuristicEvidenceKind.MayBePageNumber => ErrorText.HeuristicEvidenceMayBePageNumber,
        HeuristicEvidenceKind.Capitals => ErrorText.HeuristicEvidenceCapitals,
        HeuristicEvidenceKind.BodyTextFollows => ErrorText.HeuristicEvidenceBodyTextFollows,
        HeuristicEvidenceKind.IsolatedBlock => ErrorText.HeuristicEvidenceIsolatedBlock,
        HeuristicEvidenceKind.NotIsolated => ErrorText.HeuristicEvidenceNotIsolated,
        HeuristicEvidenceKind.HeadingLevelFromBook => ErrorText.Format( ErrorText.HeuristicEvidenceHeadingLevelFromBook, Count ),
        HeuristicEvidenceKind.DefaultHeadingLevel => ErrorText.Format( ErrorText.HeuristicEvidenceDefaultHeadingLevel, Count ),
        HeuristicEvidenceKind.TypedIndent => ErrorText.Format( ErrorText.HeuristicEvidenceTypedIndent, Count, Subject ),
        HeuristicEvidenceKind.RepeatedIndent => ErrorText.Format( ErrorText.HeuristicEvidenceRepeatedIndent, Subject, Count ),
        HeuristicEvidenceKind.SingleIndent => ErrorText.Format( ErrorText.HeuristicEvidenceSingleIndent, Subject ),
        HeuristicEvidenceKind.IndentedLines => ErrorText.HeuristicEvidenceIndentedLines,
        HeuristicEvidenceKind.SkippedHeadingLevel => ErrorText.Format( ErrorText.HeuristicEvidenceSkippedHeadingLevel, Count, ( int ) Threshold ),
        HeuristicEvidenceKind.SkipAcrossDocuments => ErrorText.HeuristicEvidenceSkipAcrossDocuments,
        HeuristicEvidenceKind.ItalicMarkers => ErrorText.Format( ErrorText.HeuristicEvidenceItalicMarkers, Subject ),
        HeuristicEvidenceKind.RepeatedItalicMarkers => ErrorText.Format( ErrorText.HeuristicEvidenceRepeatedItalicMarkers, Subject, Count ),
        HeuristicEvidenceKind.SingleItalicMarkers => ErrorText.Format( ErrorText.HeuristicEvidenceSingleItalicMarkers, Subject ),
        HeuristicEvidenceKind.AsteriskMarkers => ErrorText.HeuristicEvidenceAsteriskMarkers,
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
        HeuristicAction.JoinParagraphs => ErrorText.Format( ErrorText.HeuristicJoinParagraphs, Subject ),
        HeuristicAction.JoinWord => ErrorText.Format( ErrorText.HeuristicJoinWord, Subject ),
        HeuristicAction.KeepCompoundHyphen => ErrorText.Format( ErrorText.HeuristicKeepCompoundHyphen, Subject ),
        HeuristicAction.RemoveBlankParagraph => ErrorText.HeuristicRemoveBlankParagraph,
        HeuristicAction.ReplaceSceneBreak => ErrorText.Format( ErrorText.HeuristicReplaceSceneBreak, Subject ),
        HeuristicAction.MarkHeading => ErrorText.Format( ErrorText.HeuristicMarkHeading, Subject, Level ),
        HeuristicAction.ReplaceEntityIndent => ErrorText.Format( ErrorText.HeuristicReplaceEntityIndent, Subject ),
        HeuristicAction.RenumberHeading => ErrorText.Format( ErrorText.HeuristicRenumberHeading, Subject, Level ),
        HeuristicAction.Italicize => ErrorText.Format( ErrorText.HeuristicItalicize, Subject ),
        _ => throw new ArgumentOutOfRangeException( nameof( Action ) )
    };

    internal bool Overlaps( HeuristicProposal other ) => Offset < other.End && other.Offset < End;

    public bool Equals( HeuristicProposal? other ) => other is not null && Rule == other.Rule && Action == other.Action && Path == other.Path &&
        Offset == other.Offset && Length == other.Length && Before == other.Before && After == other.After && Confidence == other.Confidence &&
        Subject == other.Subject && Level == other.Level && Evidence.SequenceEqual( other.Evidence );

    public override int GetHashCode() => HashCode.Combine( Rule, Path, Offset, Length, After, Confidence, Evidence.Length );
}
