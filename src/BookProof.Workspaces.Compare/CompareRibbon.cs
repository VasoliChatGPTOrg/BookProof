using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Compare;

/// <summary>The Compare page places shared actions and live comparison controls without creating a window.</summary>
internal static class CompareRibbon
{
    internal static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Compare;
        return new( new( tab, 100, () => text( "Compare" ) ),
            new RibbonSection( tab, "sources", 10, Sources ),
            new RibbonSection( tab, "comparison", 20, Comparison ),
            new RibbonSection( tab, "typography", 30, Typography ),
            new RibbonSection( tab, "changes", 40, Changes ),
            new RibbonSection( tab, "review", 50, Review ),
            new RibbonSection( tab, "batch", 60, Batch ) );

        RibbonGroupContent Sources() => new( text( "Sources" ),
            0,
            new RibbonColumn( Source( text( "RibbonOriginalOcr" ), "open-original", "remove-original-source" ),
                Source( text( "RibbonCurrentEpub" ), "open-revision", "remove-revision-source" ) ),
            new RibbonColumn( Source( text( "RibbonScannedPdf" ), "open-pdf", "remove-pdf-source" ),
                new RibbonRow( Icon( "project-properties", text( "RibbonSourceProperties" ), "info" ),
                    new RibbonChoiceMenu( text( "VisibleReferenceSources" ), "layers",
                        ( text( "RibbonOriginalOcr" ), ReferenceSourceCommands.Original ), ( text( "RibbonScannedPdf" ), ReferenceSourceCommands.Pdf ) )
                    {
                        ControlName = "StudioReferenceSources",
                        ShowLabel = false
                    } ) ) );

        RibbonChoiceMenu Source( string title, string open, string remove ) => new( title, "chevron-down",
            ( text( "RibbonChooseFile" ), open ), ( text( "RibbonSourceProperties" ), "project-properties" ), ( text( "RibbonRemoveSource" ), remove ) );

        RibbonGroupContent Comparison() => new( text( "Comparison" ),
            0,
            new RibbonColumn(
                new RibbonRow( Small( "two-way", text( "Label2Way" ), "compare" ),
                    Small( "three-way", text( "Label3Way" ), "three-way" ),
                    new RibbonButton( "swap-text-panes", text( "SwapTextPanes" ), "sync", RibbonCommandSize.Icon, Checkable: true ) ),
                new RibbonChoiceMenu( text( "RibbonDiffOptions" ),
                    "settings",
                    ( text( "RibbonTextGranularity" ), "diff-granularity" ),
                    ( text( "IgnoreWhitespace" ), "ignore-whitespace" ),
                    ( text( "RibbonStyleComparison" ), "change-types" ),
                    ( text( "RibbonHtmlStructure" ), "source-diff" ) ) ),
            new RibbonField( RibbonFieldKind.ComparisonOptions ) );

        RibbonGroupContent Typography() => new( text( "UniformTypographyGroup" ),
            1,
            new RibbonColumn( new RibbonButton( "uniform-typography", text( "UniformTypography" ), "compare", RibbonCommandSize.Small, Checkable: true ),
                Small( "uniform-typography-settings", text( "UniformTypographySettings" ), "settings" ) ) );

        RibbonGroupContent Changes() => new( text( "Changes" ),
            0,
            new RibbonColumn(
                new RibbonRow( Icon( "first-change", text( "RibbonFirstChange" ), "first" ),
                    Icon( "previous", text( "PreviousChange" ), "previous" ),
                    Icon( "next", text( "NextChange" ), "next" ),
                    Icon( "last-change", text( "RibbonLastChange" ), "last" ),
                    new RibbonField( RibbonFieldKind.ChangePosition ) ),
                new RibbonRow(
                    new RibbonChoiceMenu( text( "RibbonChangeStatus" ),
                        "filter",
                        ( text( "RibbonAllChanges" ), "review-filter-all" ),
                        ( text( "RibbonUnresolved" ), "review-filter-pending" ),
                        ( text( "RibbonConfirmed" ), "review-filter-reviewed" ),
                        ( text( "RibbonRestored" ), "review-filter-restored" ),
                        ( text( "RibbonSkipped" ), "review-filter-skipped" ) ),
                    new RibbonChoiceMenu( text( "RibbonTypes" ),
                        "filter",
                        ( text( "ChangeAspectText" ), "change-types" ),
                        ( text( "RibbonFormatting" ), "change-types" ),
                        ( text( "RibbonHtmlStructure" ), "change-types" ),
                        ( text( "Whitespace" ), "change-types" ),
                        ( text( "RibbonPageMarkers" ), "change-types" ) ) ) ) );

        RibbonGroupContent Review() => new( text( "Review" ),
            0,
            new RibbonButton( "accept", text( "RibbonConfirmChange" ), "accept", RibbonCommandSize.Large ),
            new RibbonColumn( Small( "restore", text( "RestoreOriginal" ), "undo" ), Small( "focus-correction", text( "RibbonEditManually" ), "edit" ) ),
            new RibbonColumn( Small( "skip-change", text( "RibbonSkipChange" ), "skip" ), Small( "mark-unresolved", text( "RibbonMarkUnresolved" ), "restore" ) ) );

        RibbonGroupContent Batch() => new( text( "RibbonBatch" ),
            3,
            new RibbonColumn( new RibbonChoiceMenu( text( "BatchReview" ),
                "layers",
                ( text( "RibbonSelectedChanges" ), "batch-selected" ),
                ( text( "RibbonVisibleChanges" ), "accept-visible" ),
                ( text( "RibbonCurrentSection" ), "accept-file" ),
                ( text( "RibbonEntireBook" ), "batch-whole-book" ) ),
                Small( "review-report", text( "RibbonReviewReport" ), "export-epub" ) ),
            Small( "mode-edit", text( "ReturnToEditor" ), "edit" ) );
    }

    private static RibbonButton Small( string id, string label, string icon ) => new( id, label, icon, RibbonCommandSize.Small );

    private static RibbonButton Icon( string id, string label, string icon ) => new( id, label, icon, RibbonCommandSize.Icon );
}
