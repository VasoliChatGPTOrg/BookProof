using Vipl.BookProof.App.Dialogs.Source;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool ActiveSourceIsCss => !PdfFocused && ActiveBuffer is { Side: BookSide.Revision, ReadOnly: false } buffer &&
        Session.Project.After?.FindResource( buffer.Path )?.Group == ResourceGroup.Styles;

    private string? FormatSourceUnavailable() => ActiveSourceIsCss
        ? ActiveBuffer?.Error is null ? null : UiText.FixTheInvalidSourceDraftBeforeTransformingIt
        : SourceTransformUnavailable();

    private async Task ConfigureSourceFormattingAsync()
    {
        if ( CommandRefused( "source-format-options" ) )
            return;
        var buffer = ActiveBuffer ?? Session.Open( BookSide.Revision, State.ActivePath! );
        var snapshot = CaptureSource( buffer );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var current = view.SourceFormat ?? new SourceLineFormat( Indentation: view.SourceIndentationSize, Tabs: !view.SourceTabsToSpaces );
        if ( await new SourceFormatOptionsDialog( current ).ShowDialog<SourceLineFormat?>( this ).ConfigureAwait(false) is not { } options || !OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        view.SourceFormat = options;
        await FormatSourceAsync().ConfigureAwait(false);
    }

    private Task FormatConfiguredSourceAsync( SourceBuffer buffer, SourceLineFormat options, bool css ) => _sourceEdits.RunAsync( async work =>
    {
        var snapshot = CaptureSource( buffer );
        var source = snapshot.Text;
        var formatted = await Task.Run( () => css ? SourceFormatting.FormatLongCss( source, options, work.Token )
            : SourceFormatting.FormatLongXhtml( source, 0, source.Length, options, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !work.IsCurrent || !OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        var review = FormatLinePreview( source, formatted );
        var change = new SourceFileTransformation( buffer.Path, source, formatted.Text, [ review ] );
        var report = UiText.Format( UiText.SourceFormattingLongLines, SourceFormatting.CountLongLines( formatted.Text, options ), options.Width );
        var dialog = new ScopedSourcePreviewDialog( UiText.FormatSource, buffer.Path, formatted.Edits.Count == 0 ? [] : [ change ], report );
        if ( await dialog.ShowDialog<bool>( this ).ConfigureAwait(false) != true )
            return;
        if ( !work.IsCurrent || !OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
        {
            GlobalStatus.Text = UiText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        CaptureWorkspaceReading();
        await ReplaceSourceAsync( buffer, formatted.Text, formatted.MapOffset ).ConfigureAwait(false);
        GlobalStatus.Text = report;
    } );

    private static SourceCleanupPreview FormatLinePreview( string source, FormattedSource formatted ) => new( source,
        formatted.Text,
        formatted.Edits.Select( edit => new SourceCleanupChange( edit.Start, edit.Before.Length, edit.Before, edit.After, ErrorText.SourceLineFormattingChange ) ).ToArray() );
}
