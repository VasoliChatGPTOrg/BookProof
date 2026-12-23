namespace Vipl.BookProof.Findings;

/// <summary>The captions of the accessibility rules and validation rule families in the current language.</summary>
public static class FindingCaptions
{
    public static string Caption( AccessibilityRule rule ) => rule switch
    {
        AccessibilityRule.MissingBookLanguage => FindingsText.AccessibilityMissingBookLanguage,
        AccessibilityRule.MissingDocumentLanguage => FindingsText.AccessibilityMissingDocumentLanguage,
        AccessibilityRule.ImageWithoutAlternative => FindingsText.AccessibilityImageWithoutAlternative,
        AccessibilityRule.SvgWithoutName => FindingsText.AccessibilitySvgWithoutName,
        AccessibilityRule.EmptyHeading => FindingsText.AccessibilityEmptyHeading,
        AccessibilityRule.SkippedHeadingLevel => FindingsText.AccessibilitySkippedHeadingLevel,
        AccessibilityRule.DuplicateHeading => FindingsText.AccessibilityDuplicateHeading,
        AccessibilityRule.LinkWithoutText => FindingsText.AccessibilityLinkWithoutText,
        AccessibilityRule.LowContrast => FindingsText.AccessibilityLowContrast,
        _ => FindingsText.AccessibilityTableWithoutHeaders
    };

    public static string Caption( ValidationRuleFamily family ) => family switch
    {
        ValidationRuleFamily.LinksAndIds => FindingsText.ValidationFamilyLinksAndIds,
        ValidationRuleFamily.Css => FindingsText.ValidationFamilyCss,
        ValidationRuleFamily.Notes => FindingsText.ValidationFamilyNotes,
        ValidationRuleFamily.Pages => FindingsText.ValidationFamilyPages,
        ValidationRuleFamily.Package => FindingsText.ValidationFamilyPackage,
        ValidationRuleFamily.Markup => FindingsText.ValidationFamilyMarkup,
        ValidationRuleFamily.OriginalAudit => FindingsText.ValidationFamilyOriginalAudit,
        _ => FindingsText.ValidationFamilyOther
    };
}
