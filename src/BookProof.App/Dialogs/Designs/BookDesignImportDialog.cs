namespace Vipl.BookProof.App.Dialogs;

/// <summary>Previews an imported design: its name after collisions, its style count and palette; it is saved only after confirmation.</summary>
internal sealed class BookDesignImportDialog : StudioDialog
{
    internal BookDesignImportDialog( BookDesignImport import )
    {
        Title = UiText.RibbonImportBookDesign;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var confirm = Register( "BookDesignImportConfirm", PrimaryButton( UiText.ImportBookDesignAction, () => true ) );
        List<Control> lines =
        [
            DialogTitle( Title ),
            StudioControls.WrappedText( UiText.Format( UiText.BookDesignImportSummary, import.Design.Name, import.Design.Styles.Length ) ),
            StudioControls.WrappedText( import.Palette is { } palette ? UiText.Format( UiText.BookDesignImportPalette, palette.Name ) : UiText.BookDesignImportNoPalette )
        ];
        if ( import.CollidedName is { } collided )
        {
            lines.Add( Register( "BookDesignImportCollision", StudioControls.WrappedText( UiText.Format( UiText.BookDesignImportCollision, collided, import.Design.Name ) ) ) );
        }

        Content = ScrollingForm( lines, confirm, new StackPanel() );
    }
}
