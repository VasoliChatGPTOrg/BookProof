using System.Text;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditAutocorrectListAsync() => RunProofingProjectDialogAsync( "autocorrect-list",
        async ( _, _, Current, token ) =>
    {
        var saved = State.AutocorrectRules.ToArray();
        IReadOnlyList<AutocorrectRule> draft = saved;
        string? error = null;
        while ( Current() )
        {
            var dialog = new AutocorrectListDialog( draft, error );
            if ( await dialog.ShowDialog<AutocorrectListChoice?>( this ) is not { } choice || !Current() )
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
            if ( await PickLiveAsync( UiText.RibbonImport, [ FilePatterns.AutocorrectListPattern ] ) is not { } path || !Current() )
                continue;
            var bytes = await Storage.ReadResourceAsync( path, token );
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
