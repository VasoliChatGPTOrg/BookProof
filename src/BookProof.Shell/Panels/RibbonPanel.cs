using System.Collections.Immutable;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>The Styles tab gallery and the Home quick gallery of one style catalog, with every command control they hold.</summary>
public sealed record StyleGalleryPresentation( Control Content, Control Quick, ImmutableArray<( string Id, Control Control )> Commands );

/// <summary>Keeps the ribbon and its persistent document chrome together across template changes.</summary>
public sealed class RibbonPanel
{
    public TabControl Tabs { get; }
    public ContentControl Gallery { get; }
    public ContentControl QuickGallery { get; }
    public Border Mark { get; }
    public TextBlock Project { get; }
    public TextBlock Save { get; }
    public MenuItem ComparisonOptions { get; }
    public Grid DocumentTitle { get; }
    public StyleGalleryPresentation CurrentGallery { get; private set; }

    public RibbonPanel( INameScope names, string title, bool preview, Border mark, StyleGalleryPresentation gallery )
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
        Mark = RegisterControl( names, "StudioBrandMark", mark );
        Project = RegisterControl( names, "StudioProjectTitle", ChromeText( title ) );
        Save = RegisterControl( names, "StudioSaveState", Text( preview ? ControlsText.Preview : ShellText.Saved, StudioClasses.Muted ) );
        ComparisonOptions = RegisterControl( names, "StudioComparisonOptions", new MenuItem
        {
            Header = ShellText.Options
        } );
        DocumentTitle = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.TitleBar }
        };
        DocumentTitle.Children.Add( Project );
        Place( DocumentTitle, Save, 0, 1 );
    }

    public void ReplaceGallery( StyleGalleryPresentation gallery )
    {
        CurrentGallery = gallery;
        Gallery.Content = gallery.Content;
        QuickGallery.Content = gallery.Quick;
    }
}
