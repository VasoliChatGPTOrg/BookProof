namespace Vipl.BookProof.Review;

public static class ChangeTypeText
{
    public static string Caption( ChangeKind kind ) => kind switch
    {
        ChangeKind.Added => ReviewText.ChangeAdded,
        ChangeKind.Removed => ReviewText.ChangeRemoved,
        _ => ReviewText.ChangeChanged
    };

    public static string Caption( ChangeAspect aspect ) => aspect switch
    {
        ChangeAspect.Punctuation => ReviewText.ChangeAspectPunctuation,
        ChangeAspect.MissingWords => ReviewText.ChangeAspectMissingWords,
        ChangeAspect.Paragraph => ReviewText.ChangeAspectParagraph,
        ChangeAspect.PageBreak => ReviewText.ChangeAspectPageBreak,
        ChangeAspect.Footnote => ReviewText.ChangeAspectFootnote,
        ChangeAspect.Style => ReviewText.ChangeAspectStyle,
        ChangeAspect.Semantic => ReviewText.ChangeAspectSemantic,
        _ => ReviewText.ChangeAspectText
    };

    public static string Evidence( ChangeEvidence evidence ) => evidence switch
    {
        ChangeEvidence.PunctuationOnly => ReviewText.ChangeEvidencePunctuation,
        ChangeEvidence.OneSidedWords => ReviewText.ChangeEvidenceWords,
        ChangeEvidence.ParagraphMerged => ReviewText.ChangeEvidenceParagraphMerged,
        ChangeEvidence.ParagraphSplit => ReviewText.ChangeEvidenceParagraphSplit,
        ChangeEvidence.PageBreakMissing => ReviewText.ChangeEvidencePageBreakMissing,
        ChangeEvidence.PageBreakAdded => ReviewText.ChangeEvidencePageBreakAdded,
        ChangeEvidence.PageBreakRelabeled => ReviewText.ChangeEvidencePageBreakRelabeled,
        ChangeEvidence.PageBreakMoved => ReviewText.ChangeEvidencePageBreakMoved,
        ChangeEvidence.FootnoteMoved => ReviewText.ChangeEvidenceFootnoteMoved,
        ChangeEvidence.FootnoteMovedIntoText => ReviewText.ChangeEvidenceFootnoteMovedIntoText,
        ChangeEvidence.FootnoteMovedOutOfText => ReviewText.ChangeEvidenceFootnoteMovedOutOfText,
        ChangeEvidence.FootnoteRenumbered => ReviewText.ChangeEvidenceFootnoteRenumbered,
        ChangeEvidence.FootnoteReferenceMoved => ReviewText.ChangeEvidenceFootnoteReferenceMoved,
        ChangeEvidence.FootnoteTextChanged => ReviewText.ChangeEvidenceFootnoteTextChanged,
        ChangeEvidence.FootnoteMissing => ReviewText.ChangeEvidenceFootnoteMissing,
        ChangeEvidence.FootnoteAdded => ReviewText.ChangeEvidenceFootnoteAdded,
        ChangeEvidence.InlineFormatting => ReviewText.ChangeEvidenceInlineStyle,
        ChangeEvidence.StyleDeclarations => ReviewText.ChangeEvidenceStyleDeclarations,
        ChangeEvidence.InlineSemantics => ReviewText.ChangeEvidenceInlineSemantics,
        ChangeEvidence.StylesheetSource => ReviewText.ChangeEvidenceStylesheet,
        ChangeEvidence.EmbeddedStyleSource => ReviewText.ChangeEvidenceEmbeddedStyle,
        ChangeEvidence.BlockRole => ReviewText.ChangeEvidenceBlockRole,
        ChangeEvidence.SemanticFinding => ReviewText.ChangeEvidenceSemantic,
        _ => ReviewText.ChangeEvidenceText
    };

    public static string Scope( TextScope scope ) => scope switch
    {
        TextScope.Footnotes => ControlsText.Footnotes,
        TextScope.All => ReviewText.MainTextAndFootnotes,
        _ => ReviewText.MainText
    };

    public static string Describe( ComparisonObservation observation ) => ControlsText.Format( ReviewText.ChangeObservationDescription,
        Caption( observation.Aspect ),
        observation.Suggested ? ReviewText.ChangeTypeSuggestion : ReviewText.ChangeTypeObserved,
        Evidence( observation.Evidence ),
        observation.Finding is { } finding
            ? ControlsText.Format( ControlsText.ThreePartDetail, finding.DisplayName, finding.DisplayValue, finding.DisplayDetail ) : observation.Excerpt );
}
