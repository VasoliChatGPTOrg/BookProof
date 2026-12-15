namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>The Styles tab gallery and the Home quick gallery of one style catalog, with every command control they hold.</summary>
internal sealed record StyleGalleryPresentation( Control Content, Control Quick, ImmutableArray<( string Id, Control Control )> Commands );

/// <summary>Keeps the ribbon and its persistent document chrome together across template changes.</summary>
internal sealed class RibbonPanel
{
    internal TabControl Tabs { get; }
    internal ContentControl Gallery { get; }
    internal ContentControl QuickGallery { get; }
    internal Border Mark { get; }
    internal TextBlock Project { get; }
    internal TextBlock Save { get; }
    internal MenuItem ComparisonOptions { get; }
    internal Grid DocumentTitle { get; }
    internal StyleGalleryPresentation CurrentGallery { get; private set; }

    internal RibbonPanel( INameScope names, string title, bool preview, StyleGalleryPresentation gallery )
    {
        Tabs = RegisterControl( names, "StudioRibbon", new TabControl
        {
            Classes = { StudioClasses.Ribbon }
        } );
        CurrentGallery = gallery;
        Gallery = RegisterControl( names, "StudioStyleGallery", new ContentControl
        {
            Content = gallery.Content
        } );
        QuickGallery = RegisterControl( names, "StudioQuickStyleGallery", new ContentControl
        {
            Content = gallery.Quick
        } );
        Mark = RegisterControl( names, "StudioBrandMark", BrandMark.Create() );
        Project = RegisterControl( names, "StudioProjectTitle", ChromeText( title ) );
        Save = RegisterControl( names, "StudioSaveState", Text( preview ? ControlsText.Preview : UiText.Saved, StudioClasses.Muted ) );
        ComparisonOptions = RegisterControl( names, "StudioComparisonOptions", new MenuItem
        {
            Header = UiText.Options
        } );
        DocumentTitle = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.TitleBar }
        };
        DocumentTitle.Children.Add( Project );
        Place( DocumentTitle, Save, 0, 1 );
    }

    internal void ReplaceGallery( StyleGalleryPresentation gallery )
    {
        CurrentGallery = gallery;
        Gallery.Content = gallery.Content;
        QuickGallery.Content = gallery.Quick;
    }
}
