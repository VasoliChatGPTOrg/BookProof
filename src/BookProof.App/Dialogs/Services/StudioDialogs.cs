namespace Vipl.BookProof.App.Dialogs;

/// <summary>Shows each editor as a themed dialog owned by the requesting window.</summary>
internal sealed class StudioDialogs( IWorkspaceStorage storage ) : IStudioDialogs
{
    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<TResult>( owner, view );

    public ImageFiles Images { get; } = ImageFilesOf( storage );

    /// <summary>The image dialog's access to files outside the book through <paramref name="storage"/>.</summary>
    internal static ImageFiles ImageFilesOf( IWorkspaceStorage storage ) =>
        new( provider => storage.PickAsync( provider, RichContentText.ImportImageFile, [ .. ImageAsset.FilePatterns ] ), storage.ReadImageAsync );

    public string NormalizationTitle => PrintSetupText.PrintCommandNormalizeText;

    public OcrHeuristicsLabels OcrLabels => new( PrintSetupText.PrintCommandHeuristics, PrintSetupText.PrintSettingUnwrapFactor,
        PrintSetupText.PrintSettingSceneReplacement, RuleCaption );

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

    public StructureDetectionLabels StructureLabels => new( PrintSetupText.PrintSettingChapterXpath,
        PrintSetupText.PrintSettingChapterMark,
        PrintSetupText.PrintSettingBreakXpath,
        PrintSetupText.PrintSettingStartXpath,
        PrintSetupText.PrintSettingRemoveFirstImage,
        [ PrintSetupText.PrintSettingTocLevel1, PrintSetupText.PrintSettingTocLevel2, PrintSetupText.PrintSettingTocLevel3 ],
        MarkCaption );

    /// <summary>A chapter separator as the print setting names its choice.</summary>
    private static string MarkCaption( ChapterMark mark ) =>
        PrintSettingText.Choice( PrintSettingRegistry.Find( "chapterMark" )!, StructureReviewOptions.ChapterMarkChoices[ ( int ) mark ] );

#if BOOKPROOF_PUBLISHING
    public PublicationTargets TargetsFor( Window owner ) => owner is StudioWindow studio ? studio.OutputTargets : new( _ => false );
#endif
}
