using System.Globalization;

namespace Vipl.BookProof.App.Dialogs.Languages;

internal sealed class LanguageDetectionDialog : StudioDialog
{
    internal LanguageDetectionDialog( DetectedLanguage result, bool canApply )
    {
        Title = UiText.RibbonDetectLanguage;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var confidence = result.Evidence switch
        {
            LanguageEvidence.Strong => UiText.DetectedLanguageStrongEvidence,
            LanguageEvidence.Moderate => UiText.DetectedLanguageModerateEvidence,
            LanguageEvidence.MixedScripts => UiText.DetectedLanguageMixedScripts,
            LanguageEvidence.Insufficient => UiText.DetectedLanguageInsufficient,
            _ => UiText.DetectedLanguageAmbiguous
        };
        var details = result.Tag is { } tag
            ? UiText.Format( UiText.DetectedLanguageCandidate, CultureInfo.GetCultureInfo( tag ).DisplayName, tag, confidence )
            : confidence;
        var apply = PrimaryButton( UiText.Apply, () => result.Tag );
        apply.IsEnabled = canApply && result.Tag is not null;
        Content = ScrollingForm( [ DialogTitle( Title ) ], apply, StudioControls.WrappedText( details ) );
    }
}
