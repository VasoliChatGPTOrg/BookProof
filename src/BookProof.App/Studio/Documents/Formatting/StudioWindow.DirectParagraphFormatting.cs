using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string DirectParagraphCommand = "paragraph-properties";

    private Task EditParagraphPropertiesAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( DirectParagraphCommand ) )
            return;
        var context = CaptureParagraphDialog();
        var model = SourceLocationModel( context.Source.Buffer );
        var formatting = ParagraphFormatting.Read( model, context.Range, context.Selection.Index );
        var fields = ParagraphFormattingFields.Select( field =>
        {
            var value = formatting.Values[ field.Property ];
            return new ParagraphFormatField( field.Property, field.Label, value.Value, value.Mixed );
        } ).ToImmutableArray();
        var requested = await Dialogs.ParagraphFormattingAsync( this, new( formatting.Count, fields ) );
        if ( requested is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = FormattingText.DirectParagraphTargetChanged;
            return;
        }

        await ChangeParagraphsAsync( DirectParagraphCommand,
            ( selected, indices ) => Session.ApplyParagraphPropertiesAsync( selected, indices, requested, work.Token ), FormattingText.DirectParagraphFormattingApplied );
    } );
}
