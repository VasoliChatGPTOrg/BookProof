namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ShowLanguageInventoryAsync() => _sourceWork.RunAsync( async work =>
    {
        if ( CommandRefused( "book-languages" ) || Session.Project.After is not { } book )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var sources = CaptureRevisionTextSources( book );
        var metadata = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
        var excluded = session.Buffers.Count( buffer => buffer is { Side: BookSide.Revision, Error: not null } );
        var uses = await Task.Run( () => sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, work.Token ) ).ToArray(), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var dialog = new LanguageInventoryDialog( uses, metadata, excluded );
        if ( await dialog.ShowDialog<ContentLanguageUse?>( this ).ConfigureAwait(false) is not { } use )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.LanguageInventoryChanged;
            return;
        }
        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, use.Path )
        {
            SourceOffset = use.Offset
        } ).ConfigureAwait(false);
        return;
        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.After, book ) && session.ChangeVersion == version;
    } );
}
