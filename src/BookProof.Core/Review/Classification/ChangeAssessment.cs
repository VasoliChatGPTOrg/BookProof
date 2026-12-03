using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>Kinds of difference. Paragraph and printed page breaks are their own kinds and never text changes.</summary>
public enum ChangeAspect
{
    Text, Punctuation, MissingWords, Paragraph, PageBreak, Footnote, Style, Semantic
}

public enum ChangeEvidence
{
    TextDifferent, PunctuationOnly, OneSidedWords, ParagraphMerged, ParagraphSplit, InlineFormatting, StylesheetSource, EmbeddedStyleSource, BlockRole, SemanticFinding,
    StyleDeclarations, InlineSemantics, PageBreakMissing, PageBreakAdded, PageBreakRelabeled, PageBreakMoved,
    FootnoteMoved, FootnoteMovedIntoText, FootnoteMovedOutOfText, FootnoteRenumbered, FootnoteReferenceMoved, FootnoteTextChanged, FootnoteMissing, FootnoteAdded
}

/// <summary>An observation about the changed text; a possible omission never establishes which author intended it.</summary>
public sealed record ChangeAssessment( ChangeAspect Aspect, ChangeEvidence Evidence, bool Suggested = false )
{
    public static ChangeAssessment Describe( TextChange change )
    {
        var any = false;
        var punctuation = true;
        var words = false;
        foreach ( var text in new[] { change.BeforeText, change.AfterText } )
        {
            foreach ( var rune in text.EnumerateRunes() )
            {
                if ( Rune.IsWhiteSpace( rune ) )
                    continue;
                any = true;
                punctuation &= Rune.IsPunctuation( rune );
                words |= Rune.IsLetterOrDigit( rune );
            }
        }

        if ( any && punctuation )
            return new( ChangeAspect.Punctuation, ChangeEvidence.PunctuationOnly );
        if ( ( change.BeforeLength == 0 || change.AfterLength == 0 ) && words )
            return new( ChangeAspect.MissingWords, ChangeEvidence.OneSidedWords, true );
        return new( ChangeAspect.Text, ChangeEvidence.TextDifferent );
    }
}

/// <summary>Read-only comparison evidence. Source ranges belong to the exact committed snapshots, never pending drafts.</summary>
public sealed record ComparisonObservation( ChangeAspect Aspect, ChangeEvidence Evidence, string Excerpt,
    InspectionSource? Original, InspectionSource? Revision, bool Suggested = false, InspectionRow? Finding = null )
{
    /// <summary>A footnote's reference in the Original, beside its note in <see cref="Original"/>.</summary>
    public InspectionSource? OriginalReference { get; init; }

    /// <summary>A footnote's reference in the Revision, beside its note in <see cref="Revision"/>.</summary>
    public InspectionSource? RevisionReference { get; init; }
}

public sealed record ComparisonDetails( CompareOptions Options, ImmutableArray<ComparisonObservation> Observations );
