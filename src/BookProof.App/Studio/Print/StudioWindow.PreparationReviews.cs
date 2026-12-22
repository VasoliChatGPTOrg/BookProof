using System.Text;
using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PreparationReviews Reviews => field ??= new( new PreparationHost( this ), new( OpenRulesFileAsync, SaveRulesFileAsync ) );

    internal TransformRuleSet TransformRules => Reviews.TransformRules;

    internal CssTransformRuleSet CssTransformRules => Reviews.CssTransformRules;

    internal HtmlTransformRuleSet HtmlTransformRules => Reviews.HtmlTransformRules;

    private async Task<( string Name, string Text )?> OpenRulesFileAsync()
    {
        if ( await PickLiveAsync( AutomationText.TransformRulesImport, [ FilePatterns.TransformRulesPattern ] ) is not { } path || _closed )
            return null;
        var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
        return ( Path.GetFileName( path ), Encoding.UTF8.GetString( bytes.AsSpan() ) );
    }

    private async Task<string?> SaveRulesFileAsync( string serialized )
    {
        if ( await SaveLivePathAsync( FilePatterns.TransformRulesFileName, FilePatterns.TransformRulesPattern ) is not { } path || _closed )
            return null;
        await Storage.WriteTransformRulesAsync( serialized, path, ProtectedFileInputs() );
        return Path.GetFileName( path );
    }

    private sealed class PreparationHost( StudioWindow window ) : FeatureHost( window ), IPreparationReviewHost
    {
        public PrintProfile Profile => Window.PrintSettings.Profile;

        public void ChangeStructure( PrintProfile profile ) => Window.ChangePrintProfile( profile,
            UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Category( PrintSettingCategory.StructureDetection ) ) );

        public UserRuleLibrary ReadRules() => Window._runtime.RuleLibrary.Read();

        public void KeepRules( Func<UserRuleLibrary, UserRuleLibrary> change ) => Window._runtime.RuleLibrary.Keep( change );

        public Task<TransformRulesChoice?> TransformRulesAsync( TransformRulesRequest request ) => Window.Dialogs.TransformRulesAsync( Window, request );

        public Task<CssRulesChoice?> CssRulesAsync( CssRulesRequest request ) => Window.Dialogs.CssRulesAsync( Window, request );

        public Task<HtmlRulesChoice?> HtmlRulesAsync( HtmlRulesRequest request ) => Window.Dialogs.HtmlRulesAsync( Window, request );

        public Task<HtmlMovePreview?> MoveElementsAsync( MoveElementsRequest request ) => Window.Dialogs.MoveElementsAsync( Window, request );

        public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TextNormalizationRequest request ) => Window.Dialogs.TextNormalizationAsync( Window, request );

        public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( OcrHeuristicsRequest request ) => Window.Dialogs.OcrHeuristicsAsync( Window, request );

        public Task<StructureReviewOptions?> StructureDetectionAsync( StructureDetectionRequest request ) => Window.Dialogs.StructureDetectionAsync( Window, request );
    }
}
