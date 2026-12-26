namespace Vipl.BookProof.Validation;

/// <summary>
/// The family of validation rules a finding comes from, in the order the counters and filters list them. Every rule of the
/// internal checks belongs to one family; the semantic audit against an original is a family of its own, and
/// <see cref="Other"/> holds only findings that name no internal rule.
/// </summary>
public enum ValidationRuleFamily
{
    LinksAndIds, Css, Notes, Pages, Package, Markup, OriginalAudit, Other
}

/// <summary>How many findings of one rule family a validation lists.</summary>
public readonly record struct RuleFamilyCount( ValidationRuleFamily Family, int Count )
{
    /// <summary>The families that list at least one finding, in family order.</summary>
    internal static ImmutableArray<RuleFamilyCount> For( ImmutableArray<InspectionRow> findings ) => For( findings.Select( row => row.Family ) );

    /// <summary>How many of the given families each family lists, for the families that list any, in family order.</summary>
    public static ImmutableArray<RuleFamilyCount> For( IEnumerable<ValidationRuleFamily> families ) =>
    [
        .. families
            .GroupBy( family => family )
            .OrderBy( group => group.Key )
            .Select( group => new RuleFamilyCount( group.Key, group.Count() ) )
    ];
}

internal static class ValidationRuleFamilies
{
    /// <summary>The family of a finding: the original audit for every comparison row, otherwise the family of its rule.</summary>
    internal static ValidationRuleFamily Of( string category, InspectionRule? rule )
    {
        if ( category == InspectionRow.ChangeCategory )
            return ValidationRuleFamily.OriginalAudit;
        return rule is { } named ? Of( named ) : ValidationRuleFamily.Other;
    }

    private static ValidationRuleFamily Of( InspectionRule rule ) => rule switch
    {
        InspectionRule.BrokenInternalLink or InspectionRule.DuplicateId or InspectionRule.ExecutableUrl or InspectionRule.ExternalResource
            => ValidationRuleFamily.LinksAndIds,
        InspectionRule.CssHidesContent or InspectionRule.CssImport or InspectionRule.CssParse or InspectionRule.ExternalCssResource
            or InspectionRule.GeneratedCssContent or InspectionRule.InlineStyle or InspectionRule.MissingStylesheet or InspectionRule.UnapprovedCssProperty
            => ValidationRuleFamily.Css,
        InspectionRule.BrokenFootnoteReference or InspectionRule.MissingFootnoteBacklink or InspectionRule.UnreferencedFootnote
            => ValidationRuleFamily.Notes,
        InspectionRule.PageIdMissing or InspectionRule.PageLabelMissing or InspectionRule.PageListTargetIsNotAPageMarker or InspectionRule.RepeatedPageLabel
            => ValidationRuleFamily.Pages,
        InspectionRule.Import or InspectionRule.UnapprovedMetadata or InspectionRule.EpubPackageVersion or InspectionRule.EpubNavigationDocument
            or InspectionRule.EpubContentCompatibility
            => ValidationRuleFamily.Package,
        InspectionRule.UnapprovedElement or InspectionRule.UnapprovedAttribute or InspectionRule.UnapprovedClass or InspectionRule.EventHandler
            or InspectionRule.HiddenContent or InspectionRule.XhtmlSyntax
            => ValidationRuleFamily.Markup,
        InspectionRule.FootnoteAdded or InspectionRule.FootnoteAnchorContextChanged or InspectionRule.FootnoteBodies or InspectionRule.FootnoteLabelChanged
            or InspectionRule.FootnoteMoved or InspectionRule.FootnoteMovedIntoText or InspectionRule.FootnoteMovedOutOfText or InspectionRule.FootnoteReferences
            or InspectionRule.FootnoteRemoved or InspectionRule.FootnoteTextChanged or InspectionRule.PageContextChanged or InspectionRule.PageLabelChanged
            or InspectionRule.PageMarkerAdded or InspectionRule.PageMarkerRemoved
            => ValidationRuleFamily.OriginalAudit,
        _ => ValidationRuleFamily.Other
    };
}
