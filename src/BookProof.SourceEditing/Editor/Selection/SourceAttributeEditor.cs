using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Edits the attributes of the element at the Code or Design selection.</summary>
public sealed class SourceAttributeEditor( ISourceDialogHost host )
{
    public const string Command = "element-attributes";

    /// <summary>
    /// Offers the element's attributes. Applying commits pending drafts with the change as one undoable transaction that also updates
    /// every reference to a renamed ID.
    /// </summary>
    public Task EditAsync() => host.ContentEdits.RunDialogAsync( Command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var path = input.Source.Buffer.Path;
        try
        {
            var target = await SourceContentEdits.DescribeAsync( input, work, ( source, anchor, active, ct ) => ElementAttributes.Describe( path, source, anchor, active, ct ) );
            if ( !Current() || await host.AttributesAsync( new( target, [ .. context.Profile.AllowedAttributes ] ) ) is not { } desired )
                return;
            if ( !Current() )
            {
                host.ShowStatus( SourceEditingText.AttributesContextChanged );
                return;
            }

            if ( desired.SequenceEqual( target.Attributes ) )
            {
                host.ShowStatus( SourceEditingText.AttributesUnchanged );
                return;
            }

            await input.Source.Session.EditElementAttributesAsync( target, desired );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            host.ReportFailure( error, SourceEditingText.ElementAttributesTitle, SourceEditingText.AttributesCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.ShowStatus( SourceEditingText.AttributesChanged );
        return;

        bool Current() => work.IsCurrent && host.ContentEdits.IsCurrent( context );
    } );
}
