namespace Vipl.BookProof.App.Dialogs;

/// <summary>Chooses the definitions a style library holds; the book's user styles start checked.</summary>
internal sealed class StyleExportDialog : StyleCatalogDialog
{
    internal StyleExportDialog( IReadOnlyList<NamedStyle> styles )
    {
        Title = UiText.RibbonExportStyleLibrary;
        Classes.Add( "studio-unused-styles-dialog" );
        CheckBox[] choices = [];
        var export = PrimaryButton( UiText.StyleLibraryExportAction, () => CheckedStyles( choices ) is { IsEmpty: false } ids ? ids : null );
        Register( "StyleExportConfirm", export );
        choices = StyleCheckList( styles, BookStyles.IsUserStyle, "StyleExport-", export );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.StyleLibraryExportHelp ) ], export, StyleCheckFields( choices ) );
    }
}
