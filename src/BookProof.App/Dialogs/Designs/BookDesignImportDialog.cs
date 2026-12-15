using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Previews an imported design: its name after collisions, its style count and palette; it is saved only after confirmation.</summary>
internal sealed class BookDesignImportDialog : StudioDialog
{
    internal BookDesignImportDialog( BookDesignImport import )
    {
        Title = UiText.RibbonImportBookDesign;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var confirm = Register( "BookDesignImportConfirm", PrimaryButton( FormattingText.ImportBookDesignAction, () => true ) );
        List<Control> lines =
        [
            DialogTitle( Title ),
            WrappedText( UiText.Format( FormattingText.BookDesignImportSummary, import.Design.Name, import.Design.Styles.Length ) ),
            WrappedText( import.Palette is { } palette ? UiText.Format( FormattingText.BookDesignImportPalette, palette.Name ) : FormattingText.BookDesignImportNoPalette )
        ];
        if ( import.CollidedName is { } collided )
        {
            lines.Add( Register( "BookDesignImportCollision", WrappedText( UiText.Format( FormattingText.BookDesignImportCollision, collided, import.Design.Name ) ) ) );
        }

        Content = ScrollingForm( lines, confirm, new StackPanel() );
    }
}
