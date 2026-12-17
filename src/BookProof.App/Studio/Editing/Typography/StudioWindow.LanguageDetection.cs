namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task DetectLanguageAsync() => ContentEdits.RunDialogAsync( SourceLanguageCommands.Detect,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var candidate = await SourceContentEdits.DescribeAsync( input, work, SourceLanguageDetection.Inspect );
        if ( !Current() )
            return;
        var canApply = context.Profile.AllowedElements.Contains( HtmlTags.Span ) && SourceLanguage.AllowsAttributes( context.Profile );
        if ( await DialogViewWindow.ShowAsync<string?>( this, new LanguageDetectionDialog( candidate, canApply ) ) is not { } tag )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry;
            return;
        }
        var range = input.Range;
        var result = await Session.ApplyDetectedLanguageAsync( input.Source.Buffer, range.Anchor, range.Active, tag, work.Token );
        await ContentEdits.ShowTransactionAsync( input, result, UiText.DetectedLanguageApplied );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );
}
