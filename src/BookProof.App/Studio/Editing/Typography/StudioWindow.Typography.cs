namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterTypographyCommands()
    {
        TypographyWorkflows workflow = new( FormattingAdapter, ContentEdits );
        _commandRouter.Register( "dehyphenate", workflow.PreviewDehyphenationAsync, ContentEditingUnavailable );
        _commandRouter.Register( [ "transliterate", "transliterate-to-cyrillic", "transliterate-to-latin" ], workflow.PreviewTransliterationAsync, _ => ContentEditingUnavailable() );
        _commandRouter.Register( "cleanup-confusables", workflow.PreviewConfusablesAsync, ContentEditingUnavailable );
        _commandRouter.Register( "cleanup-mixed", () => workflow.InspectTextAsync( "cleanup-mixed", ScriptDiagnostics.Inspect, ( findings, scope ) => new ScriptFindingsDialog( findings, scope ) ), ContentEditingUnavailable );
        _commandRouter.Register( "cleanup-repeated", () => workflow.InspectTextAsync( "cleanup-repeated", RepeatedText.Inspect, ( findings, scope ) => new RepeatedTextDialog( findings, scope ) ), ContentEditingUnavailable );
        _commandRouter.Register( "book-languages", () => _sourceWork.RunAsync( LanguageReview.ShowInventoryAsync ), RevisionUnavailable );
        _commandRouter.Register( "cleanup-whitespace", workflow.PreviewWhitespaceAsync, ContentEditingUnavailable );
        RegisterProofingSettings();
        RegisterProofingNavigation();
        RegisterProofingCorrections();
        RegisterProofingScans();
        _commandRouter.Register( "expand-ligatures", workflow.PreviewLigaturesAsync, InlineFormattingUnavailable );
        _commandRouter.Register( "cleanup-unicode", workflow.PreviewNormalizationAsync, ContentEditingUnavailable );
        TypographyCommands typography = new( ContentEditingUnavailable, () => ContentEdits.HasSelectedText );
        typography.Register( _commandRouter, workflow.Actions );
    }
}
