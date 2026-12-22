namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterPasteCommands()
    {
        SourcePasteCommands commands = new( ContentEdits,
            ct => ClipboardService.ReadAsync( this, ct ),
            preview => Dialogs.PasteAsync( this, preview ),
            DesignRangeController.AcrossBlocks,
            () => !Selections.UsesCode && _activeText?.IsKeyboardFocusWithin == true,
            DesignRanges.ResumeParagraph,
            message => GlobalStatus.Text = message,
            UiText.Lookup );
        commands.Register( _commandRouter, ContentEditingUnavailable, ClipboardTables.Read,
            table => Dialogs.ClipboardTableAsync( this, table ), SourceTables.InsertRows, () => RichContentText.TableUpdatedDraft );
    }
}
