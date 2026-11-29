namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task ShowLanguageInventoryAsync() => _sourceWork.RunAsync( async work =>
    {
        if ( CommandRefused( "book-languages" ) || Session.Project.After is not { } book )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var drafts = session.Buffers.Where( buffer => buffer.Side == BookSide.Revision ).ToDictionary( buffer => buffer.Path, StringComparer.Ordinal );
        var sources = book.AllDocuments
            .Where( document => drafts.GetValueOrDefault( document.Path )?.Error is null )
            .Select( document => ( document.Path, Text: drafts.GetValueOrDefault( document.Path )?.Draft ?? book.GetDocumentSource( document.Path ) ) )
            .ToArray();
        var metadata = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).Distinct( StringComparer.OrdinalIgnoreCase ).ToArray();
        var excluded = drafts.Values.Count( buffer => buffer.Error is not null );
        var uses = await Task.Run( () => sources.SelectMany( source => ContentLanguages.Read( source.Path, source.Text, work.Token ) ).ToArray(), work.Token );
        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.After, book ) && session.ChangeVersion == version;
        if ( !Current() )
            return;
        var dialog = new LanguageInventoryDialog( uses, metadata, excluded );
        if ( await dialog.ShowDialog<ContentLanguageUse?>( this ) is not { } use )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.LanguageInventoryChanged;
            return;
        }
        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, use.Path )
        {
            SourceOffset = use.Offset
        } );
    } );
}
