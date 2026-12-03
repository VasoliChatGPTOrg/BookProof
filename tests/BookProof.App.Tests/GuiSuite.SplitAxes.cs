using Vipl.BookProof.App.Documents;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void SplitAxisChecks()
    {
        Test( "Both Split orientations adapt equal pane minimums when the available axis grows or shrinks",
            () =>
        {
            var studio = OpenStudio( "edit" );
            foreach ( var stacked in new[] { false, true } )
            {
                using var layout = new LinkedSplitLayout( stacked, .64, new TextBlock(), new TextBlock(), _ =>
                {
                } );
                studio.EditorHost.Content = layout.Grid;
                var baseline = StudioLayout.Number( stacked ? "SourcePane.MinimumStackedHeight" : "SourcePane.MinimumWidth" );
                foreach ( var extent in new[] { 1400d, 300d } )
                {
                    layout.Grid.Width = layout.Grid.Height = extent;
                    studio.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    var first = stacked ? layout.Grid.RowDefinitions[ 0 ].MinHeight : layout.Grid.ColumnDefinitions[ 0 ].MinWidth;
                    var last = stacked ? layout.Grid.RowDefinitions[ 2 ].MinHeight : layout.Grid.ColumnDefinitions[ 2 ].MinWidth;
                    Check( first == last && first >= baseline, "Split minimums differed or shrank below the configured pane minimum" );
                    Check( extent > 1000 ? first > baseline : first == baseline, "A Split axis did not adapt when its available space changed" );
                    Check( stacked ? layout.Grid.ColumnDefinitions.Count == 0 : layout.Grid.RowDefinitions.Count == 0, "The Split created definitions on the other axis" );
                }
            }

            studio.CloseTestSession();
        } );
    }
}
