namespace BookProof.App.Review.Classification;

internal static class ChangeTypeText
{
    internal static string Caption( ChangeAspect aspect ) => aspect switch
    {
        ChangeAspect.Punctuation => UiText.ChangeAspectPunctuation,
        ChangeAspect.MissingWords => UiText.ChangeAspectMissingWords,
        ChangeAspect.Paragraph => UiText.ChangeAspectParagraph,
        ChangeAspect.PageBreak => UiText.ChangeAspectPageBreak,
        ChangeAspect.Style => UiText.ChangeAspectStyle,
        ChangeAspect.Semantic => UiText.ChangeAspectSemantic,
        _ => UiText.ChangeAspectText
    };

    internal static string Evidence( ChangeEvidence evidence ) => evidence switch
    {
        ChangeEvidence.PunctuationOnly => UiText.ChangeEvidencePunctuation,
        ChangeEvidence.OneSidedWords => UiText.ChangeEvidenceWords,
        ChangeEvidence.ParagraphMerged => UiText.ChangeEvidenceParagraphMerged,
        ChangeEvidence.ParagraphSplit => UiText.ChangeEvidenceParagraphSplit,
        ChangeEvidence.PageBreakMissing => UiText.ChangeEvidencePageBreakMissing,
        ChangeEvidence.PageBreakAdded => UiText.ChangeEvidencePageBreakAdded,
        ChangeEvidence.PageBreakRelabeled => UiText.ChangeEvidencePageBreakRelabeled,
        ChangeEvidence.PageBreakMoved => UiText.ChangeEvidencePageBreakMoved,
        ChangeEvidence.InlineFormatting => UiText.ChangeEvidenceInlineStyle,
        ChangeEvidence.StyleDeclarations => UiText.ChangeEvidenceStyleDeclarations,
        ChangeEvidence.InlineSemantics => UiText.ChangeEvidenceInlineSemantics,
        ChangeEvidence.StylesheetSource => UiText.ChangeEvidenceStylesheet,
        ChangeEvidence.EmbeddedStyleSource => UiText.ChangeEvidenceEmbeddedStyle,
        ChangeEvidence.BlockRole => UiText.ChangeEvidenceBlockRole,
        ChangeEvidence.SemanticFinding => UiText.ChangeEvidenceSemantic,
        _ => UiText.ChangeEvidenceText
    };

    internal static string Scope( TextScope scope ) => scope switch
    {
        TextScope.Footnotes => UiText.Footnotes,
        TextScope.All => UiText.MainTextAndFootnotes,
        _ => UiText.MainText
    };

    internal static string Describe( ComparisonObservation observation ) => UiText.Format( UiText.ChangeObservationDescription,
        Caption( observation.Aspect ),
        observation.Suggested ? UiText.ChangeTypeSuggestion : UiText.ChangeTypeObserved,
        Evidence( observation.Evidence ),
        observation.Finding is { } finding
            ? UiText.Format( UiText.ThreePartDetail, finding.DisplayName, finding.DisplayValue, finding.DisplayDetail ) : observation.Excerpt );
}
