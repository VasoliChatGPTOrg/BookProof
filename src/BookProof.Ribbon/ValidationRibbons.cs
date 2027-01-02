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
        var tools = new RibbonTools( text );
        return new( new( tab, 60, () => text( "EPUB" ) ),
            new RibbonSection( tab, "package", 10, Package ),
            new RibbonSection( tab, "structure", 20, Structure ),
            new RibbonSection( tab, "source", 30, Source ),
            new RibbonSection( tab, "drafts", 40, Drafts ),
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
            new RibbonSplitButton( "apply-drafts", text( "ApplyDrafts" ), "accept", ( text( "RibbonApplySelected" ), "apply-selected-drafts" ), ( text( "ApplyDrafts" ), "apply-drafts" ) ),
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
                tools.Icons( ( "generate-toc", "RibbonGenerateToc", "refresh" ), ( "page-list", "RibbonPageList", "bookmark" ) ) ) );

        RibbonGroupContent Package() => tools.Group( "RibbonPackage",
            1,
            new RibbonColumn( tools.Icons( ( "metadata", "Metadata", "metadata" ), ( "book-cover", "RibbonBookCover", "image" ), ( "edit-manifest", "RibbonManifest", "list" ) ),
                tools.Icons( ( "metadata-language", "RibbonBookLanguage", "globe" ), ( "focus-book", "RibbonResources", "folder" ), ( "metadata-identifier", "RibbonIdentifiers", "document" ) ) ) );

        RibbonGroupContent Validate() => tools.Group( "Validation",
            0,
            tools.Large( "validation", "ValidateCommittedRevision", "validation" ),
            Profiles( text ),
            new RibbonColumn( tools.Icons( ( "accessibility-audit", "RibbonAccessibilityAudit", "eye" ), ( "validation-cancel", "CancelRunningValidation", "close" ) ),
                tools.Icons( ( "problem-previous", "RibbonPreviousProblem", "previous" ), ( "problem-next", "RibbonNextProblem", "next" ) ) ) );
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
            new RibbonColumn( tools.Small( "validation-cancel", "Cancel", "close" ) with
            {
                Name = text( "CancelRunningValidation" )
            }, tools.Small( "validate-active-source", "RibbonValidateSource", "code" ) ),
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
