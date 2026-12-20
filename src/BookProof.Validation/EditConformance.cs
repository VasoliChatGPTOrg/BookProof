using Vipl.BookProof.Validation.Localization;

namespace Vipl.BookProof.Validation;

/// <summary>A book's integrity and profile findings, each the inspector rule with the ID, link, element or value it names.</summary>
public sealed record EditFindings( IReadOnlyDictionary<( string Rule, string Value ), string> Integrity, IReadOnlyDictionary<( string Rule, string Value ), string> Profile );

/// <summary>
/// The findings an edit introduces, as the validation inspector reports them. Integrity findings are duplicate IDs,
/// broken internal links, broken footnote references, missing backlinks, unreferenced notes and page marker,
/// label and page-list errors; profile findings are kinds of unapproved elements, attributes, classes, CSS
/// properties, metadata and inline styles. Applying drafts refuses an edit that introduces either, naming them, so
/// Code, Design and batch changes keep the book consistent and within the active profile, while findings the book
/// already had, or another copy of them such as a split paragraph's attributes, never block an unrelated edit.
/// </summary>
public static class EditConformance
{
    // Introduced findings named in one refusal; the rest are counted.
    private const int ReportedFindings = 8;

    private static readonly HashSet<InspectionRule> IntegrityRules =
    [
        InspectionRule.DuplicateId,
        InspectionRule.BrokenInternalLink,
        InspectionRule.BrokenFootnoteReference,
        InspectionRule.MissingFootnoteBacklink,
        InspectionRule.UnreferencedFootnote,
        InspectionRule.PageIdMissing,
        InspectionRule.PageLabelMissing,
        InspectionRule.RepeatedPageLabel,
        InspectionRule.PageListTargetIsNotAPageMarker
    ];

    private static readonly HashSet<InspectionRule> ProfileRules =
    [
        InspectionRule.UnapprovedElement,
        InspectionRule.UnapprovedAttribute,
        InspectionRule.UnapprovedClass,
        InspectionRule.UnapprovedCssProperty,
        InspectionRule.UnapprovedMetadata,
        InspectionRule.InlineStyle
    ];

    /// <summary>The integrity and profile findings of a book, with the caption each is named by.</summary>
    public static EditFindings Findings( Book book, ValidationProfile profile, CancellationToken cancellationToken = default )
    {
        var rows = Inspector.InspectIssues( book, profile, cancellationToken ).Where( row => row.Rule is not null ).ToArray();
        return new( Select( rows, IntegrityRules ), Select( rows, ProfileRules ) );
    }

    /// <summary>Refuses an edit whose result has integrity or profile findings that <paramref name="existing"/> did not have.</summary>
    public static void ThrowIfIntroduced( EditFindings existing, Book edited, ValidationProfile profile, CancellationToken cancellationToken = default )
    {
        var findings = Findings( edited, profile, cancellationToken );
        if ( Introduced( existing.Integrity, findings.Integrity ) is { Length: > 0 } broken )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ValidationErrors.TheDraftsWouldBreakTheBook, Named( broken ) ) );
        }

        if ( Introduced( existing.Profile, findings.Profile ) is { Length: > 0 } unpermitted )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ValidationErrors.TheActiveProfileDoesNotPermitTheseDraftChanges, Named( unpermitted ) ) );
        }
    }

    private static Dictionary<( string Rule, string Value ), string> Select( IEnumerable<InspectionRow> rows, HashSet<InspectionRule> rules )
    {
        var findings = new Dictionary<( string Rule, string Value ), string>();
        foreach ( var row in rows.Where( row => rules.Contains( row.Rule!.Value ) ) )
        {
            findings.TryAdd( ( row.Rule!.Value.ToString(), row.Value ), row.DisplayName + ": " + row.Value );
        }

        return findings;
    }

    private static string[] Introduced( IReadOnlyDictionary<( string Rule, string Value ), string> existing, IReadOnlyDictionary<( string Rule, string Value ), string> edited ) =>
        [
            .. edited.Where( finding => !existing.ContainsKey( finding.Key ) )
                .Select( finding => finding.Value )
                .Distinct( StringComparer.Ordinal )
                .Order( StringComparer.Ordinal )
        ];

    private static string Named( string[] findings )
    {
        var named = string.Join( ", ", findings.Take( ReportedFindings ) );
        return findings.Length > ReportedFindings ? ErrorText.Format( ValidationErrors.ProfileFindingsAndMore, named, findings.Length - ReportedFindings ) : named;
    }
}
