using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool ActiveSourceIsCss => !PdfFocused && SourceTransformCommands.WritableStylesheet( Session );

    private async Task ConfigureSourceFormattingAsync()
    {
        if ( CommandRefused( "source-format-options" ) )
            return;
        var buffer = ActiveBuffer ?? Session.Open( BookSide.Revision, State.ActivePath! );
        var snapshot = Selections.CaptureSource( buffer );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var current = view.SourceFormat ?? new SourceLineFormat( Indentation: view.SourceIndentationSize, Tabs: !view.SourceTabsToSpaces );
        if ( await DialogViewWindow.ShowAsync<SourceLineFormat?>( this, new SourceFormatOptionsDialog( current ) ) is not { } options || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        view.SourceFormat = options;
        await FormatSourceAsync();
    }

    private Task FormatConfiguredSourceAsync( SourceBuffer buffer, SourceLineFormat options, bool css ) => _sourceEdits.RunAsync( async work =>
    {
        var snapshot = Selections.CaptureSource( buffer );
        var source = snapshot.Text;
        var formatted = await Task.Run( () => css ? SourceFormatting.FormatLongCss( source, options, work.Token )
            : SourceFormatting.FormatLongXhtml( source, 0, source.Length, options, work.Token ), work.Token );
        if ( !work.IsCurrent || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        var review = FormatLinePreview( source, formatted );
        var change = new SourceFileTransformation( buffer.Path, source, formatted.Text, [ review ] );
        var report = UiText.Format( UiText.SourceFormattingLongLines, SourceFormatting.CountLongLines( formatted.Text, options ), options.Width );
        ScopedSourcePreviewDialog dialog = new( UiText.FormatSource, buffer.Path, formatted.Edits.Count == 0 ? [] : [ change ], report );
        if ( !await DialogViewWindow.ShowAsync<bool>( this, dialog ) )
            return;
        if ( !work.IsCurrent || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
        {
            GlobalStatus.Text = SourceEditingText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        CaptureWorkspaceReading();
        await ReplaceSourceAsync( buffer, formatted.Text, formatted.MapOffset );
        GlobalStatus.Text = report;
    } );

    private static SourceCleanupPreview FormatLinePreview( string source, FormattedSource formatted ) => new( source,
        formatted.Text,
        formatted.Edits.Select( edit => new SourceCleanupChange( edit.Start, edit.Before.Length, edit.Before, edit.After, ErrorText.SourceLineFormattingChange ) ).ToArray() );
}
