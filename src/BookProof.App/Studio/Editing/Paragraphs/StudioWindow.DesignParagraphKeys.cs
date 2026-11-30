using AngleSharp.Dom;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void AttachDesignParagraphKeys( DesignParagraphTextBox editor, RenderedDesignDocument document, IElement element )
    {
        if ( element.LocalName == HtmlTags.Preformatted )
            return;
        editor.AddHandler( KeyDownEvent,
            async ( _, args ) =>
        {
            if ( args.Key != Key.Enter || args.KeyModifiers is not ( KeyModifiers.None or KeyModifiers.Shift ) )
                return;
            if ( DesignCompositionActive( editor ) )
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
            SourceStructureResult result;
            try
            {
                result = SourceParagraphKeys.Break( document.Buffer.Draft, range.Anchor, range.Active, soft );
            }
            catch ( InvalidDataException error )
            {
                GlobalStatus.Text = error.Message;
                return;
            }

            if ( await ApplyContentResultAsync( input, result ) )
            {
                ResumeContentParagraph( document.Buffer );
                GlobalStatus.Text = soft ? UiText.DesignSoftBreakInserted : UiText.DesignParagraphBreakInserted;
            }
        },
            RoutingStrategies.Tunnel );
    }
}
