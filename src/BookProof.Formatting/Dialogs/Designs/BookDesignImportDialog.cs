namespace Vipl.BookProof.Formatting;

/// <summary>Previews an imported design: its name after collisions, its style count and palette; it is saved only after confirmation.</summary>
public sealed class BookDesignImportDialog : DialogView
{
    public BookDesignImportDialog( BookDesignImport import )
    {
        Title = FormattingText.RibbonImportBookDesign;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var confirm = Forms.Register( "BookDesignImportConfirm", Forms.PrimaryButton( FormattingText.ImportBookDesignAction, () => true ) );
        List<Control> lines =
        [
            DialogTitle( Title ),
            WrappedText( FormattingText.Format( FormattingText.BookDesignImportSummary, import.Design.Name, import.Design.Styles.Length ) ),
            WrappedText( import.Palette is { } palette ? FormattingText.Format( FormattingText.BookDesignImportPalette, palette.Name ) : FormattingText.BookDesignImportNoPalette )
        ];
        if ( import.CollidedName is { } collided )
        {
            lines.Add( Forms.Register( "BookDesignImportCollision", WrappedText( FormattingText.Format( FormattingText.BookDesignImportCollision, collided, import.Design.Name ) ) ) );
        }

        Content = Forms.ScrollingForm( lines, confirm, new StackPanel() );
    }
}
