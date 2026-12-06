using Vipl.BookProof.App.Dialogs.Source;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CurrentSourceScope = "scope-current-xhtml";
    private const string WholeBookSourceScope = "scope-source-book";
    private const string SelectionSourceScope = "scope-source-selection";
    private string? _sourceScope;

    private static ViewChoice<string>[] SourceScopes => [ new( CurrentSourceScope, UiText.OptimizationCurrentHtml ),
        new( WholeBookSourceScope, UiText.RibbonWholeBook ), new( SelectionSourceScope, UiText.OptimizationSelection ) ];

    private void RegisterScopedSourceCommands()
    {
        _commandRouter.Register( "source-scope", SelectSourceScopeAsync, ContentEditingUnavailable );
        _commandRouter.Register( SourceScopes.Select( option => option.Value ).ToArray(), SetSourceScope, _ => ContentEditingUnavailable() );
    }

    private async Task SelectSourceScopeAsync()
    {
        if ( CommandRefused( "source-scope" ) )
            return;
        var options = SourceScopes;
        var current = _sourceScope ?? CurrentSourceScope;
        var dialog = new TextChoiceDialog( UiText.RibbonSourceOperationScope,
            [ options.Single( option => option.Value == current ), .. options.Where( option => option.Value != current ) ], UiText.Apply );
        if ( await dialog.ShowDialog<string?>( this ).ConfigureAwait(false) is { } choice && !CommandRefused( "source-scope" ) )
        {
            SetSourceScope( choice );
        }
    }

    private void SetSourceScope( string scope )
    {
        _sourceScope = scope;
        GlobalStatus.Text = SourceScopes.Single( choice => choice.Value == scope ).Caption;
    }

    private Task TransformScopedSourceAsync( string command, string title, bool clean ) => RunContentDialogAsync( command,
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
        var files = CaptureRevisionTextSources( input.Source.Book, scope == WholeBookSourceScope ? null : input.Source.Buffer.Path );
        var format = clean ? null : State.ViewFor( input.Source.Buffer.Side, input.Source.Buffer.Path ).SourceFormat;
        var options = clean ? await new ScopedSourceCleanupOptionsDialog().ShowDialog<SourceCleanupOptions?>( this ).ConfigureAwait(false) : null;
        if ( clean && options is null || !Current() )
            return;
        var previews = await Task.Run( () => files.Select( file => Preview( file.Path, file.Text ) ).ToArray(), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var changes = previews.Where( file => file.Before != file.After ).ToArray();
        var report = format is null ? null : UiText.Format( UiText.SourceFormattingLongLines,
            previews.Sum( change => SourceFormatting.CountLongLines( change.After, format ) ), format.Width );
        var preview = new ScopedSourcePreviewDialog( title, SourceScopes.Single( option => option.Value == scope ).Caption, changes, report );
        if ( await preview.ShowDialog<bool>( this ).ConfigureAwait(false) != true )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        await session.ApplySourceTransformationsAsync( changes, work.Token ).ConfigureAwait(false);
        await RefreshLiveAsync( false ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && !_closed && scope == _sourceScope && CurrentContentDialog( context );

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
