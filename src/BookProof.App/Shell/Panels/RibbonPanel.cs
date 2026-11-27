namespace BookProof.App.Shell.Panels;

/// <summary>Keeps the ribbon and its persistent document chrome together across template changes.</summary>
internal sealed class RibbonPanel
{
    internal TabControl Tabs { get; }
    internal ContentControl Gallery { get; }
    internal TextBlock ApplicationName { get; }
    internal TextBlock Project { get; }
    internal TextBlock Save { get; }
    internal MenuItem ComparisonOptions { get; }
    internal StackPanel Identity { get; }
    internal Grid DocumentTitle { get; }

    internal RibbonPanel( INameScope names, string title, bool preview )
    {
        Tabs = RegisterControl( names, "StudioRibbon", new TabControl
        {
            Classes = { "studio-ribbon" }
        } );
        Gallery = RegisterControl( names, "StudioStyleGallery", new ContentControl() );
        ApplicationName = Text( UiText.ApplicationName, "brand" );
        Project = RegisterControl( names, "StudioProjectTitle", ChromeText( title ) );
        Save = RegisterControl( names, "StudioSaveState", Text( preview ? UiText.Preview : UiText.Saved, "muted" ) );
        ComparisonOptions = RegisterControl( names, "StudioComparisonOptions", new MenuItem
        {
            Header = UiText.Options
        } );
        Identity = Row( RegisterControl( names, "StudioBrandMark", BrandMark.Create() ), ApplicationName );
        Identity.Classes.Add( "studio-ribbon-identity" );
        DocumentTitle = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { "studio-title-bar" }
        };
        DocumentTitle.Children.Add( Project );
        Place( DocumentTitle, Save, 0, 1 );
    }
}
