using Avalonia.Input;
using Avalonia.Threading;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// Issue #575: a check that the packaged application runs on itself after an explicit start argument. Its lines are a fixed contract with
/// scripts/smoke_android.sh and scripts/smoke-ios.cjs, not interface text.
/// </summary>
internal abstract class PackagedCheck( StudioWindow workspace, Action<string> write )
{
    internal const string ReportName = "bookproof-smoke.log";
    internal const string Completed = "BookProof smoke completed.";
    internal const string Failed = "BookProof smoke failed: ";
    /// <summary>The script now has to answer a picker of the system.</summary>
    internal const string Asks = "BookProof smoke asks: ";
    protected const string Chapter = "book.xhtml";
    private const string Passed = "BookProof smoke passed: ";
    private const string Started = "BookProof smoke started: ";

    /// <summary>
    /// #575, run 2718: the iPhone stayed alive without an end, and its report named no reason. This is shorter than WORKFLOW_MS of
    /// scripts/smoke-ios.cjs, so the application names the step and the unfinished work before the script stops it.
    /// </summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds( 200 );
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds( 5 );

    private readonly Lock _gate = new();
    private string _step = "start";
    private bool _ended;

    /// <summary>The time after which the check reports that it did not end.</summary>
    protected virtual TimeSpan Limit => StallLimit;

    protected StudioWindow Workspace => workspace;

    /// <summary>The check that an explicit argument asks for; an ordinary start has none.</summary>
    internal static Func<Task>? For( string[] arguments, StudioWindow workspace )
    {
        var directory = Path.GetTempPath();
        if ( arguments.Contains( PackagedWorkflow.Argument ) )
            return () => ReportAsync( directory, PackagedWorkflow.Files, write => new PackagedWorkflow( workspace, directory, write ) );
        if ( arguments.Contains( PackagedFiles.Argument ) )
            return () => ReportAsync( directory, [], write => new PackagedFiles( workspace, write ) );
        return arguments.Contains( PackagedRestart.Argument ) ? () => ReportAsync( directory, [], write => new PackagedRestart( workspace, write ) ) : null;
    }

    /// <summary>Runs a check and keeps its report in the folder, without the files of an earlier run.</summary>
    private static async Task ReportAsync( string directory, string[] files, Func<Action<string>, PackagedCheck> create )
    {
        var report = Path.Combine( directory, ReportName );
        ClearArtifacts( directory, files );
        var check = create( Report );
        Report( Started + check.GetType().Name );
        await check.RunAsync();
        return;

        void Report( string line )
        {
            Console.WriteLine( line );
            File.AppendAllText( report, line + "\n" );
        }
    }

    internal static void ClearArtifacts( string directory, string[] files )
    {
        foreach ( var name in files.Append( ReportName ) )
        {
            File.Delete( Path.Combine( directory, name ) );
        }
    }

    /// <summary>Runs each step after the one before it. The first failure is reported with its step and reason and ends the run.</summary>
    internal async Task<bool> RunAsync( TimeSpan? limit = null )
    {
        using var ended = new CancellationTokenSource();
        var end = ended.Token;
        var watch = Task.Run( () => ReportStallAsync( limit ?? Limit, end ), CancellationToken.None );
        try
        {
            await CheckAsync();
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
        return Write( Completed, true );
    }

    private bool Fail( Exception error )
    {
        Write( Failed + _step + ": " + error.GetType().Name + ": " + error.Message.ReplaceLineEndings( " " ), true );
        return false;
    }

    /// <summary>Writes a line unless the report has ended before, and returns whether it did.</summary>
    private bool Write( string line, bool last = false )
    {
        lock ( _gate )
        {
            if ( _ended )
                return false;
            _ended = last;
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

    protected abstract Task CheckAsync();

    protected void Step( string name ) => _step = name;

    protected void Ask( string answer ) => Write( Asks + answer );

    protected void Pass( string detail ) => Write( Passed + _step + ": " + detail );

    protected static void Require( bool condition, string reason )
    {
        if ( !condition )
        {
            throw new InvalidOperationException( reason );
        }
    }

    protected static string Text( Book book ) => book.Documents.Single( document => document.Path == Chapter ).Serialize();

    /// <summary>Shows the chapter in Code.</summary>
    protected async Task<TextEditor> ShowChapterAsync()
    {
        workspace.ActivateBookSource( BookSide.Revision, Chapter );
        await workspace.ExecuteAsync( "view-code" );
        return workspace.Views[ BookSide.Revision ].Editors[ Chapter ];
    }

    /// <summary>The start of the text of the first paragraph.</summary>
    protected static int FirstParagraph( TextEditor editor )
    {
        var paragraph = editor.Text.IndexOf( "<p", StringComparison.Ordinal );
        Require( paragraph >= 0, "The chapter has no paragraph." );
        return editor.Text.IndexOf( '>', paragraph ) + 1;
    }

    protected async Task SaveAsync()
    {
        await workspace.ExecuteAsync( "save" );
        await workspace.WhenIdleAsync();
        Require( workspace.Session is { Dirty: false, HasDrafts: false }, "The project was not saved: " + workspace.GlobalStatus.Text );
    }

    /// <summary>Raises the text input event that a keyboard raises.</summary>
    protected async Task TypeAsync( TextEditor editor, int offset, string text )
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
}
