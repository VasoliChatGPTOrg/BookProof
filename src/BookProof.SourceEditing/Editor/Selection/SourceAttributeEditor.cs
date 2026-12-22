using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Edits the attributes of the element at the Code or Design selection.</summary>
public sealed class SourceAttributeEditor( ISourceDialogHost host )
{
    private const string Command = "element-attributes";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [ ( Command, "EditAttributesOfTheSelectedElement", "code" ) ];

    public void Register<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration => router.Register( Command, EditAsync, unavailable );

    /// <summary>
    /// Offers the element's attributes. Applying commits pending drafts with the change as one undoable transaction that also updates
    /// every reference to a renamed ID.
    /// </summary>
    public Task EditAsync() => host.ContentEdits.RunAsync( Command,
        async edit =>
    {
        var path = edit.Buffer.Path;
        try
        {
            var target = await edit.DescribeAsync( ( source, anchor, active, ct ) => ElementAttributes.Describe( path, source, anchor, active, ct ) );
            if ( !edit.IsCurrent || await host.AttributesAsync( new( target, [ .. edit.Profile.AllowedAttributes ] ) ) is not { } desired
                || !edit.CanApply( SourceEditingText.AttributesContextChanged ) )
                return;
            if ( desired.SequenceEqual( target.Attributes ) )
            {
                edit.Report( SourceEditingText.AttributesUnchanged );
                return;
            }

            await edit.Session.EditElementAttributesAsync( target, desired );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            host.ReportFailure( error, SourceEditingText.ElementAttributesTitle, SourceEditingText.AttributesCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        edit.Report( SourceEditingText.AttributesChanged );
    } );
}
