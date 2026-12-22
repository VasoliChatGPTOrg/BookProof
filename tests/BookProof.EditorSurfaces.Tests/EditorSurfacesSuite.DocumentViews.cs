using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Themes;
using Xunit;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #649: the panes bring the geometry of their header with its touch value (#573). The check of the shared UI package held it while
    // the shared theme stated it.
    [ AvaloniaFact( DisplayName = "The document panes bring the geometry of their header to every host" ) ]
    public void PanesOwnTheirHeader()
    {
        IStyle[] themes = [ new StudioMetrics(), new EditorSurfacesModule().CreateStyles() ];
        Application.Current!.Styles.AddRange( themes );
        try
        {
            Assert.True( StudioLayout.Columns( "SourcePane.HeaderColumns" ).Count == 3 && StudioLayout.Rows( "SourcePane.Rows" ).Count == 2 );
            Assert.Contains( new KeyValuePair<object, object?>( "Studio.Layout.SourcePane.Rows", "48,*" ), StudioLayout.Replacements( "TouchMetrics" ) );
        }
        finally
        {
            Application.Current.Styles.RemoveAll( themes );
        }
    }

    // The rendered panes of one book are owned apart from the other's and from the drafts, so replacing one or failing to build it leaves
    // the other as it is. The issue behind this check is older than the recorded history, which has it since 5c2a070c9. Moved here from
    // GuiSuite.DocumentViews (#667, #581); the GUI suite keeps the retired Code and Design controls of a whole Studio.
    [ AvaloniaFact( DisplayName = "Rendered resources retire independently before attachment and failed construction cleans up" ) ]
    public void RetiresPanesIndependently()
    {
        DocumentViews views = new();
        List<BookSide> releases = [];
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Text</p></body></html>";
        SourceBuffer original = new( BookSide.Original, "same.xhtml", source, true );
        SourceBuffer revision = new( BookSide.Revision, "same.xhtml", source, false );
        var updates = 0;
        var originalHost = views.Render( BookSide.Original, () => Build( original ) );
        var ( originalPane, revisionPane ) = ( views[ BookSide.Original ], views[ BookSide.Revision ] );
        var originalEditor = originalPane.Editors[ original.Path ];
        var originalModel = originalPane.SourceModel( original, null );
        var revisionHost = views.Render( BookSide.Revision, () => Build( revision ) );
        var preview = revisionPane.OpenDesign( revision, null );
        var replacement = revisionPane.OpenDesign( revision, null );
        revisionPane.ReleaseDesign( preview );
        Assert.True( !preview.IsOpen && replacement.IsCurrent && revisionPane.HasCurrentDesign( revision ) );
        var revisionModel = revisionPane.SourceModel( revision, null );
        Assert.Same( revisionModel, revisionPane.SourceModel( revision, null ) );
        var workspaceReleases = 0;
        views.Register( () => workspaceReleases ++ );
        Assert.Throws<InvalidDataException>( () => views.Render( BookSide.Revision, () =>
        {
            Build( revision );
            throw new InvalidDataException( "Construction probe" );
        } ) );
        revision.Update( "<html" );
        Assert.True( !replacement.IsOpen && updates == 0 && revision is { Error: not null, Draft: "<html" } );
        Assert.True( revisionHost.Content is null && releases is [ BookSide.Revision, BookSide.Revision ] && workspaceReleases == 0 );
        Assert.True( originalPane.Host == originalHost && views.IsCurrent( original, originalEditor ) );
        Assert.Same( originalModel, originalPane.SourceModel( original, null ) );
        Assert.True( revisionPane is { Host: null, CodeScroll: null, DesignScroll: null, Editors.Count: 0 } && !revisionPane.DesignBlocks.Any() && !revisionPane.HasDesign( revision.Path ) );
        Assert.NotSame( revisionModel, revisionPane.SourceModel( revision, null ) );
        views.Clear();
        views.Clear();
        Assert.True( originalHost.Content is null && !views.Editors.Any() && releases is [ _, _, BookSide.Original ] && workspaceReleases == 1 );
        return;

        Control Build( SourceBuffer buffer )
        {
            var pane = views[ buffer.Side ];
            TextEditor editor = new()
            {
                Text = buffer.Draft
            };
            pane.Editors[ buffer.Path ] = editor;
            pane.OpenDesign( buffer, null ).Blocks.Add( 0, new TextBlock() );
            pane.DesignScroll = new ScrollViewer();
            pane.CodeScroll = new ScrollViewer();
            buffer.Changed += Changed;
            views.Register( () =>
            {
                buffer.Changed -= Changed;
                releases.Add( buffer.Side );
            } );
            return editor;
        }

        void Changed( object? sender, EventArgs args ) => updates ++;
    }
}
