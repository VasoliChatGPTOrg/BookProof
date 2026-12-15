using System.Globalization;

namespace Vipl.BookProof.SourceEditing;

public sealed class LanguageDetectionDialog : DialogView
{
    public LanguageDetectionDialog( DetectedLanguage result, bool canApply )
    {
        Title = SourceEditingText.RibbonDetectLanguage;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var confidence = result.Evidence switch
        {
            LanguageEvidence.Strong => SourceEditingText.DetectedLanguageStrongEvidence,
            LanguageEvidence.Moderate => SourceEditingText.DetectedLanguageModerateEvidence,
            LanguageEvidence.MixedScripts => SourceEditingText.DetectedLanguageMixedScripts,
            LanguageEvidence.Insufficient => SourceEditingText.DetectedLanguageInsufficient,
            _ => SourceEditingText.DetectedLanguageAmbiguous
        };
        var details = result.Tag is { } tag
            ? ControlsText.Format( SourceEditingText.DetectedLanguageCandidate, CultureInfo.GetCultureInfo( tag ).DisplayName, tag, confidence )
            : confidence;
        var apply = Forms.PrimaryButton( ControlsText.Apply, () => result.Tag );
        apply.IsEnabled = canApply && result.Tag is not null;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply, WrappedText( details ) );
    }
}
