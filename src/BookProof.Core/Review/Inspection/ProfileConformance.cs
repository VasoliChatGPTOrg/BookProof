namespace BookProof.Core;

/// <summary>
/// The profile findings an edit introduces: kinds of unapproved elements, attributes, classes, CSS properties,
/// metadata and inline styles that the edited book has and the book before it did not. Applying drafts must not
/// introduce any, so the active profile governs Code, Design and batch changes alike, while content that already
/// broke the profile, or another copy of it such as a split paragraph's attributes, never blocks an edit. The
/// findings are the validation inspector's, so Apply and Validation agree.
/// </summary>
public static class ProfileConformance
{
    // Introduced findings named in one refusal; the rest are counted.
    private const int ReportedFindings = 8;

    private static readonly HashSet<InspectionRule> ProfileRules =
    [
        InspectionRule.UnapprovedElement,
        InspectionRule.UnapprovedAttribute,
        InspectionRule.UnapprovedClass,
        InspectionRule.UnapprovedCSSProperty,
        InspectionRule.UnapprovedMetadata,
        InspectionRule.InlineStyle
    ];

    /// <summary>The kinds of profile finding in a book: each rule with the element, attribute, class, property or value it names.</summary>
    public static IReadOnlySet<( string Rule, string Value )> Findings( Book book, ValidationProfile profile, CancellationToken cancellationToken = default ) =>
        Inspector.InspectIssues( book, profile, cancellationToken )
            .Where( row => row.Rule is { } rule && ProfileRules.Contains( rule ) )
            .Select( row => ( row.Rule!.Value.ToString(), row.Value ) )
            .ToHashSet();

    /// <summary>The findings of <paramref name="edited"/> that <paramref name="existing"/> did not have, in a stable order.</summary>
    public static IReadOnlyList<string> Introduced( IReadOnlySet<( string Rule, string Value )> existing, Book edited, ValidationProfile profile, CancellationToken cancellationToken = default ) =>
        Findings( edited, profile, cancellationToken )
            .Where( finding => !existing.Contains( finding ) )
            .Select( finding => finding.Value )
            .Distinct( StringComparer.Ordinal )
            .Order( StringComparer.Ordinal )
            .ToArray();

    /// <summary>Refuses an edit that introduces profile findings, naming them.</summary>
    public static void ThrowIfIntroduced( IReadOnlySet<( string Rule, string Value )> existing, Book edited, ValidationProfile profile, CancellationToken cancellationToken = default )
    {
        var introduced = Introduced( existing, edited, profile, cancellationToken );
        if ( introduced.Count == 0 )
            return;
        var named = string.Join( ", ", introduced.Take( ReportedFindings ) );
        if ( introduced.Count > ReportedFindings )
        {
            named = ErrorText.Format( ErrorText.ProfileFindingsAndMore, named, introduced.Count - ReportedFindings );
        }

        throw new InvalidOperationException( ErrorText.Format( ErrorText.TheActiveProfileDoesNotPermitTheseDraftChanges, named ) );
    }
}
