using System.Text;

namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow
{
    private Task EditAutocorrectOptionsAsync() => RunProofingProjectDialogAsync( "autocorrect-options",
        async ( _, _, isCurrent, _ ) =>
    {
        var before = State.Autocorrect;
        var dialog = new AutocorrectOptionsDialog( before );
        if ( await host.ShowAsync<AutocorrectOptions?>( dialog ) is { } choice && isCurrent() && choice != before )
        {
            ChangeProofingSettings( () => State.Autocorrect = choice );
        }
    } );

    private Task EditAutocorrectListAsync() => RunProofingProjectDialogAsync( "autocorrect-list",
        async ( _, _, isCurrent, token ) =>
    {
        var saved = State.AutocorrectRules.ToArray();
        IReadOnlyList<AutocorrectRule> draft = saved;
        string? error = null;
        while ( isCurrent() )
        {
            var dialog = new AutocorrectListDialog( draft, error );
            if ( await host.ShowAsync<AutocorrectListChoice?>( dialog ) is not { } choice || !isCurrent() )
                return;
            draft = choice.Rules;
            if ( !choice.Import )
            {
                if ( !saved.SequenceEqual( draft ) )
                {
                    ChangeProofingSettings( () => State.AutocorrectRules = [ .. draft ] );
                }
                return;
            }

            error = null;
            if ( await host.PickImportAsync( true ) is not { } path || !isCurrent() )
                continue;
            var bytes = await host.ReadAsync( path, token );
            try
            {
                var text = new UTF8Encoding( false, true ).GetString( bytes.AsSpan() ).TrimStart( '\ufeff' );
                draft = AutocorrectRule.Validate( draft.Concat( AutocorrectRule.Parse( text ) ) );
            }
            catch ( Exception failure ) when ( failure is DecoderFallbackException or InvalidDataException )
            {
                error = failure is InvalidDataException ? failure.Message : ProofingText.AutocorrectListInvalidEncoding;
            }
        }
    } );
}
