namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Gives the selected text a font family or size, with its managed rule, as one undoable revision transaction, and returns the
    /// document source with the selection covering the same text.
    /// </summary>
    public Task<SourceStructureResult> ApplyCharacterStyleAsync( CharacterTarget target, string property, string value, CancellationToken ct = default )
        => ApplyCharacterPropertiesAsync( target, new Dictionary<string, string>
        {
            [ property ] = value
        }, ct );

    /// <summary>Applies only the requested CSS properties to the exact text range through the isolated override layer.</summary>
    public async Task<SourceStructureResult> ApplyCharacterPropertiesAsync( CharacterTarget target, IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
    {
        var inputs = DirectFormatting.ValidateProperties( properties );
        var profile = Project.Profile;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            result = await DirectFormatting.TextAsync( book, target, inputs, profile, token ).ConfigureAwait( false );
        }, ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied, ct ).ConfigureAwait( false );
        return result ?? throw new InvalidOperationException( ErrorText.TheTextChangedBeforeItsCharacterFormattingWasApplied );
    }
}
