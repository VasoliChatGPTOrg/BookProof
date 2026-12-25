using Avalonia.Input;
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

    private string _step = "start";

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
        foreach ( var name in files.Append( ReportName ) )
        {
            File.Delete( Path.Combine( directory, name ) );
        }

        await create( Report ).RunAsync();
        return;

        void Report( string line )
        {
            Console.WriteLine( line );
            File.AppendAllText( report, line + "\n" );
        }
    }

    /// <summary>Runs each step after the one before it. The first failure is reported with its step and reason and ends the run.</summary>
    internal async Task<bool> RunAsync()
    {
        try
        {
            await CheckAsync();
        }
        catch ( Exception error )
        {
            write( Failed + _step + ": " + error.GetType().Name + ": " + error.Message.ReplaceLineEndings( " " ) );
            return false;
        }

        write( Completed );
        return true;
    }

    protected abstract Task CheckAsync();

    protected void Step( string name ) => _step = name;

    protected void Ask( string answer ) => write( Asks + answer );

    protected void Pass( string detail ) => write( Passed + _step + ": " + detail );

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
