namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record ParagraphDialogContext( ParagraphSelection Selection, SourceSnapshot Source,
        long Version, DocumentSelection? Range, string Committed );

    private ParagraphDialogContext CaptureParagraphDialog()
    {
        var selection = StyleSelection!;
        var buffer = Session.Open( selection.Side, selection.Path );
        var source = CaptureSource( buffer );
        return new( selection, source, Session.ChangeVersion, State.ViewFor( selection.Side, selection.Path ).Selection,
            source.Book.GetDocumentSource( buffer.Path ) );
    }

    private bool ParagraphDialogCurrent( ParagraphDialogContext context ) =>
        OwnsSource( context.Source ) && context.Source.DraftUnchanged && Session.ChangeVersion == context.Version && StyleSelection == context.Selection &&
        State.ViewFor( context.Selection.Side, context.Selection.Path ).Selection == context.Range &&
        context.Source.Book.GetDocumentSource( context.Source.Buffer.Path ) == context.Committed;
}
