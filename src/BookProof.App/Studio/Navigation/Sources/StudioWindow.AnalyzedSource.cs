namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Opens an exact analyzed source only while its owner, committed text and draft still match.</summary>
    private async Task OpenAnalyzedSourceAsync( InspectionSource source, Func<bool> current, string changedMessage )
    {
        if ( FileWriteInProgress || !current() )
            return;
        if ( Session.BookFor( source.Side ) is not { } book || !source.IsCurrent( book ) )
        {
            GlobalStatus.Text = changedMessage;
            return;
        }
        if ( Session.Open( source.Side, source.Path ).Draft != source.Text )
        {
            GlobalStatus.Text = UiText.ThisFindingDescribesCommittedContentItsSourceHasA;
            return;
        }

        State.ViewFor( source.Side, source.Path ).Editor = EditorView.Code;
        if ( !await Navigator.RevealAsync( new( source.Side, source.Path )
        {
            SourceOffset = source.Offset ?? 0
        }, source.Length, () => State.Editor == EditorView.Code && current() ) )
            return;
        if ( ActiveCode is { } code )
        {
            Linked.RevealCodeCaret( source.Side, code );
        }

        var location = source.Offset.HasValue
            ? UiText.Format( UiText.AnalyzedSourcePosition, UiText.Caption( source.Side ), source.Path, source.Line, source.Column )
            : UiText.Format( UiText.AnalyzedResourcePosition, UiText.Caption( source.Side ), source.Path );
        GlobalStatus.Text = location + ( source.Offset.HasValue ? UiText.CheckedSourceSelectedSuffix : UiText.ResourceOpenedWithoutRangeSuffix );
    }
}
