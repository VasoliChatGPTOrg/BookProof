namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task RunRichContentAsync( string id, Func<RichContentWorkflow<Window>, Task> execute ) =>
        ContentEdits.RunDialogAsync( id,
            ( context, work ) =>
    {
        var input = context.Selection;
        var source = input.Source;
        RichContentTarget target = new( source.Session, source.Book, source.Buffer, source.Text, input.Range.Anchor, input.Range.Active, context.Profile );
        return execute( new( target,
            this,
            Dialogs,
            Current,
            message => GlobalStatus.Text = message,
            ( result, message ) => ContentEdits.ShowTransactionAsync( input, result, message ),
            ( transform, status ) => ContentEdits.TransformAsync( input, transform, status, Current ),
            work.Token ) );

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );
}
