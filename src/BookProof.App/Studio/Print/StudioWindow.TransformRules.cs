using System.Text;
using Vipl.BookProof.Automation.Localization;
using static Vipl.BookProof.Automation.PreparationReviews;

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

    private void RegisterTransformRuleCommands()
    {
        _commandRouter.Register( TextRulesCommand, Reviews.EditTextAsync, RevisionUnavailable );
        _commandRouter.Register( AddTextRuleCommand, Reviews.AddTextRuleAsync, RevisionUnavailable );
        _commandRouter.Register( CssRulesCommand, Reviews.EditCssAsync, RevisionUnavailable );
        _commandRouter.Register( HtmlRulesCommand, Reviews.EditHtmlAsync, RevisionUnavailable );
        _commandRouter.Register( MoveElementsCommand, Reviews.MoveElementsAsync, RevisionUnavailable );
    }

    private sealed class PreparationHost( StudioWindow window ) : IPreparationReviewHost
    {
        public EditingSession Session => window.Session;

        public bool Closed => window._closed;

        public PrintProfile Profile => window.PrintSettings.Profile;

        public bool CommandRefused( string command ) => window.CommandRefused( command );

        public Task RunAsync( Func<LatestOperation.Ticket, Task> workflow ) => window._sourceEdits.RunAsync( workflow );

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();

        public void ChangeStructure( PrintProfile profile ) => window.ChangePrintProfile( profile,
            UiText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Category( PrintSettingCategory.StructureDetection ) ) );

        public UserRuleLibrary ReadRules() => window._runtime.RuleLibrary.Read();

        public void KeepRules( Func<UserRuleLibrary, UserRuleLibrary> change ) => window._runtime.RuleLibrary.Keep( change );

        public Task<TransformRulesChoice?> TransformRulesAsync( TransformRulesRequest request ) => window.Dialogs.TransformRulesAsync( window, request );

        public Task<CssRulesChoice?> CssRulesAsync( CssRulesRequest request ) => window.Dialogs.CssRulesAsync( window, request );

        public Task<HtmlRulesChoice?> HtmlRulesAsync( HtmlRulesRequest request ) => window.Dialogs.HtmlRulesAsync( window, request );

        public Task<HtmlMovePreview?> MoveElementsAsync( MoveElementsRequest request ) => window.Dialogs.MoveElementsAsync( window, request );

        public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TextNormalizationRequest request ) => window.Dialogs.TextNormalizationAsync( window, request );

        public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( OcrHeuristicsRequest request ) => window.Dialogs.OcrHeuristicsAsync( window, request );

        public Task<StructureReviewOptions?> StructureDetectionAsync( StructureDetectionRequest request ) => window.Dialogs.StructureDetectionAsync( window, request );
    }
}
