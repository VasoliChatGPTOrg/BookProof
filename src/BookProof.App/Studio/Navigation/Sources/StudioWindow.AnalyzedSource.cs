namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Opens an exact analyzed source only while its owner, committed text and draft still match.</summary>
    private async Task OpenAnalyzedSourceAsync( InspectionSource source, Func<bool> current, string changedMessage )
    {
        if ( FileWriteInProgress || !current() )
            return;
        var session = Session;
        var book = session.BookFor( source.Side );
        var document = book?.FindDocument( source.Path );
        var text = document?.Serialize() ?? ( book?.Resources.TryGetValue( source.Path, out var bytes ) == true ? Book.Decode( bytes ) : null );
        if ( text != source.Text )
        {
            GlobalStatus.Text = changedMessage;
            return;
        }

        var buffer = session.Open( source.Side, source.Path );
        if ( buffer.Draft != source.Text )
        {
            GlobalStatus.Text = UiText.ThisFindingDescribesCommittedContentItsSourceHasA;
            return;
        }

        var snapshot = Selections.CaptureSource( buffer );
        State.ViewFor( source.Side, source.Path ).Editor = EditorView.Code;
        await OpenExplorerLocationAsync( new DocumentLocation( source.Side, source.Path )
        {
            SourceOffset = source.Offset ?? 0
        }, OwnsTarget );
        if ( !OwnsTarget() || !Views[ source.Side ].Editors.TryGetValue( source.Path, out var editor ) )
            return;
        var offset = source.Offset ?? 0;
        new SourceSelection( offset, offset + source.Length ).Restore( editor, true );
        Linked.RevealCodeCaret( source.Side, editor );
        var location = source.Offset.HasValue
            ? UiText.Format( UiText.AnalyzedSourcePosition, UiText.Caption( source.Side ), source.Path, source.Line, source.Column )
            : UiText.Format( UiText.AnalyzedResourcePosition, UiText.Caption( source.Side ), source.Path );
        GlobalStatus.Text = location + ( source.Offset.HasValue ? UiText.CheckedSourceSelectedSuffix : UiText.ResourceOpenedWithoutRangeSuffix );
        return;

        bool OwnsTarget() => Selections.OwnsSource( snapshot ) && snapshot.DraftUnchanged && State.Editor == EditorView.Code && current();
    }
}
