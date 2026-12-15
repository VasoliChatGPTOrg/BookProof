using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Chooses the definitions a style library holds; the book's user styles start checked.</summary>
internal sealed class StyleExportDialog : StyleCatalogDialog
{
    /// <summary>The check boxes, once built; the primary button they enable is made first and reads them when pressed.</summary>
    private readonly CheckBox[]? _choices;

    internal StyleExportDialog( IReadOnlyList<NamedStyle> styles )
    {
        Title = FormattingText.RibbonExportStyleLibrary;
        Classes.Add( StudioClasses.UnusedStylesDialog );
        var export = PrimaryButton( FormattingText.StyleLibraryExportAction, () => CheckedStyles( _choices ?? [] ) is { IsEmpty: false } ids ? ids : null );
        Register( "StyleExportConfirm", export );
        _choices = StyleCheckList( styles, BookStyles.IsUserStyle, "StyleExport-", export );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleLibraryExportHelp ) ], export, StyleCheckFields( _choices ) );
    }
}
