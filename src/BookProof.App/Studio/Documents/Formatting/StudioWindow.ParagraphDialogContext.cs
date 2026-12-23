namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The paragraphs a Formatting dialog was opened for, with what must stay unchanged for its answer to apply.</summary>
    private sealed class ParagraphDialogContext( StudioWindow window, ParagraphSelection selection, SourceSnapshot source ) : IParagraphDialogTarget
    {
        private readonly long _version = window.Session.ChangeVersion;
        private readonly string _committed = source.Book.GetDocumentSource( source.Buffer.Path );

        public ParagraphSelection Selection => selection;

        public DocumentSelection? Range { get; } = window.State.ViewInUse( selection.Side, selection.Path ).Selection;

        public DesignDocument Model => window.Linked.SourceLocationModel( source.Buffer );

        public bool IsCurrent =>
            window.Selections.OwnsSource( source ) && source.DraftUnchanged && window.Session.ChangeVersion == _version && window.StyleSelection == selection &&
            window.State.ViewInUse( selection.Side, selection.Path ).Selection == Range &&
            source.Book.GetDocumentSource( source.Buffer.Path ) == _committed;
    }

    private ParagraphDialogContext CaptureParagraphDialog()
    {
        var selection = StyleSelection!;
        return new( this, selection, Selections.CaptureSource( Session.Open( selection.Side, selection.Path ) ) );
    }
}
