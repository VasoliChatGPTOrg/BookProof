

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    [ AvaloniaFact( DisplayName = "Each change entry shows its file, block, paragraph number, source line and page when they are known" ) ]
    public void EachChangeEntryShowsItsPlace()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        studio.UpdateLayout();
        var details = Find<ListBox>( studio, "StudioChanges" ).GetVisualDescendants().OfType<Border>()
            .Where( border => border.Classes.Contains( "studio-change-card" ) )
            .Select( card => card.GetVisualDescendants().OfType<TextBlock>().Single( label => label.Classes.Contains( "studio-change-location" ) ).Text ?? "" )
            .ToArray();
        Assert.True( details.Length > 0 && details.All( detail => detail.Contains( '¶' ) )
            && details.Any( detail => detail.StartsWith( "book.xhtml", StringComparison.Ordinal ) && detail.Contains( UiText.Format( ReviewText.ChangeLineSuffix, 4 ), StringComparison.Ordinal )
                && detail.Contains( UiText.Format( ReviewText.ChangePageSuffix, "2" ), StringComparison.Ordinal ) ),
            "The change entries did not show their paragraph, line and page: " + string.Join( " | ", details ) );
    }
}
