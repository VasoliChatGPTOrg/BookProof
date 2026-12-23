namespace Vipl.BookProof.Ribbon;

/// <summary>The host supplies the document language, available categories and counts from the current report.</summary>
public enum ValidationRibbonField
{
    Language, CategoryMenu, SeverityCount, CategoryCount
}

/// <summary>EPUB and Validation are shared by several workspaces. Both operate on the same committed revision.</summary>
public static class ValidationRibbons
{
    public static WorkspaceRibbon Epub( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Epub;
        const string metadata = "metadata";
        var tools = new RibbonTools( text );
        return new( new( tab, 60, () => text( "EPUB" ) ),
            new RibbonSection( tab, "source", 10, Source ),
            new RibbonSection( tab, "drafts", 20, Drafts ),
            new RibbonSection( tab, "structure", 30, Structure ),
            new RibbonSection( tab, "package", 40, Package ),
            new RibbonSection( tab, "validation", 50, Validate ) );

        RibbonGroupContent Source() => tools.Group( "Source",
            1,
            tools.Large( "view-code", "RibbonEditHtml", "code" ),
            tools.Pair( ( "stylesheet", "RibbonEditCss", "stylesheet" ), ( "format-source", "FormatSource", "align-left" ) ),
            new RibbonColumn( tools.Small( "clean-html", "CleanHTML", "sparkle" ),
                new RibbonChoiceMenu( text( "RibbonSourceScope" ), "document", ( text( "OptimizationCurrentHtml" ), "scope-current-xhtml" ),
                    ( text( "RibbonWholeBook" ), "scope-source-book" ), ( text( "OptimizationSelection" ), "scope-source-selection" ) ) ),
            new RibbonControl<ValidationRibbonField>( ValidationRibbonField.Language ) );

        RibbonGroupContent Drafts() => tools.Group( "RibbonDrafts",
            0,
            new RibbonSplitButton( "apply-drafts", text( "ApplyDrafts" ), "accept", ( text( "RibbonApplySelected" ), "apply-selected-drafts" ), ( text( "RibbonApplyAll" ), "apply-drafts" ) ),
            new RibbonColumn( tools.Icon( "drafts", "RibbonDrafts", "draft" ), tools.Icon( "discard-draft", "DiscardDraft", "undo" ) ) );

        RibbonGroupContent Structure() => tools.Group( "Structure",
            1,
            new RibbonColumn( new RibbonRow( tools.Icon( "toc", "RibbonEditToc", "outline" ),
                new RibbonChoiceMenu( text( "RibbonSpineOrder" ),
                    "layers",
                    ( text( "MoveTheSelectedDocumentEarlier" ), "file-move-up" ),
                    ( text( "MoveTheSelectedDocumentLater" ), "file-move-down" ),
                    ( text( "MergeTheSelectedDocumentWithTheNext" ), "file-merge-next" ),
                    ( text( "MoveTheSelectedBlocksToThePreviousDocument" ), "move-blocks-previous" ),
                    ( text( "MoveTheSelectedBlocksToTheNextDocument" ), "move-blocks-next" ) )
                {
                    ShowLabel = false
                } ),
                new RibbonRow( tools.Icon( "generate-toc", "RibbonGenerateToc", "refresh" ), tools.Icon( "page-list", "RibbonPageList", "bookmark" ) ) ) );

        RibbonGroupContent Package() => tools.Group( "RibbonPackage",
            1,
            new RibbonColumn( new RibbonRow( tools.Icon( metadata, "AllowedMetadata", "info" ), tools.Icon( "book-cover", "RibbonCover", "image" ), tools.Icon( "edit-manifest", "RibbonManifest", "list" ) ),
                new RibbonRow( tools.Icon( metadata, "RibbonBookLanguage", "globe" ), tools.Icon( "focus-book", "RibbonResources", "folder" ), tools.Icon( metadata, "RibbonIdentifiers", "document" ) ) ) );

        RibbonGroupContent Validate() => tools.Group( "Validation",
            0,
            tools.Large( "validation", "ValidateCommittedRevision", "validation" ),
            Profiles( text ),
            new RibbonColumn( new RibbonRow( tools.Icon( "accessibility-audit", "RibbonAccessibilityAudit", "eye" ), tools.Icon( "validation-cancel", "CancelRunningValidation", "close" ) ),
                new RibbonRow( tools.Icon( "problem-previous", "RibbonPreviousProblem", "previous" ), tools.Icon( "problem-next", "RibbonNextProblem", "next" ) ) ) );
    }

    public static WorkspaceRibbon Validation( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Validation;
        var tools = new RibbonTools( text );
        return new( new( tab, 90, () => text( "Validation" ) ),
            new RibbonSection( tab, "checks", 10, Checks ),
            new RibbonSection( tab, "findings", 20, Findings ),
            new RibbonSection( tab, "profiles", 30, () => tools.Group( "RibbonValidationProfiles", 1, Profiles( text ) ) ) );

        RibbonGroupContent Checks() => tools.Group( "RibbonChecks",
            0,
            tools.Large( "validation", "ValidateCommittedRevision", "validation" ),
            tools.Pair( ( "validation-cancel", "Cancel", "close" ), ( "validate-active-source", "RibbonValidateSource", "code" ) ),
            tools.Pair( ( "accessibility-audit", "RibbonAccessibilityAudit", "eye" ), ( "validation-epubcheck", "RibbonEpubCheck", "reviewed" ) ),
            new RibbonColumn( tools.Small( "print-preflight", "PrintCommandPreflight", "print-preflight" ) ) );

        RibbonGroupContent Findings() => tools.Group( "RibbonFindings",
            0,
            tools.Large( "focus-validation", "RibbonProblems", "warning" ),
            new RibbonColumn( new RibbonRow( tools.Icon( "problem-previous", "RibbonPreviousProblem", "previous" ),
                tools.Icon( "problem-next", "RibbonNextProblem", "next" ),
                new RibbonChoiceMenu( text( "RibbonProblemSeverity" ),
                    "filter",
                    ( text( "AllSeverities" ), "problem-filter-all" ),
                    ( text( "ErrorsFilter" ), "problem-filter-errors" ),
                    ( text( "WarningsFilter" ), "problem-filter-warnings" ),
                    ( text( "SuggestionsFilter" ), "problem-filter-suggestions" ) )
                {
                    ShowLabel = false
                },
                new RibbonControl<ValidationRibbonField>( ValidationRibbonField.CategoryMenu ) ),
                new RibbonControl<ValidationRibbonField>( ValidationRibbonField.SeverityCount ) ),
            new RibbonControl<ValidationRibbonField>( ValidationRibbonField.CategoryCount ) );
    }

    private static RibbonColumn Profiles( Func<string, string> text ) => new(
        new RibbonChoiceMenu( text( "ValidationProfileCommand" ), "settings", ( text( "RibbonEpub3" ), "validation-epub3" ), ( text( "RibbonEpub2" ), "validation-epub2" ), ( text( "RibbonCustom" ), "validation-profile" ) ),
        new RibbonChoiceMenu( text( "RibbonExportReport" ), "export-epub", ( text( "Html" ), "report-html" ), ( text( "RibbonJson" ), "report" ), ( text( "ChangeAspectText" ), "report-text" ) ) );
}
