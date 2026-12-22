using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using PeachDrawing.PDF;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    internal void CaptureReferenceImport( GuiCaptureReport report )
    {
        var studio = OpenRevision( LinkBook() );
        var path = Path.Combine( TempDirectory, "references.bib" );
        File.WriteAllText( path, """
            @book{reading, author={Žić, Ana}, title={O čitanju}, year=2024}
            @article{catalog, title={Bibliografski katalog}}
            @article{catalog, title={Časopis za jezik}}
            """ );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( path );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            foreach ( var ( size, width ) in CaptureWidths )
            {
                ResizeStudio( studio, width );
                var ( dialog, importing ) = OpenViewDialog<ReferenceImportDialog>( studio, "import-references" );
                SelectScope( dialog, ReferenceUiText.ReferenceImportProject );
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                report.Add( dialog, "reference-import-" + theme + "-" + size, "popup-or-dialog", theme );
                InvokeTextDialogButton( dialog, ControlsText.Cancel, importing );
            }
        }
    }

    // Issue #385 (native dialog, truthful state, localized and keyboard accessible): the key dialog is rendered in every
    // application theme after the API refused a key, so its masked field, its refusal and its storage note can be reviewed.
    internal void CaptureZoteroWebConnection( GuiCaptureReport report )
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( command, dialog ) = OpenZoteroWebConnection( studio );
            EnterZoteroWebKey( dialog, "Wrong000000000000000000A" );
            dialog.UpdateLayout();
            report.Add( dialog, "zotero-web-connection-" + theme, "popup-or-dialog", theme );
            dialog.Close();
            Pump( command );
        }
    }
}
