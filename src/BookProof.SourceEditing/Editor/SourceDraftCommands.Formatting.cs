namespace Vipl.BookProof.SourceEditing;

public sealed partial class SourceDraftCommands
{
    public string CurrentScope => _sourceScope ?? CurrentSourceScope;

    public SourceTransformActions Actions => new( FormatSourceAsync, ConfigureSourceFormattingAsync, CleanSourceAsync, SelectSourceScopeAsync, SetSourceScope, EditSourceStructureAsync );

    private const string CurrentSourceScope = SourceTransformCommands.Chapter;
    private const string WholeBookSourceScope = SourceTransformCommands.Book;
    private const string SelectionSourceScope = SourceTransformCommands.Selection;
    private string? _sourceScope;

    private async Task SelectSourceScopeAsync()
    {
        if ( host.CommandRefused( "source-scope" ) )
            return;
        var options = host.SourceScopes;
        var current = CurrentScope;
        var dialog = new TextChoiceDialog( host.Text( "RibbonSourceOperationScope" ),
            [ options.Single( option => option.Value == current ), .. options.Where( option => option.Value != current ) ], ControlsText.Apply );
        if ( await host.ShowAsync<string?>( dialog ) is { } choice && !host.CommandRefused( "source-scope" ) )
        {
            SetSourceScope( choice );
        }
    }

    private void SetSourceScope( string scope )
    {
        _sourceScope = scope;
        host.ShowStatus( host.SourceScopes.Single( choice => choice.Value == scope ).Caption );
    }

    private Task TransformScopedSourceAsync( string command, string title, bool clean ) => host.ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var scope = _sourceScope!;
        var session = Session;
        var range = scope == SelectionSourceScope ? input.Range : ( SourceSelection? ) null;
        if ( range is { } selection && selection.Anchor == selection.Active )
        {
            host.ShowStatus( SourceEditingText.SelectSourceRangeFirst );
            return;
        }
        if ( session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Error: not null } ) )
        {
            host.ShowStatus( host.Text( "FixTheInvalidSourceDraftBeforeTransformingIt" ) );
            return;
        }
        var files = Selections.ReadRevision( input.Source.Book, scope == WholeBookSourceScope ? null : input.Source.Buffer.Path );
        var format = clean ? null : State.ViewFor( input.Source.Buffer.Side, input.Source.Buffer.Path ).SourceFormat;
        var options = clean ? await host.ShowAsync<SourceCleanupOptions?>( new ScopedSourceCleanupOptionsDialog() ) : null;
        if ( clean && options is null || !Current() )
            return;
        var previews = await Task.Run( () => files.Select( file => Preview( file.Path, file.Text ) ).ToArray(), work.Token );
        if ( !Current() )
            return;
        var changes = previews.Where( file => file.Before != file.After ).ToArray();
        var report = format is null ? null : ControlsText.Format( SourceEditingText.SourceFormattingLongLines,
            previews.Sum( change => SourceFormatting.CountLongLines( change.After, format ) ), format.Width );
        ScopedSourcePreviewDialog preview = new( title, host.SourceScopes.Single( option => option.Value == scope ).Caption, changes, report );
        if ( !await host.ShowAsync<bool>( preview ) )
            return;
        if ( !Current() )
        {
            host.ShowStatus( SourceEditingText.SourceContextChangedWhileTheCleanupPreviewWasOpen );
            return;
        }
        await session.ApplySourceTransformationsAsync( changes, work.Token );
        await host.RefreshAfterDraftEditAsync();
        return;

        bool Current() => work.IsCurrent && !host.Closed && scope == _sourceScope && host.ContentEdits.IsCurrent( context );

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

    private async Task ConfigureSourceFormattingAsync()
    {
        if ( host.CommandRefused( "source-format-options" ) )
            return;
        var buffer = host.ActiveBuffer ?? Session.Open( BookSide.Revision, State.ActivePath! );
        var snapshot = Selections.CaptureSource( buffer );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var current = view.SourceFormat ?? new SourceLineFormat( Indentation: view.SourceIndentationSize, Tabs: !view.SourceTabsToSpaces );
        if ( await host.ShowAsync<SourceLineFormat?>( new SourceFormatOptionsDialog( current ) ) is not { } options || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        view.SourceFormat = options;
        await FormatSourceAsync();
    }

    private Task FormatConfiguredSourceAsync( SourceBuffer buffer, SourceLineFormat options, bool css ) => host.SourceEdits.RunAsync( async work =>
    {
        var snapshot = Selections.CaptureSource( buffer );
        var source = snapshot.Text;
        var formatted = await Task.Run( () => css ? SourceFormatting.FormatLongCss( source, options, work.Token )
            : SourceFormatting.FormatLongXhtml( source, 0, source.Length, options, work.Token ), work.Token );
        if ( !work.IsCurrent || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
            return;
        var review = FormatLinePreview( source, formatted );
        var change = new SourceFileTransformation( buffer.Path, source, formatted.Text, [ review ] );
        var report = ControlsText.Format( SourceEditingText.SourceFormattingLongLines, SourceFormatting.CountLongLines( formatted.Text, options ), options.Width );
        ScopedSourcePreviewDialog dialog = new( host.FormatTitle, buffer.Path, formatted.Edits.Count == 0 ? [] : [ change ], report );
        if ( !await host.ShowAsync<bool>( dialog ) )
            return;
        if ( !work.IsCurrent || !Selections.OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
        {
            host.ShowStatus( SourceEditingText.SourceContextChangedWhileTheCleanupPreviewWasOpen );
            return;
        }
        host.CaptureWorkspaceReading();
        await host.ReplaceSourceAsync( buffer, formatted.Text, formatted.MapOffset );
        host.ShowStatus( report );
    } );

    private static SourceCleanupPreview FormatLinePreview( string source, FormattedSource formatted ) => new( source,
        formatted.Text,
        formatted.Edits.Select( edit => new SourceCleanupChange( edit.Start, edit.Before.Length, edit.Before, edit.After, SourceEditingText.SourceLineFormattingChange ) ).ToArray() );
}
