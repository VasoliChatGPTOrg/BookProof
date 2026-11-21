namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Gives the selected text a font family or size, with its managed rule, as one undoable revision transaction, and returns the
    /// document source with the selection covering the same text.
    /// </summary>
    public async Task<SourceStructureResult> ApplyCharacterStyleAsync( CharacterTarget target, string property, string value, CancellationToken ct = default )
    {
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            result = await CharacterStyles.ApplyAsync( book, target, property, value, token ).ConfigureAwait( false );
        }, ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied, ct ).ConfigureAwait( false );
        return result ?? throw new InvalidOperationException( ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied );
    }
}
