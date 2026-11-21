namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string DirectParagraphCommand = "paragraph-properties";

    private Task EditParagraphPropertiesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( DirectParagraphCommand ) )
            return;
        var selection = StyleSelection!;
        var buffer = Session.Open( selection.Side, selection.Path );
        var source = CaptureSource( buffer );
        var committed = source.Book.GetDocumentSource( buffer.Path );
        var version = Session.ChangeVersion;
        var range = State.ViewFor( selection.Side, selection.Path ).Selection;
        var model = SourceLocationModel( buffer );
        var formatting = ParagraphFormatting.Read( model, range, selection.Index );
        var fields = ParagraphFormattingFields.Select( field =>
        {
            var value = formatting.Values[ field.Property ];
            return new ParagraphFormatField( field.Property, field.Label, value.Value, value.Mixed );
        } ).ToImmutableArray();
        var requested = await Dialogs.ParagraphFormattingAsync( this, new( formatting.Count, fields ) );
        if ( requested is null || !work.IsCurrent )
            return;
        if ( !OwnsSource( source ) || !source.DraftUnchanged || Session.ChangeVersion != version || StyleSelection != selection ||
            State.ViewFor( selection.Side, selection.Path ).Selection != range || source.Book.GetDocumentSource( buffer.Path ) != committed )
        {
            GlobalStatus.Text = UiText.DirectParagraphTargetChanged;
            return;
        }

        await ChangeParagraphsAsync( DirectParagraphCommand,
            ( selected, indices ) => Session.ApplyParagraphPropertiesAsync( selected, indices, requested, work.Token ), UiText.DirectParagraphFormattingApplied );
    } );
}
