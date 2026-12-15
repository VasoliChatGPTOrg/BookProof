using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ImmutableArray<string> _bookDesignCommands = [];

    private void RegisterBookDesignCommands()
    {
        RegisterBookColorCommands();
        _commandRouter.RegisterPrefix( "apply-design:", id => DesignWorkflows.ApplyAsync( id[ "apply-design:".Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( "apply-book-design", DesignWorkflows.ApplyCurrentAsync, RevisionUnavailable );
        _commandRouter.Register( "delete-book-design", DesignWorkflows.DeleteCurrentAsync, SavedDesignUnavailable );
        _commandRouter.Register( "new-book-design", () => DesignWorkflows.EditAsync( BookDesignEdit.New ), RevisionUnavailable );
        _commandRouter.Register( "edit-book-design", () => DesignWorkflows.EditAsync( BookDesignEdit.Modify ), RevisionUnavailable );
        _commandRouter.Register( "duplicate-book-design", () => DesignWorkflows.EditAsync( BookDesignEdit.Duplicate ), RevisionUnavailable );
        _commandRouter.Register( "export-book-design", DesignWorkflows.ExportAsync, RevisionUnavailable );
        _commandRouter.Register( "restore-book-design", DesignWorkflows.RestoreOriginalAsync,
            () => RevisionUnavailable() ?? ( BookDesignOrigin.IsAvailable( Session.Project.After! ) ? null : FormattingText.TheBookHasNoOriginalDesign ) );
        _commandRouter.Register( "import-book-design", DesignWorkflows.ImportAsync, RevisionUnavailable );
        _commandRouter.Register( "rename-book-design", DesignWorkflows.RenameAsync, SavedDesignUnavailable );
        _commandRouter.Register( "preview-book-design", DesignWorkflows.PreviewCurrentAsync, RevisionUnavailable );
        return;

        string? SavedDesignUnavailable() => RevisionUnavailable() ?? ( BookThemes.IsPreset( DesignWorkflows.Current() ) ? FormattingText.BuiltinBookThemesAreReadOnly : null );
    }
}
