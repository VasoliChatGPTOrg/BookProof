using Vipl.BookProof.Workspaces.Edit;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Control CreateEditField( EditRibbonField field ) => field switch
    {
        EditRibbonField.FontFamily => FontFamilyChoice( "StudioFontFamily" ),
        EditRibbonField.FontSize => FontSizeChoice( "StudioFontSize" ),
        EditRibbonField.TextColor => TextColorMenu(),
        EditRibbonField.Highlight => HighlightMenu(),
        EditRibbonField.LineSpacing => LineSpacingMenu(),
        EditRibbonField.Block => RibbonBlockChoice(),
        EditRibbonField.QuickStyles => _ribbon.QuickGallery,
        EditRibbonField.Styles => BuildStyleGallery(),
        EditRibbonField.Design => BuildDesignGallery(),
        EditRibbonField.BookColors => BookColorsGallery(),
        _ => throw new ArgumentOutOfRangeException( nameof( field ) )
    };
}
