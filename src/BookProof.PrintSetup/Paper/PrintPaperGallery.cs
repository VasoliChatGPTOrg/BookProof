namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The sizes behind the ribbon's Size and Sheet size buttons (#415: "compact Page Layout Size dropdown with only
/// favorites/recent/common"; the V17 paper menu): each is one click and listed with its exact dimensions in the profile's
/// unit. The last two lines open the paper catalog, which has every format and takes custom dimensions.
/// </summary>
internal sealed class PrintPaperGallery
{
    private readonly Func<PrintProfileEditor> _editor;
    private readonly string _setting;
    private readonly PrintGallery _gallery;
    private readonly StackPanel _sizes = new()
    {
        Name = "PrintPaperSizes"
    };

    /// <param name="editor">The editor of the open project's profile.</param>
    /// <param name="command">The ribbon command of the paper setting.</param>
    /// <param name="openCatalog">Opens the paper catalog for a paper setting, at its search or at the custom dimensions.</param>
    public PrintPaperGallery( Func<PrintProfileEditor> editor, PrintRibbonCommand command, Action<string, PaperCatalogStart> openCatalog )
    {
        _editor = editor;
        _setting = command.Binding.Key!;
        _gallery = new( command.Title, _sizes, Show )
        {
            LinesUp = true
        };
        var ( more, custom ) = ( Line( "search", PrintSetupText.PaperMenuMore ), Line( "ruler", PrintSetupText.PaperMenuCustom ) );
        _gallery.End( more, custom );

        // The gallery has closed by the time these run, so the catalog opens over the window alone.
        more.Click += ( _, _ ) => openCatalog( _setting, PaperCatalogStart.Search );
        custom.Click += ( _, _ ) => openCatalog( _setting, PaperCatalogStart.CustomSize );
    }

    public Flyout Flyout => _gallery.Flyout;

    private static Button Line( string icon, string label )
    {
        var line = new Button
        {
            Content = Row( Glyph( icon ), Text( label ) ),
            Classes = { StudioClasses.Command, StudioClasses.GalleryListAction }
        };
        NameField( line, label );
        return line;
    }

    /// <summary>Lists the sizes for the profile as it stands: its unit and the paper it resolves to.</summary>
    private string Show()
    {
        _gallery.Fit( StudioLayout.Number( "PaperMenu.Width" ) );
        var editor = _editor();
        var unit = PrintSettingsPanel.UnitOf( editor.Profile );
        var current = editor.PaperOf( _setting );
        _sizes.Children.Clear();
        _sizes.Children.AddRange( editor.OfferedPapers.Select( offered =>
        {
            var row = new Grid
            {
                ColumnDefinitions = new( "Auto,*,Auto" ),
                ColumnSpacing = StudioLayout.Number( "PaperMenu.ColumnGap" ),
                Children = { Glyph( "document" ) }
            };
            Place( row, ChromeText( PaperText.Starred( PaperText.Name( offered.Format, unit ), offered.Favorite ) ), 0, 1 );
            Place( row, Text( PaperText.Size( offered.Format, unit ), StudioClasses.Muted ), 0, 2 );
            return _gallery.Choice( offered.Format.Id,
                row,
                PaperText.Listed( offered.Format, unit, offered.Favorite ),
                offered.Format == current.Format,
                () => _editor().ChoosePaper( _setting, current with
                {
                    Format = offered.Format
                } ) );
        } ) );
        return PaperText.Laid( current, unit );
    }
}
