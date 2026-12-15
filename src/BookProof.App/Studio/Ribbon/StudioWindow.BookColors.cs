using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string BookColorsCommand = "book-colors";
    private const string BookColorsPrefix = BookColorsCommand + ":";

    private void RegisterBookColorCommands()
    {
        _commandRouter.Register( [ "edit-book-palette", "custom-book-colors" ], _ => DesignWorkflows.SaveCustomColorsAsync(), _ => RevisionUnavailable() );
        _commandRouter.RegisterPrefix( BookColorsPrefix, id => DesignWorkflows.ApplyColorsAsync( id[ BookColorsPrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( BookColorsCommand, DesignWorkflows.ChooseColorsAsync, RevisionUnavailable );
        _commandRouter.Register( "use-design-colors", DesignWorkflows.UseDesignColorsAsync,
            () => RevisionUnavailable() ?? ( BookPalette.StylesheetPath( Session.Project.After! ) is null ? FormattingText.TheBookHasNoOwnPalette : null ) );
    }
}
