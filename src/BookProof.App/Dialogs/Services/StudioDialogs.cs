namespace Vipl.BookProof.App.Dialogs;

/// <summary>Shows each editor as a themed dialog owned by the requesting window.</summary>
internal sealed class StudioDialogs( IWorkspaceStorage storage ) : IStudioDialogs
{
    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<TResult>( owner, view );

    public Task<ImageDialogChoice?> ImageAsync( Window owner, ImageDialogRequest request ) =>
        DialogViewWindow.ShowAsync<ImageDialogChoice?>( owner, new SourceImageDialog( ImageFilesOf( storage ), request ) );

    /// <summary>The image dialog's access to files outside the book through <paramref name="storage"/>.</summary>
    internal static ImageFiles ImageFilesOf( IWorkspaceStorage storage ) =>
        new( provider => storage.PickAsync( provider, RichContentText.ImportImageFile, [ .. ImageAsset.FilePatterns ] ), storage.ReadImageAsync );

    public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( Window owner, TextNormalizationRequest request ) =>
        DialogViewWindow.ShowAsync<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?>( owner, new TextNormalizationDialog( request, PrintSetupText.PrintCommandNormalizeText ) );

    public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( Window owner, OcrHeuristicsRequest request ) =>
        DialogViewWindow.ShowAsync<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?>( owner, new OcrHeuristicsDialog( request,
            new( PrintSetupText.PrintCommandHeuristics, PrintSetupText.PrintSettingUnwrapFactor, PrintSetupText.PrintSettingSceneReplacement, RuleCaption ) ) );

    private static string RuleCaption( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => PrintSetupText.PrintSettingUnwrap,
        HeuristicRule.Dehyphenate => PrintSetupText.PrintSettingDehyphenate,
        HeuristicRule.BlankParagraphs => PrintSetupText.PrintSettingBlankParas,
        HeuristicRule.SceneBreaks => PrintSetupText.PrintSettingSceneBreaks,
        HeuristicRule.EntityIndent => PrintSetupText.PrintSettingEntityIndent,
        HeuristicRule.RenumberHeadings => PrintSetupText.PrintSettingRenumberHeadings,
        HeuristicRule.Italicize => PrintSetupText.PrintSettingItalicize,
        _ => PrintSetupText.PrintSettingDetectHeadings
    };

    public Task<StructureReviewOptions?> StructureDetectionAsync( Window owner, StructureDetectionRequest request ) =>
        DialogViewWindow.ShowAsync<StructureReviewOptions?>( owner, new StructureDetectionDialog( request,
            new( PrintSetupText.PrintSettingChapterXpath,
                PrintSetupText.PrintSettingChapterMark,
                PrintSetupText.PrintSettingBreakXpath,
                PrintSetupText.PrintSettingStartXpath,
                PrintSetupText.PrintSettingRemoveFirstImage,
                [ PrintSetupText.PrintSettingTocLevel1, PrintSetupText.PrintSettingTocLevel2, PrintSetupText.PrintSettingTocLevel3 ],
                MarkCaption ) ) );

    /// <summary>A chapter separator as the print setting names its choice.</summary>
    private static string MarkCaption( ChapterMark mark ) =>
        PrintSettingText.Choice( PrintSettingRegistry.Find( "chapterMark" )!, StructureReviewOptions.ChapterMarkChoices[ ( int ) mark ] );

#if BOOKPROOF_PUBLISHING
    public Task<string?> PublicationReadinessAsync( Window owner, PublicationReadiness readiness )
    {
        var targets = owner is StudioWindow studio ? studio.OutputTargets : new PublicationTargets( _ => false );
        return DialogViewWindow.ShowAsync<string?>( owner, new PublicationReadinessDialog( readiness, targets.Settle, targets.Epub ) );
    }
#endif
}
