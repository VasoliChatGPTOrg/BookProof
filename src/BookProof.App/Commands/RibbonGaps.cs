namespace BookProof.App.Commands;

internal enum RibbonEligibility
{
    Always, Book, Revision, Editable, Selection, Comparison, Table, Image, Footnote
}

internal sealed record RibbonGap( string Id, string Title, string Category, RibbonEligibility Eligibility, int Issue );

internal static class RibbonGaps
{
    internal static RibbonGap[] Create() =>
    [
        new( "book-colors", UiText.RibbonApplyBookColors, UiText.Design, RibbonEligibility.Revision, 255 ),
        new( "custom-book-colors", UiText.RibbonCustomizeBookColors, UiText.Design, RibbonEligibility.Revision, 256 ),
        new( "use-design-colors", UiText.RibbonUseDesignColors, UiText.Design, RibbonEligibility.Revision, 257 ),
        new( "restore-book-design", UiText.RibbonRestoreOriginalBookDesign, UiText.Design, RibbonEligibility.Revision, 258 ),
        new( "rename-book-design", UiText.RibbonRenameBookDesign, UiText.Design, RibbonEligibility.Revision, 259 ),
        new( "import-book-design", UiText.RibbonImportBookDesign, UiText.Design, RibbonEligibility.Revision, 260 ),
        new( "export-book-design", UiText.RibbonExportBookDesign, UiText.Design, RibbonEligibility.Revision, 261 ),
        new( "table-from-clipboard", UiText.RibbonTableFromClipboard, UiText.Insert, RibbonEligibility.Editable, 262 ),
        new( "insert-caption", UiText.RibbonInsertCaption, UiText.Insert, RibbonEligibility.Editable, 263 ),
        new( "insert-endnote", UiText.RibbonEndnote, UiText.Insert, RibbonEligibility.Editable, 264 ),
        new( "insert-cross-reference", UiText.RibbonCrossReference, UiText.Insert, RibbonEligibility.Editable, 265 ),
        new( "insert-index-entry", UiText.RibbonIndexEntry, UiText.Insert, RibbonEligibility.Editable, 266 ),
        new( "page-list", UiText.RibbonPageList, UiText.EPUB, RibbonEligibility.Revision, 274 ),
        new( "book-cover", UiText.RibbonBookCover, UiText.EPUB, RibbonEligibility.Revision, 275 ),
        new( "edit-manifest", UiText.RibbonManifest, UiText.EPUB, RibbonEligibility.Revision, 276 ),
        new( "source-scope", UiText.RibbonSourceOperationScope, UiText.EPUB, RibbonEligibility.Editable, 277 ),
        new( "apply-selected-drafts", UiText.RibbonApplySelectedDrafts, UiText.EPUB, RibbonEligibility.Editable, 278 ),
        new( "validation-epub2", UiText.RibbonEpub2ValidationProfile, UiText.EPUB, RibbonEligibility.Revision, 279 ),
        new( "validation-epub3", UiText.RibbonEpub3ValidationProfile, UiText.EPUB, RibbonEligibility.Revision, 280 ),
        new( "proof-check", UiText.RibbonCheckProofingScope, UiText.Review, RibbonEligibility.Revision, 283 ),
        new( "proof-live", UiText.RibbonLiveCheck, UiText.Review, RibbonEligibility.Revision, 284 ),
        new( "proof-spelling", UiText.RibbonSpelling, UiText.Review, RibbonEligibility.Revision, 285 ),
        new( "proof-grammar", UiText.RibbonGrammar, UiText.Review, RibbonEligibility.Revision, 286 ),
        new( "proof-typography", UiText.RibbonTypographyChecks, UiText.Review, RibbonEligibility.Revision, 287 ),
        new( "proof-ocr", UiText.RibbonOcrChecks, UiText.Review, RibbonEligibility.Revision, 288 ),
        new( "proof-options", UiText.RibbonProofingOptions, UiText.Review, RibbonEligibility.Revision, 289 ),
        new( "proof-rules", UiText.RibbonProofingRules, UiText.Review, RibbonEligibility.Revision, 290 ),
        new( "detect-language", UiText.RibbonDetectLanguage, UiText.Review, RibbonEligibility.Revision, 291 ),
        new( "book-languages", UiText.RibbonBookLanguages, UiText.Review, RibbonEligibility.Revision, 292 ),
        new( "manage-languages", UiText.RibbonManageProofingLanguages, UiText.Review, RibbonEligibility.Revision, 293 ),
        new( "proof-no-language", UiText.RibbonExcludeSelectionFromProofing, UiText.Review, RibbonEligibility.Revision, 294 ),
        new( "add-project-word", UiText.RibbonAddWordToProjectDictionary, UiText.Review, RibbonEligibility.Revision, 295 ),
        new( "add-personal-word", UiText.RibbonAddWordToPersonalDictionary, UiText.Review, RibbonEligibility.Revision, 296 ),
        new( "manage-dictionaries", UiText.RibbonManageDictionaries, UiText.Review, RibbonEligibility.Revision, 297 ),
        new( "import-dictionary", UiText.RibbonImportDictionary, UiText.Review, RibbonEligibility.Revision, 298 ),
        new( "export-dictionary", UiText.RibbonExportDictionary, UiText.Review, RibbonEligibility.Revision, 299 ),
        new( "ignore-once", UiText.RibbonIgnoreOnce, UiText.Review, RibbonEligibility.Revision, 300 ),
        new( "ignore-all", UiText.RibbonIgnoreAllOccurrences, UiText.Review, RibbonEligibility.Revision, 301 ),
        new( "manage-ignore", UiText.RibbonManageIgnoreList, UiText.Review, RibbonEligibility.Revision, 302 ),
        new( "autocorrect-list", UiText.RibbonAutocorrectReplacementLists, UiText.Review, RibbonEligibility.Revision, 303 ),
        new( "autocorrect-options", UiText.RibbonAutocorrectOptions, UiText.Review, RibbonEligibility.Revision, 304 ),
        new( "dehyphenate", UiText.RibbonDehyphenate, UiText.Review, RibbonEligibility.Revision, 305 ),
        new( "cleanup-ligatures", UiText.RibbonCleanUpLigaturesInScope, UiText.Review, RibbonEligibility.Revision, 306 ),
        new( "cleanup-whitespace", UiText.RibbonWhitespaceCleanup, UiText.Review, RibbonEligibility.Revision, 308 ),
        new( "cleanup-mixed", UiText.RibbonMixedAlphabets, UiText.Review, RibbonEligibility.Revision, 309 ),
        new( "cleanup-repeated", UiText.RibbonRepeatedText, UiText.Review, RibbonEligibility.Revision, 310 ),
        new( "cleanup-confusables", UiText.RibbonConfusableCharacters, UiText.Review, RibbonEligibility.Revision, 311 ),
        new( "transliterate", UiText.RibbonTransliterateSerbianText, UiText.Review, RibbonEligibility.Revision, 312 ),
        new( "issue-navigation", UiText.RibbonNavigateProofingIssues, UiText.Review, RibbonEligibility.Revision, 313 ),
        new( "replace-proof-issue", UiText.RibbonReplaceProofingSuggestion, UiText.Review, RibbonEligibility.Revision, 314 ),
        new( "replace-all-proof", UiText.RibbonReplaceAllMatchingFindings, UiText.Review, RibbonEligibility.Revision, 315 ),
        new( "remove-original-source", UiText.RibbonRemoveOriginalOcrSource, UiText.Compare, RibbonEligibility.Comparison, 316 ),
        new( "remove-revision-source", UiText.RibbonRemoveCurrentEpubSource, UiText.Compare, RibbonEligibility.Comparison, 317 ),
        new( "remove-pdf-source", UiText.RibbonRemoveScannedPdf, UiText.Compare, RibbonEligibility.Comparison, 318 ),
        new( "diff-granularity", UiText.RibbonTextGranularity, UiText.Compare, RibbonEligibility.Comparison, 319 ),
        new( "change-status-filter", UiText.RibbonFilterChangeStatuses, UiText.Compare, RibbonEligibility.Comparison, 320 ),
        new( "skip-change", UiText.RibbonSkipChange, UiText.Compare, RibbonEligibility.Comparison, 321 ),
        new( "mark-unresolved", UiText.RibbonMarkUnresolved, UiText.Compare, RibbonEligibility.Comparison, 322 ),
        new( "batch-selected", UiText.RibbonReviewSelectedChanges, UiText.Compare, RibbonEligibility.Comparison, 323 ),
        new( "review-report", UiText.RibbonComparisonReviewReport, UiText.Compare, RibbonEligibility.Comparison, 325 ),
        new( "panel-issues", UiText.RibbonProofingIssuesPanel, UiText.View, RibbonEligibility.Always, 330 ),
        new( "panel-bookmarks", UiText.RibbonBookmarksPanel, UiText.View, RibbonEligibility.Always, 331 ),
        new( "panel-source", UiText.RibbonSourcePanel, UiText.View, RibbonEligibility.Always, 332 ),
        new( "panel-dictionaries", UiText.RibbonDictionariesPanel, UiText.View, RibbonEligibility.Always, 333 ),
        new( "table-merge-cells", UiText.RibbonMergeCells, UiText.Table, RibbonEligibility.Table, 335 ),
        new( "table-split-cell", UiText.RibbonSplitCell, UiText.Table, RibbonEligibility.Table, 336 ),
        new( "image-align", UiText.RibbonImageAlignment, UiText.Image, RibbonEligibility.Image, 338 ),
        new( "footnote-renumber", UiText.RibbonRenumberFootnotes, UiText.Footnote, RibbonEligibility.Footnote, 340 ),
        new( "footnote-remove", UiText.RibbonRemoveFootnote, UiText.Footnote, RibbonEligibility.Footnote, 341 )
    ];
}
