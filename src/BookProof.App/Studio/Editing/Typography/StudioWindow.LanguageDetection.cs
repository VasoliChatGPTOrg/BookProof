namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? LanguageDetectionUnavailable() => Session.Project.After is not { IsEpub: true }
        ? UiText.OpenARevisionEPUBFirst : InlineFormattingUnavailable();

    private Task DetectLanguageAsync() => RunContentDialogAsync( "detect-language",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var candidate = await DescribeContentAsync( input, work, SourceLanguageDetection.Inspect );
        if ( !Current() )
            return;
        var canApply = context.Profile.AllowedElements.Contains( HtmlTags.Span ) && SourceLanguage.AllowsAttributes( context.Profile );
        if ( await new LanguageDetectionDialog( candidate, canApply ).ShowDialog<string?>( this ) is not { } tag )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.LanguageTargetChangedSelectTheCurrentTargetAndRetry;
            return;
        }
        var range = input.Range;
        var result = await Session.ApplyDetectedLanguageAsync( input.Source.Buffer, range.Anchor, range.Active, tag, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.DetectedLanguageApplied );
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );
}
