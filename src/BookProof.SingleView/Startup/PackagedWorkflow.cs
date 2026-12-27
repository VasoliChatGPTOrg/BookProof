using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App;

/// <summary>
/// Issue #575, acceptance 1 and 2: the packaged mobile application itself opens the demo, edits it, exports an EPUB, opens the export and
/// opens a scan. Only the explicit <see cref="Argument"/> of an emulator or simulator start reaches it. It works on the bundled samples and on
/// files of its own in the application's temporary folder, and it takes no command, path or text from outside.
/// </summary>
/// <remarks>
/// The lines it writes are a fixed contract with scripts/smoke_android.sh and scripts/smoke-ios.cjs, not interface text. They go to the
/// standard output and to <see cref="PackagedCheck.ReportName"/>, because a simulator does not hand the output of an application to its host.
/// </remarks>
internal sealed class PackagedWorkflow( StudioWindow workspace, string directory, Action<string> write ) : PackagedCheck( workspace, write )
{
    internal const string Argument = "--smoke";
    internal const string ExportName = "bookproof-smoke.epub";
    private const string Typed = "Typed in the packaged application. ";
    private const string UnclosedTag = "unclosed";
    private const string ScanName = "bookproof-smoke.pdf";

    private static readonly TimeSpan RenderLimit = TimeSpan.FromSeconds( 60 );
    private static readonly TimeSpan RenderPoll = TimeSpan.FromMilliseconds( 100 );

    internal static readonly string[] Files = [ ExportName, ScanName ];

    protected override async Task CheckAsync()
    {
        await OpenDemoAsync();
        var chapter = await EditAsync();
        await ReadReasonAsync( chapter );
        var path = await ExportAsync( chapter );
        await ReopenAsync( path, chapter );
        await OpenScanAsync();
    }

    private async Task OpenDemoAsync()
    {
        Step( "demo" );
        await Workspace.StartupTask;
        await Workspace.WhenIdleAsync();
        Require( Workspace.Session.Project is { Before: not null, After.Documents.Count: > 0, PdfContent.IsDefaultOrEmpty: false }, "The demo is incomplete." );
        Pass( $"{Workspace.Session.Project.After!.Documents.Count} documents" );
    }

    /// <summary>Types at the start of the first paragraph and returns the chapter to expect.</summary>
    private async Task<string> EditAsync()
    {
        Step( "edit" );
        var editor = await ShowChapterAsync();
        var before = editor.Text;
        var start = FirstParagraph( editor );
        await TypeAsync( editor, start, Typed );
        var expected = before.Insert( start, Typed );
        Require( editor.Text == expected, "The typed text did not reach the editor." );
        Require( Workspace.Session.HasDrafts, "The typed text did not reach the book." );
        Pass( $"{Typed.Length} characters typed" );
        return expected;
    }

    /// <summary>
    /// Issues #575 and #521: the reason a wrong tag gives is a sentence that names the tag. A trimmed Android build replaced the messages of
    /// .NET by their keys (UseSystemResourceKeys), which lose the name. Only the packaged application proves this: the desktop build of
    /// the single view keeps the messages and passes either way.
    /// </summary>
    private async Task ReadReasonAsync( string chapter )
    {
        Step( "reason" );
        var editor = Workspace.Views[ BookSide.Revision ].Editors[ Chapter ];
        var buffer = Workspace.Session.Open( BookSide.Revision, Chapter );
        var start = chapter.IndexOf( Typed, StringComparison.Ordinal );
        const string tag = "<" + UnclosedTag + ">";
        await TypeAsync( editor, start, tag );
        var reason = buffer.Error ?? "";
        Require( reason.Contains( UnclosedTag, StringComparison.Ordinal ) && !reason.Contains( "Xml_", StringComparison.Ordinal ),
            "The reason does not name the unclosed tag: " + reason );
        editor.Document.Remove( start, editor.Text.Length - chapter.Length );
        await Workspace.WhenIdleAsync();
        Require( editor.Text == chapter && buffer.Error is null, "The chapter is not valid again without the tag: " + buffer.Error );
        Pass( reason.ReplaceLineEndings( " " ) );
    }

    private async Task<string> ExportAsync( string chapter )
    {
        Step( "export" );
        var path = Path.Combine( directory, ExportName );
        await Workspace.ExportRevisionToAsync( path );
        await Workspace.WhenIdleAsync();
        var exported = await Book.LoadAsync( path );
        var revision = Workspace.Session.Project.After!;
        Require( exported.Documents.Count == revision.Documents.Count, "The exported book has other documents." );
        Require( Text( exported ).Contains( Typed, StringComparison.Ordinal ) && !Workspace.Session.HasDrafts, "The exported chapter does not contain the typed text." );
        Require( Text( exported ) == Text( revision ), "The exported chapter differs from the edited one." );
        Require( chapter.Contains( Typed, StringComparison.Ordinal ), "The edited chapter lost the typed text." );
        Pass( $"{new FileInfo( path ).Length} bytes" );
        return path;
    }

    /// <summary>Opens the exported file as the revision. The workspace then holds nothing but the disposable demo, so it counts as saved.</summary>
    private async Task ReopenAsync( string path, string chapter )
    {
        Step( "reopen" );
        var edited = Workspace.Session.Project.After;
        Workspace.Session.MarkSaved();
        await Workspace.OpenBookFromPathAsync( BookSide.Revision, path );
        await Workspace.WhenIdleAsync();
        var reopened = Workspace.Session.Project.After!;
        Require( !ReferenceEquals( reopened, edited ), "The exported book did not open." );
        Require( Text( reopened ).Contains( Typed, StringComparison.Ordinal ), "The reopened chapter does not contain the typed text." );
        var editor = await ShowChapterAsync();
        Require( editor.Text.Contains( Typed, StringComparison.Ordinal ), "The editor does not show the reopened chapter." );
        Pass( $"{reopened.Documents.Count} documents, {chapter.Length} characters edited" );
    }

    private async Task OpenScanAsync()
    {
        Step( "scan" );
        var path = Path.Combine( directory, ScanName );
        await File.WriteAllBytesAsync( path, BundledAssets.Sample( "source.pdf" ) );
        Workspace.Session.MarkSaved();
        await Workspace.OpenPdfFromPathAsync( path );
        await Workspace.ExecuteAsync( "three-way" );
        await Workspace.WhenIdleAsync();
        var scan = Workspace.PdfPages.Scan;
        var started = DateTime.UtcNow;
        while ( ( scan.Raster is null || scan.Rendering ) && scan.RenderError is null && DateTime.UtcNow - started < RenderLimit )
        {
            await Task.Delay( RenderPoll );
        }

        Require( scan.RenderError is null, "The page was not rendered: " + scan.RenderError );
        Require( scan is { Raster: not null, RenderedPage: > 0 } && scan.SourcePath == path, "The opened scan shows no page." );
        // #691, #2725. Exercise the text reader's native imports as well as the renderer's on the packaged host.
        Require( Workspace.PdfPages.TextLayer.Text?.Pages is [ _, _, var last ] && last.Contains( "Numbers matter", StringComparison.Ordinal ),
            "The bundled scan has no readable text on its last page." );
        var ink = Ink( scan.Raster! );
        Require( ink > 0, "The rendered page is blank." );
        Pass( $"page {scan.RenderedPage} of {scan.PageCount}, {scan.Raster!.PixelSize.Width} x {scan.Raster.PixelSize.Height} pixels, {ink} dark" );
    }

    /// <summary>The number of dark pixels, which a page of text has and an empty or white page does not.</summary>
    private static int Ink( Bitmap page )
    {
        const int bytesPerPixel = 4;
        const int dark = 128;
        var stride = page.PixelSize.Width * bytesPerPixel;
        var pixels = new byte[ stride * page.PixelSize.Height ];
        var handle = GCHandle.Alloc( pixels, GCHandleType.Pinned );
        try
        {
            page.CopyPixels( new PixelRect( page.PixelSize ), handle.AddrOfPinnedObject(), pixels.Length, stride );
        }
        finally
        {
            handle.Free();
        }

        return pixels.Chunk( bytesPerPixel ).Count( pixel => pixel[ 0 ] < dark && pixel[ 1 ] < dark && pixel[ 2 ] < dark );
    }
}
