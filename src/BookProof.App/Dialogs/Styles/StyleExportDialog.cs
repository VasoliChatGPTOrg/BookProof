namespace Vipl.BookProof.App.Dialogs;

/// <summary>Chooses the definitions a style library holds; the book's user styles start checked.</summary>
internal sealed class StyleExportDialog : StyleCatalogDialog
{
    /// <summary>The check boxes, once built; the primary button they enable is made first and reads them when pressed.</summary>
    private readonly CheckBox[]? _choices;

    internal StyleExportDialog( IReadOnlyList<NamedStyle> styles )
    {
        Title = UiText.RibbonExportStyleLibrary;
        Classes.Add( "studio-unused-styles-dialog" );
        var export = PrimaryButton( UiText.StyleLibraryExportAction, () => CheckedStyles( _choices ?? [] ) is { IsEmpty: false } ids ? ids : null );
        Register( "StyleExportConfirm", export );
        _choices = StyleCheckList( styles, BookStyles.IsUserStyle, "StyleExport-", export );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.StyleLibraryExportHelp ) ], export, StyleCheckFields( _choices ) );
    }
}
