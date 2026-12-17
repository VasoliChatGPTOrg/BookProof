using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CurrentSourceScope = SourceTransformCommands.Chapter;
    private const string WholeBookSourceScope = SourceTransformCommands.Book;
    private const string SelectionSourceScope = SourceTransformCommands.Selection;
    private string? _sourceScope;

    private static ViewChoice<string>[] SourceScopes => [ new( CurrentSourceScope, FormattingText.OptimizationCurrentHtml ),
        new( WholeBookSourceScope, UiText.RibbonWholeBook ), new( SelectionSourceScope, ControlsText.OptimizationSelection ) ];

    private async Task SelectSourceScopeAsync()
    {
        if ( CommandRefused( "source-scope" ) )
            return;
        var options = SourceScopes;
        var current = _sourceScope ?? CurrentSourceScope;
        using var dialog = new DialogViewWindow( new TextChoiceDialog( UiText.RibbonSourceOperationScope,
            [ options.Single( option => option.Value == current ), .. options.Where( option => option.Value != current ) ], ControlsText.Apply ) );
        if ( await dialog.ShowDialog<string?>( this ) is { } choice && !CommandRefused( "source-scope" ) )
        {
            SetSourceScope( choice );
        }
    }

    private void SetSourceScope( string scope )
    {
        _sourceScope = scope;
        GlobalStatus.Text = SourceScopes.Single( choice => choice.Value == scope ).Caption;
    }

    private Task TransformScopedSourceAsync( string command, string title, bool clean ) => ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var scope = _sourceScope!;
        var session = Session;
        var range = scope == SelectionSourceScope ? input.Range : ( SourceSelection? ) null;
        if ( range is { } selection && selection.Anchor == selection.Active )
        {
            GlobalStatus.Text = UiText.SelectSourceRangeFirst;
            return;
        }
        if ( session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Error: not null } ) )
        {
            GlobalStatus.Text = UiText.FixTheInvalidSourceDraftBeforeTransformingIt;
            return;
        }
        var files = Selections.ReadRevision( input.Source.Book, scope == WholeBookSourceScope ? null : input.Source.Buffer.Path );
        var format = clean ? null : State.ViewFor( input.Source.Buffer.Side, input.Source.Buffer.Path ).SourceFormat;
        var options = clean ? await DialogViewWindow.ShowAsync<SourceCleanupOptions?>( this, new ScopedSourceCleanupOptionsDialog() ) : null;
        if ( clean && options is null || !Current() )
            return;
        var previews = await Task.Run( () => files.Select( file => Preview( file.Path, file.Text ) ).ToArray(), work.Token );
        if ( !Current() )
            return;
        var changes = previews.Where( file => file.Before != file.After ).ToArray();
        var report = format is null ? null : UiText.Format( UiText.SourceFormattingLongLines,
            previews.Sum( change => SourceFormatting.CountLongLines( change.After, format ) ), format.Width );
        ScopedSourcePreviewDialog preview = new( title, SourceScopes.Single( option => option.Value == scope ).Caption, changes, report );
        if ( !await DialogViewWindow.ShowAsync<bool>( this, preview ) )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = SourceEditingText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        await session.ApplySourceTransformationsAsync( changes, work.Token );
        await RefreshAfterDraftEditAsync();
        return;

        bool Current() => work.IsCurrent && !_closed && scope == _sourceScope && ContentEdits.IsCurrent( context );

        SourceFileTransformation Preview( string path, string source )
        {
            var start = range is { } selected ? Math.Min( selected.Anchor, selected.Active ) : 0;
            var end = range is { } limited ? Math.Max( limited.Anchor, limited.Active ) : source.Length;
            var edited = options is not null ? SourceCleanup.Preview( source, options, start, end, work.Token )
                : format is null ? SourceFormatting.PreviewXhtml( source, start, end, work.Token )
                : FormatLinePreview( source, SourceFormatting.FormatLongXhtml( source, start, end, format, work.Token ) );
            return new( path, source, edited.After, [ edited ] );
        }
    } );
}
