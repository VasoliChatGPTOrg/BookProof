namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Writes an element's attributes and the references to a renamed ID as one undoable revision transaction.</summary>
    public Task EditElementAttributesAsync( AttributeTarget target, ImmutableArray<ElementAttribute> desired, CancellationToken ct = default )
    {
        var profile = Project.Profile;
        return RevisionTransactionAsync( ( book, token ) => ElementAttributes.ApplyAsync( book, target, desired, profile, token ), ErrorText.TheElementChangedBeforeItsAttributesWereApplied, ct );
    }
}
