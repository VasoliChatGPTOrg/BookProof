using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// Issue #575, acceptance 1 and 2: the packaged mobile application itself opens the demo, edits it, exports an EPUB, opens the export and
/// opens a scan. Only the explicit <see cref="Argument"/> of an emulator or simulator start reaches it. It works on the bundled samples and on
/// files of its own in the application's temporary folder, and it takes no command, path or text from outside.
/// </summary>
/// <remarks>
/// The lines it writes are a fixed contract with scripts/smoke_android.sh and scripts/smoke-ios.cjs, not interface text. They go to the
/// standard output and to <see cref="ReportName"/>, because a simulator does not hand the output of an application to its host.
/// </remarks>
internal sealed class PackagedWorkflow( StudioWindow workspace, string directory, Action<string> write )
{
    internal const string Argument = "--smoke";
    internal const string ReportName = "bookproof-smoke.log";
    internal const string ExportName = "bookproof-smoke.epub";
    internal const string Completed = "BookProof smoke completed.";
    internal const string Failed = "BookProof smoke failed: ";
    internal const string Started = "BookProof smoke started: ";
    private const string Passed = "BookProof smoke passed: ";
    private const string Chapter = "book.xhtml";
    private const string Typed = "Typed in the packaged application. ";
    private const string UnclosedTag = "unclosed";
    private const string ScanName = "bookproof-smoke.pdf";

    private static readonly TimeSpan RenderLimit = TimeSpan.FromSeconds( 60 );
    private static readonly TimeSpan RenderPoll = TimeSpan.FromMilliseconds( 100 );

    /// <summary>
    /// #575, run 2718: the iPhone stayed alive without an end, and its report named no reason. This is shorter than WORKFLOW_MS of
    /// scripts/smoke-ios.cjs, so the application names the step and the unfinished work before the script stops it.
    /// </summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds( 200 );
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds( 5 );

    private readonly Lock _gate = new();
    private string _step = "demo";
    private bool _ended;

    internal static void ClearArtifacts()
    {
        foreach ( var name in new[] { ReportName, ExportName, ScanName } )
        {
            File.Delete( Path.Combine( Path.GetTempPath(), name ) );
        }
    }

    /// <summary>Runs the workflow in the workspace a head has just shown and keeps its report beside the exported book.</summary>
    internal static async Task RunAsync( StudioWindow workspace )
    {
        var directory = Path.GetTempPath();
        var report = Path.Combine( directory, ReportName );
        ClearArtifacts();
        Report( Started + workspace.GetType().Name );

        await new PackagedWorkflow( workspace, directory, Report ).RunAsync();
        return;

        void Report( string line )
        {
            Console.WriteLine( line );
            File.AppendAllText( report, line + "\n" );
        }
    }

    /// <summary>Runs each step after the one before it. The first failure is reported with its step and reason and ends the run.</summary>
    internal async Task<bool> RunAsync( TimeSpan? limit = null )
    {
        using var ended = new CancellationTokenSource();
        var watch = Task.Run( () => ReportStallAsync( limit ?? StallLimit, ended.Token ) );
        try
        {
            await OpenDemoAsync();
            var chapter = await EditAsync();
            await ReadReasonAsync( chapter );
            var path = await ExportAsync( chapter );
            await ReopenAsync( path, chapter );
            await OpenScanAsync();
        }
        catch ( Exception error )
        {
            return Fail( error );
        }
        finally
        {
            await ended.CancelAsync();
        }

        await watch;
        return End( Completed );
    }

    private bool Fail( Exception error )
    {
        End( Failed + _step + ": " + error.GetType().Name + ": " + error.Message.ReplaceLineEndings( " " ) );
        return false;
    }

    /// <summary>Writes the last line of the report. False when the report has ended before.</summary>
    private bool End( string line )
    {
        lock ( _gate )
        {
            if ( _ended )
                return false;
            _ended = true;
            write( line );
            return true;
        }
    }

    /// <summary>Ends the report of a run that takes too long. It runs outside the interface thread, which may be what does not answer.</summary>
    private async Task ReportStallAsync( TimeSpan limit, CancellationToken ended )
    {
        await Task.Delay( limit, ended ).ConfigureAwait( ConfigureAwaitOptions.SuppressThrowing );
        if ( ended.IsCancellationRequested )
            return;
        var pending = Dispatcher.UIThread.InvokeAsync( () => string.Join( ", ", workspace.PendingWork ) ).GetTask();
        await Task.WhenAny( pending, Task.Delay( AnswerLimit, ended ) );
        if ( !ended.IsCancellationRequested )
        {
            Fail( new TimeoutException( $"no end after {limit.TotalSeconds:0.#} seconds, " +
                ( pending.IsCompletedSuccessfully ? $"pending work: [{pending.Result}]" : "the interface thread does not answer" ) ) );
        }
    }

    private async Task OpenDemoAsync()
    {
        await workspace.StartupTask;
        await workspace.WhenIdleAsync();
        Require( workspace.Session.Project is { Before: not null, After.Documents.Count: > 0, PdfContent.IsDefaultOrEmpty: false }, "The demo is incomplete." );
        Pass( $"{workspace.Session.Project.After!.Documents.Count} documents" );
    }

    /// <summary>Types at the start of the first paragraph and returns the chapter to expect.</summary>
    private async Task<string> EditAsync()
    {
        _step = "edit";
        workspace.ActivateBookSource( BookSide.Revision, Chapter );
        await workspace.ExecuteAsync( "view-code" );
        var editor = workspace.Views[ BookSide.Revision ].Editors[ Chapter ];
        var before = editor.Text;
        var paragraph = before.IndexOf( "<p", StringComparison.Ordinal );
        var start = paragraph < 0 ? - 1 : before.IndexOf( '>', paragraph ) + 1;
        Require( start > 0, "The chapter has no paragraph." );
        await TypeAsync( editor, start, Typed );
        var expected = before.Insert( start, Typed );
        Require( editor.Text == expected, "The typed text did not reach the editor." );
        Require( workspace.Session.HasDrafts, "The typed text did not reach the book." );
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
        _step = "reason";
        var editor = workspace.Views[ BookSide.Revision ].Editors[ Chapter ];
        var buffer = workspace.Session.Open( BookSide.Revision, Chapter );
        var start = chapter.IndexOf( Typed, StringComparison.Ordinal );
        const string tag = "<" + UnclosedTag + ">";
        await TypeAsync( editor, start, tag );
        var reason = buffer.Error ?? "";
        Require( reason.Contains( UnclosedTag, StringComparison.Ordinal ) && !reason.Contains( "Xml_", StringComparison.Ordinal ),
            "The reason does not name the unclosed tag: " + reason );
        editor.Document.Remove( start, editor.Text.Length - chapter.Length );
        await workspace.WhenIdleAsync();
        Require( editor.Text == chapter && buffer.Error is null, "The chapter is not valid again without the tag: " + buffer.Error );
        Pass( reason.ReplaceLineEndings( " " ) );
    }

    /// <summary>Raises the text input event that a keyboard raises.</summary>
    private async Task TypeAsync( TextEditor editor, int offset, string text )
    {
        editor.CaretOffset = offset;
        editor.TextArea.Focus();
        editor.TextArea.RaiseEvent( new TextInputEventArgs
        {
            RoutedEvent = InputElement.TextInputEvent,
            Source = editor.TextArea,
            Text = text
        } );
        await workspace.WhenIdleAsync();
    }

    private async Task<string> ExportAsync( string chapter )
    {
        _step = "export";
        var path = Path.Combine( directory, ExportName );
        await workspace.ExportRevisionToAsync( path );
        await workspace.WhenIdleAsync();
        var exported = await Book.LoadAsync( path );
        var revision = workspace.Session.Project.After!;
        Require( exported.Documents.Count == revision.Documents.Count, "The exported book has other documents." );
        Require( Text( exported ).Contains( Typed, StringComparison.Ordinal ) && !workspace.Session.HasDrafts, "The exported chapter does not contain the typed text." );
        Require( Text( exported ) == Text( revision ), "The exported chapter differs from the edited one." );
        Require( chapter.Contains( Typed, StringComparison.Ordinal ), "The edited chapter lost the typed text." );
        Pass( $"{new FileInfo( path ).Length} bytes" );
        return path;
    }

    /// <summary>Opens the exported file as the revision. The workspace then holds nothing but the disposable demo, so it counts as saved.</summary>
    private async Task ReopenAsync( string path, string chapter )
    {
        _step = "reopen";
        var edited = workspace.Session.Project.After;
        workspace.Session.MarkSaved();
        await workspace.OpenBookFromPathAsync( BookSide.Revision, path );
        await workspace.WhenIdleAsync();
        var reopened = workspace.Session.Project.After!;
        Require( !ReferenceEquals( reopened, edited ), "The exported book did not open." );
        Require( Text( reopened ).Contains( Typed, StringComparison.Ordinal ), "The reopened chapter does not contain the typed text." );
        workspace.ActivateBookSource( BookSide.Revision, Chapter );
        await workspace.ExecuteAsync( "view-code" );
        Require( workspace.Views[ BookSide.Revision ].Editors[ Chapter ].Text.Contains( Typed, StringComparison.Ordinal ), "The editor does not show the reopened chapter." );
        Pass( $"{reopened.Documents.Count} documents, {chapter.Length} characters edited" );
    }

    private async Task OpenScanAsync()
    {
        _step = "scan";
        var path = Path.Combine( directory, ScanName );
        await File.WriteAllBytesAsync( path, BundledAssets.Sample( "source.pdf" ) );
        workspace.Session.MarkSaved();
        await workspace.OpenPdfFromPathAsync( path );
        await workspace.ExecuteAsync( "three-way" );
        await workspace.WhenIdleAsync();
        var scan = workspace.PdfPages.Scan;
        var started = DateTime.UtcNow;
        while ( ( scan.Raster is null || scan.Rendering ) && scan.RenderError is null && DateTime.UtcNow - started < RenderLimit )
        {
            await Task.Delay( RenderPoll );
        }

        Require( scan.RenderError is null, "The page was not rendered: " + scan.RenderError );
        Require( scan is { Raster: not null, RenderedPage: > 0 } && scan.SourcePath == path, "The opened scan shows no page." );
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

    private static string Text( Book book ) => book.Documents.Single( document => document.Path == Chapter ).Serialize();

    private void Pass( string detail )
    {
        lock ( _gate )
        {
            if ( !_ended )
            {
                write( Passed + _step + ": " + detail );
            }
        }
    }

    private static void Require( bool condition, string reason )
    {
        if ( !condition )
        {
            throw new InvalidOperationException( reason );
        }
    }
}
