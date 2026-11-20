internal sealed partial class GuiSuite
{
    private void ChangeLocationChecks()
    {
        Test( "Each change entry shows its file, block, paragraph number, source line and page when they are known",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.UpdateLayout();
            var details = Find<ListBox>( studio, "StudioChanges" ).GetVisualDescendants().OfType<Border>()
                .Where( border => border.Classes.Contains( "studio-change-card" ) )
                .Select( card => card.GetVisualDescendants().OfType<TextBlock>().Single( label => label.Classes.Contains( "studio-change-location" ) ).Text ?? "" )
                .ToArray();
            Check( details.Length > 0 && details.All( detail => detail.Contains( '¶' ) )
                && details.Any( detail => detail.StartsWith( "book.xhtml", StringComparison.Ordinal ) && detail.Contains( UiText.Format( UiText.ChangeLineSuffix, 4 ), StringComparison.Ordinal )
                    && detail.Contains( UiText.Format( UiText.ChangePageSuffix, "2" ), StringComparison.Ordinal ) ),
                "The change entries did not show their paragraph, line and page: " + string.Join( " | ", details ) );
            studio.CloseTestSession();
        } );
    }
}
