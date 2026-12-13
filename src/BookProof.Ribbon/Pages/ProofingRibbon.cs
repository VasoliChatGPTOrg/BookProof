using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon.Pages;

public enum ProofingRibbonField
{
    Dictionaries, IssueCount
}

public static class ProofingRibbon
{
    public static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Proofing;
        var tools = new RibbonTools( text );
        return new( new( tab, 70, () => text( "Review" ) ),
            new RibbonSection( tab, "proofing", 10, Proofing ),
            new RibbonSection( tab, "checks", 20, Checks ),
            new RibbonSection( tab, "language", 30, Language ),
            new RibbonSection( tab, "dictionaries", 40, Dictionaries ),
            new RibbonSection( tab, "cleanup", 50, Cleanup ),
            new RibbonSection( tab, "issues", 60, Issues ) );

        RibbonGroupContent Proofing() => tools.Group( "Proofing",
            0,
            tools.Large( "proof-check", "RibbonCheck", "spelling" ),
            new RibbonColumn( new RibbonChoiceMenu( text( "RibbonCheckScope" ), "book", ( text( "RibbonEntireBook" ), "proof-scope-book" ), ( text( "RibbonCurrentSection" ), "proof-scope-section" ), ( text( "OptimizationSelection" ), "proof-scope-selection" ) ),
                new RibbonCheckBox( "proof-live", text( "RibbonLiveCheck" ) ) ) );

        RibbonGroupContent Checks() => tools.Group( "RibbonChecks",
            1,
            tools.Pair( ( "proof-spelling", "RibbonSpelling", "spelling" ), ( "proof-grammar", "RibbonGrammar", "grammar" ) ),
            tools.Pair( ( "proof-typography", "TypographyGroup", "change-case" ), ( "proof-ocr", "RibbonOcrErrors", "eye" ) ),
            new RibbonColumn( tools.Icon( "proof-options", "RibbonProofingOptions", "settings" ), tools.Icon( "proof-rules", "RibbonProofingRules", "list" ) ) );

        RibbonGroupContent Language() => tools.Group( "Language",
            1,
            new RibbonColumn( new RibbonChoiceMenu( text( "RibbonSelectionLanguage" ), "languages", ( text( "SetSelectedXHTMLElementLanguage" ), "element-language" ), ( text( "SetCurrentHTMLDocumentLanguage" ), "document-language" ), ( text( "RibbonExcludeSelectionFromProofing" ), "proof-no-language" ) ),
                tools.Small( "detect-language", "RibbonDetectLanguage", "globe" ) ),
            tools.Pair( ( "book-languages", "RibbonBookLanguages", "languages" ), ( "manage-languages", "RibbonManageLanguages", "settings" ) ) );

        RibbonGroupContent Dictionaries() => tools.Group( "RibbonDictionaries",
            0,
            new RibbonColumn( new RibbonRow( IconMenu( text( "RibbonAddWord" ), "plus", ( text( "RibbonProjectDictionary" ), "add-project-word" ), ( text( "RibbonPersonalDictionary" ), "add-personal-word" ) ),
                IconMenu( text( "RibbonIgnore" ), "skip", ( text( "RibbonIgnoreOnce" ), "ignore-once" ), ( text( "RibbonIgnoreAll" ), "ignore-all" ), ( text( "RibbonManageIgnoreList" ), "manage-ignore" ) ) ),
                new RibbonRow( new RibbonControl<ProofingRibbonField>( ProofingRibbonField.Dictionaries ),
                    IconMenu( text( "RibbonAutocorrect" ), "refresh", ( text( "RibbonReplacementLists" ), "autocorrect-list" ), ( text( "RibbonAutocorrectOptions" ), "autocorrect-options" ) ) ) ) );

        RibbonGroupContent Cleanup() => tools.Group( "RibbonTextCleanup",
            2,
            new RibbonColumn( new RibbonRow( tools.Icon( "typography", "RibbonFixOcrErrors", "spelling" ),
                tools.Icon( "typography", "RibbonNormalizeTypography", "quote" ),
                IconMenu( text( "RibbonTransliterate" ), "replace", ( text( "RibbonLatinCyrillic" ), "transliterate-to-cyrillic" ), ( text( "RibbonCyrillicLatin" ), "transliterate-to-latin" ), ( text( "RibbonOptions" ), "transliterate" ) ) ),
                new RibbonRow( tools.Icon( "dehyphenate", "RibbonDehyphenate", "hyphen" ),
                    IconMenu( text( "RibbonCleanup" ),
                        "sparkle",
                        ( text( "RibbonUnicodeNormalization" ), "cleanup-unicode" ),
                        ( text( "RibbonWhitespaceCleanup" ), "cleanup-whitespace" ),
                        ( text( "RibbonLigatures" ), "cleanup-ligatures" ),
                        ( text( "RibbonMixedAlphabets" ), "cleanup-mixed" ),
                        ( text( "RibbonRepeatedText" ), "cleanup-repeated" ),
                        ( text( "RibbonConfusableCharacters" ), "cleanup-confusables" ) ) ) ) );

        RibbonGroupContent Issues() => tools.Group( "RibbonIssues",
            0,
            new RibbonColumn( new RibbonRow( tools.Icon( "proof-issue-previous", "RibbonPreviousIssue", "previous" ), tools.Icon( "proof-issue-next", "RibbonNextIssue", "next" ), new RibbonControl<ProofingRibbonField>( ProofingRibbonField.IssueCount ) ),
                new RibbonChoiceMenu( text( "RibbonIssueFilter" ),
                    "filter",
                    ( text( "RibbonAllIssues" ), "proof-filter-all" ),
                    ( text( "RibbonSpelling" ), "proof-filter-spelling" ),
                    ( text( "RibbonGrammar" ), "proof-filter-grammar" ),
                    ( text( "RibbonOcr" ), "proof-filter-ocr" ),
                    ( text( "TypographyGroup" ), "proof-filter-typography" ),
                    ( text( "RibbonUnresolved" ), "proof-filter-unresolved" ) ) ),
            tools.Small( "issue-navigation", "RibbonNavigateProofingIssues", "list" ),
            new RibbonChoiceMenu( text( "Correction" ), "edit", ( text( "RibbonReplaceProofingSuggestion" ), "replace-proof-issue" ), ( text( "RibbonReplaceAllMatchingFindings" ), "replace-all-proof" ),
                ( text( "RibbonAcceptListedSuggestions" ), "replace-listed-proof" ) ) );
    }

    private static RibbonChoiceMenu IconMenu( string label, string icon, params ImmutableArray<( string Label, string Id )> choices ) =>
        new( label, icon, choices )
        {
            ShowLabel = false
        };
}
