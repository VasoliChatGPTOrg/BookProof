using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

public static class CharacterStyleEdits
{
    extension( EditingSession session )
    {
        /// <summary>
        /// Gives the selected text a font family or size, with its managed rule, as one undoable revision transaction, and returns the
        /// document source with the selection covering the same text.
        /// </summary>
        public Task<SourceStructureResult> ApplyCharacterStyleAsync( CharacterTarget target, string property, string value, CancellationToken ct = default )
            => session.ApplyCharacterPropertiesAsync( target, new Dictionary<string, string>
            {
                [ property ] = value
            }, ct );

        /// <summary>Applies only the requested CSS properties to the exact text range through the isolated override layer.</summary>
        public async Task<SourceStructureResult> ApplyCharacterPropertiesAsync( CharacterTarget target, IReadOnlyDictionary<string, string> properties, CancellationToken ct = default )
        {
            var inputs = DirectFormatting.ValidateProperties( properties );
            var profile = session.Project.Profile;
            SourceStructureResult? result = null;
            await session.EditRevisionAsync( async ( book, token ) =>
            {
                result = await DirectFormatting.TextAsync( book, target, inputs, profile, token ).ConfigureAwait( false );
            }, StyleEngineErrors.TheTextChangedBeforeItsCharacterFormattingWasApplied, ct ).ConfigureAwait( false );
            return result ?? throw new InvalidOperationException( StyleEngineErrors.TheTextChangedBeforeItsCharacterFormattingWasApplied );
        }
    }
}
