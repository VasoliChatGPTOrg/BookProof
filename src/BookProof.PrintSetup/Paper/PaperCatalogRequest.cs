namespace Vipl.BookProof.PrintSetup;

/// <summary>What the paper catalog opens at: its search, or the fields for a person's own dimensions.</summary>
public enum PaperCatalogStart
{
    Search,
    CustomSize
}

/// <summary>A paper as it lies: a format with its short edge across, or turned so that its long edge is the width.</summary>
public sealed record PaperChoice( PaperFormat Format, bool Landscape )
{
    /// <summary>The width as printed.</summary>
    public long WidthMicrometers => Landscape ? Format.HeightMicrometers : Format.WidthMicrometers;

    /// <summary>The height as printed.</summary>
    public long HeightMicrometers => Landscape ? Format.WidthMicrometers : Format.HeightMicrometers;
}

/// <summary>What the paper catalog is opened for (#415).</summary>
/// <param name="Setting">The paper setting the chosen size is for: the trim or the sheet.</param>
/// <param name="Current">The paper the setting resolves to now.</param>
/// <param name="Unit">The unit sizes are shown and typed in.</param>
/// <param name="Favorites">The person's favorite formats, which the catalog marks and changes.</param>
/// <param name="Printers">The printers whose papers the list can be narrowed to when a person asks for it.</param>
/// <param name="Start">What has the focus first.</param>
public sealed record PaperCatalogRequest( PrintSettingDefinition Setting, PaperChoice Current, PaperUnit Unit, IPaperFavorites Favorites, IPrinters Printers, PaperCatalogStart Start );
