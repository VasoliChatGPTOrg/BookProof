using AngleSharp.Dom;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void AttachDesignParagraphKeys( DesignParagraphTextBox editor, RenderedDesignDocument document, IElement element )
    {
        if ( element.LocalName == HtmlTags.Preformatted )
            return;
        editor.AddHandler( KeyDownEvent,
            ( _, args ) => Events.Start( async () =>
        {
            var enter = args is { Key: Key.Enter, KeyModifiers: KeyModifiers.None or KeyModifiers.Shift };
            var backward = args.Key == Key.Back;
            var merge = args.KeyModifiers == KeyModifiers.None && ( backward || args.Key == Key.Delete ) &&
                editor.SelectionStart == editor.SelectionEnd && editor.CaretIndex == ( backward ? 0 : editor.Text?.Length );
            if ( ( !enter && !merge ) || DesignCompositionActive( editor ) )
                return;

            args.Handled = true;
            if ( editor.IsReadOnly || !document.IsCurrent || document.Buffer.Error is not null || ContentEditingUnavailable() is not null || ContentUsesCode )
                return;

            var soft = args.KeyModifiers == KeyModifiers.Shift;
            var input = CaptureContentSelection();
            var range = input.Range;
            if ( range.Anchor == range.Active && input.Design?.Active.SourceOffset is null )
            {
                range = ContentTextRange( input );
            }
            SourceStructureResult? result;
            try
            {
                result = merge
                    ? document.Model.CurrentSourceOffset( element ) is { } opening ? SourceParagraphKeys.Merge( document.Buffer.Draft, opening, backward ) : null
                    : SourceParagraphKeys.Break( document.Buffer.Draft, range.Anchor, range.Active, soft );
            }
            catch ( InvalidDataException error )
            {
                GlobalStatus.Text = error.Message;
                return;
            }

            if ( result is not null && await ApplyContentResultAsync( input, result ).ConfigureAwait(false) )
            {
                ResumeContentParagraph( document.Buffer );
                GlobalStatus.Text = merge ? UiText.DesignParagraphsMerged : soft ? UiText.DesignSoftBreakInserted : UiText.DesignParagraphBreakInserted;
            }
        } ),
            RoutingStrategies.Tunnel );
    }
}
