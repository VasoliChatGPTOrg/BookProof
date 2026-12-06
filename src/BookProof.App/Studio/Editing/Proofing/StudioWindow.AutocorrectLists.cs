using System.Text;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditAutocorrectListAsync() => RunProofingProjectDialogAsync( "autocorrect-list",
        async ( _, _, isCurrent, token ) =>
    {
        var saved = State.AutocorrectRules.ToArray();
        IReadOnlyList<AutocorrectRule> draft = saved;
        string? error = null;
        while ( isCurrent() )
        {
            var dialog = new AutocorrectListDialog( draft, error );
            if ( await dialog.ShowDialog<AutocorrectListChoice?>( this ).ConfigureAwait(false) is not { } choice || !isCurrent() )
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
            if ( await PickLiveAsync( UiText.RibbonImport, [ FilePatterns.AutocorrectListPattern ] ).ConfigureAwait(false) is not { } path || !isCurrent() )
                continue;
            var bytes = await Storage.ReadResourceAsync( path, token ).ConfigureAwait(false);
            try
            {
                var text = new UTF8Encoding( false, true ).GetString( bytes.AsSpan() ).TrimStart( '\ufeff' );
                draft = AutocorrectRule.Validate( draft.Concat( AutocorrectRule.Parse( text ) ) );
            }
            catch ( Exception failure ) when ( failure is DecoderFallbackException or InvalidDataException )
            {
                error = failure is InvalidDataException ? failure.Message : UiText.AutocorrectListInvalidEncoding;
            }
        }
    } );
}
