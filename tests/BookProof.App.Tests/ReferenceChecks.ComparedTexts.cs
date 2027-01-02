using System.Text;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    // #736 ("Allow two UTF-8 texts or linked sources", "Name every pane by role, file and permission", "Preview comparison direction and scope",
    // "Reject editing of references and preserve their bytes"). Both files are chosen in the window, as a person chooses them.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Two texts are chosen for comparison: the preview states direction and scope, the panes state role, file and permission, and no file changes" ) ]
    public void ComparedTextFiles()
    {
        var scan = TextFile( "scan.txt", "\uFEFFПрви ред.\r\n\r\nДруги ред.\r\n" );
        var corrected = TextFile( "corrected.txt", "Први ред.\n\nДруги, исправљен ред.\n" );
        var ( scanned, edited ) = ( File.ReadAllBytes( scan ), File.ReadAllBytes( corrected ) );
        var studio = OpenStudio( "edit" );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.txt" ) ? corrected : null );
        Execute( studio, "open-revision" );
        WaitForUi( () => studio.Session.Project.After is not null );
        Assert.Equal( ( "corrected.epub", true ), ( studio.Session.Project.After!.Name, studio.Session.Project.After.IsEpub ) );
        Assert.Equal( ControlsText.Format( ShellText.RevisionIsANewEpub, "corrected.txt" ), studio.GlobalStatus.Text );

        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.txt" ) ? scan : null );
        var ( preview, opening ) = OpenViewDialog<StudioWindow.SourcePreviewDialog>( studio, "open-original" );
        var texts = preview.GetVisualDescendants().OfType<TextBlock>().Select( text => text.Text ?? "" ).ToArray();
        string original = Source( DocumentSurfacesText.OriginalOcrSourceHeader, "scan.txt", ControlsText.ReadOnly ),
            revision = "↓ " + Source( DocumentSurfacesText.CurrentEpubSourceHeader, "corrected.epub", ControlsText.Editable ),
            scope = ControlsText.Format( ShellText.SettingsChoice, ReviewText.TextContent, ChangeTypeText.Scope( studio.Session.Project.Options.Scope ) );
        Assert.Equal( [ original, revision, scope ], texts.Where( text => text == original || text == revision || text == scope ) );
        SaveCapture( preview, "win19-736-preview.png" );
        InvokeTextDialogButton( preview, ShellText.OpenOriginalBook, opening );
        WaitForUi( () => studio.Session.Project.Before is not null );

        Execute( studio, "two-way" );
        Assert.Equal( [ DocumentSurfacesText.OriginalOcrSourceHeader, "scan.txt · scan.xhtml", ControlsText.ReadOnly ], Identity( BookSide.Original ) );
        Assert.Equal( [ DocumentSurfacesText.CurrentEpubSourceHeader, "corrected.epub · corrected.xhtml", ControlsText.Editable ], Identity( BookSide.Revision ) );
        SaveLaidOutCapture( studio, "win19-736-compared-texts.png" );

        var reference = studio.Session.Open( BookSide.Original, studio.Session.Project.Before!.Documents[ 0 ].Path );
        Assert.True( reference.ReadOnly );
        Assert.ThrowsAny<InvalidOperationException>( () => studio.Session.UpdateDraft( reference, "<html/>" ) );
        Assert.False( reference.Modified );
        Assert.Equal( scanned, Task.Run( () => studio.Session.Project.Before.ExportBytesAsync() ).GetAwaiter().GetResult() );
        Assert.Equal( scanned, File.ReadAllBytes( scan ) );
        Assert.Equal( edited, File.ReadAllBytes( corrected ) );
        return;

        string TextFile( string name, string text )
        {
            var path = Path.Combine( TempDirectory, name );
            File.WriteAllText( path, text, new UTF8Encoding( false ) );
            return path;
        }

        static string Source( string role, string file, string permission ) => ControlsText.Format( ControlsText.ThreePartDetail, role, file, permission );

        IEnumerable<string> Identity( BookSide side ) =>
            SourceHeader( studio, side ).GetVisualDescendants().OfType<TextBlock>()
                .Where( text => text.IsEffectivelyVisible )
                .Select( text => text.Text ?? "" )
                .Take( 3 );
    }
}
