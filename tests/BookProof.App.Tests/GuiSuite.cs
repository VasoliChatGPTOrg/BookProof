using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite : IDisposable
{
    private readonly GuiCase _case = new();

    private protected static string RepositoryRoot { get; } = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );

    private protected string TempDirectory => _case.DirectoryPath;

    private protected T Track<T>( T window ) where T : Window => _case.Track( window );

    public void Dispose()
    {
        _case.Dispose();
        GC.SuppressFinalize( this );
    }

    private ReviewProject FixtureProject => field ??= new()
    {
        Before = Sample( "original.html" ),
        After = Sample( "revision.epub" )
    };

    private protected StudioWindow FixtureWindow
    {
        get
        {
            if ( field is not null )
                return field;
            var studio = Track( ( StudioWindow ) App.CreateMainWindow( [], Scripted ) );
            studio.Show();
            Pump( studio.LoadBookAsync( BookSide.Original, FixtureProject.Before! ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, FixtureProject.After! ) );
            return field = studio;
        }
    }

    /// <summary>Tracks the window that shows a dialog view a module owns, so the check closes it when it ends.</summary>
    private protected DialogViewWindow TrackView( DialogView view ) => Track( new DialogViewWindow( view ) );

    private protected static Book Sample( string name ) => Task.Run( () => Book.LoadAsync( Path.Combine( RepositoryRoot, "samples", name ) ) ).GetAwaiter().GetResult();

    private protected static byte[] SampleBytes( string name ) => File.ReadAllBytes( Path.Combine( RepositoryRoot, "samples", name ) );

    /// <summary>Registers the scripted services with this test's directory.</summary>
    private protected void Scripted( IServiceCollection services ) => ScriptedServices.Register( services, TempDirectory );

    private protected StudioRuntime ScriptedRuntime( ReviewAnalysis? analysis = null, string? configurationDirectory = null ) => StudioRuntime.Create( analysis, configurationDirectory, Scripted );

    // #647: change the edition before creating any controls. Each scenario still starts in a live editing session.
    private protected StudioWindow OpenComposedStudio( Action<IServiceCollection> configure )
    {
        var runtime = StudioRuntime.Create( configure: services =>
        {
            Scripted( services );
            configure( services );
        } );
        var studio = Track( new StudioWindow( runtime, "edit" ) );
        studio.Show();
        Pump( studio.LoadDemoLiveAsync() );
        return studio;
    }

    private protected StudioWindow OpenStudio( string screen = "compare" )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime(), screen ) );
        studio.Show();
        return studio;
    }

    private protected static void ChangeProfile( StudioWindow studio, Func<ValidationProfile, ValidationProfile> change ) => studio.Session.ChangeValidationProfile( change( studio.Session.Project.Profile ) );

    private protected static IReadOnlySet<string> Without( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Where( item => item != name ) );

    private protected static IReadOnlySet<string> With( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Append( name ) );

    // Shared by the link, image and language editing tests, which each change the profile while their dialog is open: one
    // owner for allowing one more attribute, required by the duplicate-code gate (tools/BookProof.CodeMetrics).
    private protected static void AllowAttribute( StudioWindow studio, string attribute ) => ChangeProfile( studio, profile => profile with
    {
        AllowedAttributes = With( profile.AllowedAttributes, attribute )
    } );

    /// <summary>
    /// Runs each command and waits until the window is idle (TD-87, #640): the command returned and every operation the status
    /// bar reports has ended. A check of an intermediate state starts the command with <c>ExecuteAsync</c> instead.
    /// An identifier without a handler fails at once: "Content commands follow both books, PDF focus and the return to
    /// editing" ran the unregistered "edit" as a silent no-op instead of returning to editing.
    /// </summary>
    private protected static void Execute( StudioWindow studio, params string[] commands )
    {
        foreach ( var command in commands )
        {
            Assert.True( studio.HandlesCommand( command ), $"No handler is registered for the command {command}" );
            using var assertions = new AssertionWatch();
            Pump( studio.ExecuteAsync( command ) );
            Pump( studio.WhenIdleAsync() );
            assertions.ThrowFailed();
        }
    }

    /// <summary>Drafts a paragraph at the end of the Revision's book.xhtml in the source editor; returns the buffer, its draft and the committed book's bytes.</summary>
    private protected static ( SourceBuffer Buffer, string Draft, Dictionary<string, byte[]> Baseline ) DraftParagraph( StudioWindow studio, string text )
    {
        Execute( studio, "view-code" );
        var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
        var draft = buffer.Draft.Replace( "</body>", $"<p>{text}</p></body>", StringComparison.Ordinal );
        studio.Session.UpdateDraft( buffer, draft );
        return ( buffer, draft, Snapshot( studio.Session.Project.After! ) );
    }

    /// <summary>Replaces a text in the draft of a Revision resource, as typing in its source would; returns the buffer.</summary>
    private protected static SourceBuffer RewriteDraft( StudioWindow studio, string path, string from, string to )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( from, to, StringComparison.Ordinal ) );
        return buffer;
    }

    /// <summary>Closes a read-only dialog and its session after checking that the draft and the committed book are what they were.</summary>
    private protected static void CloseKeepingDraft( StudioWindow studio, Window dialog, SourceBuffer buffer, string draft, Dictionary<string, byte[]> baseline, string message )
    {
        dialog.Close();
        Assert.True( buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), message );
        studio.CloseTestSession();
    }

    private protected static T Find<T>( Control owner, string name ) where T : Control => owner.FindControl<T>( name ) ?? throw new CheckFailedException( "Missing control " + name );

    /// <summary>A docked pane of the workspace, whose controls have names that start with <paramref name="name"/> (#599, #467).</summary>
    private protected static PaneControls Pane( StudioWindow studio, string name ) => new( studio.FindControl<Control>, name, studio.WhenIdleAsync );

    private protected static Dictionary<string, byte[]> Snapshot( Book book ) => book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );

    private protected static bool Preserved( Book book, Dictionary<string, byte[]> snapshot ) => snapshot.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) );

    /// <summary>
    /// Loads a book on one side and returns it with its bytes from before the check, which the check later proves preserved.
    /// A step shared by checks of many requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected static ( Book Book, Dictionary<string, byte[]> Bytes ) LoadSnapshot( StudioWindow studio, BookSide side, Book book )
    {
        var bytes = Snapshot( book );
        Pump( studio.LoadBookAsync( side, book ) );
        return ( book, bytes );
    }

    /// <summary>
    /// Loads the sample Original and Revision; the Original and its bytes from before the check are returned. A step shared by
    /// checks of several requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private protected static ( Book Original, Dictionary<string, byte[]> OriginalBytes ) LoadSamples( StudioWindow studio )
    {
        var loaded = LoadSnapshot( studio, BookSide.Original, Sample( "original.html" ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        return loaded;
    }

    /// <summary>Parts of a project whose bytes a check requires to be unchanged.</summary>
    [ Flags ]
    private protected enum ProjectPart
    {
        Original = 1,
        Revision = 2,
        Pdf = 4
    }

    private protected static void KeyStroke( TopLevel owner, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? text )
    {
        owner.KeyPress( key, modifiers, physical, text );
        owner.KeyRelease( key, modifiers, physical, text );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Sends a key to one control without moving the keyboard focus to it.</summary>
    private protected static void SendKey( Control target, Key key, KeyModifiers modifiers = KeyModifiers.None )
    {
        target.RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers
        } );
    }

    private protected StudioWindow StartupDemo()
    {
        var studio = ( StudioWindow ) Track( App.CreateMainWindow( [ "--demo" ], Scripted ) );
        studio.Show();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.StartupTask );
        return studio;
    }

    private protected static IEnumerable<TreeViewItem> TreeNodes( ItemsControl parent )
    {
        foreach ( var node in parent.Items.OfType<TreeViewItem>() )
        {
            yield return node;
            foreach ( var child in TreeNodes( node ) )
            {
                yield return child;
            }
        }
    }

    /// <summary>
    /// The demo in manual three-way comparison after <paramref name="commands"/>, with the Revision book source active in
    /// <paramref name="view"/>, with that source's buffer and Code editor.
    /// </summary>
    private protected ( StudioWindow Studio, SourceBuffer Buffer, TextEditor Code ) StartupThreeWayRevision( string view, params string[] commands )
    {
        var studio = StartupDemo();
        Execute( studio, [ "three-way", "sync-manual", .. commands ] );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, view );
        return ( studio, studio.Session.Open( BookSide.Revision, "book.xhtml" ), studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Drafts <paramref name="replacement"/> over the demo Revision's OCR error and returns the new draft.</summary>
    private protected static string ReplaceDemoError( StudioWindow studio, SourceBuffer buffer, string replacement )
    {
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", replacement ) );
        return buffer.Draft;
    }

    /// <summary>Shows the Revision book source in Code and drafts <paramref name="replacement"/> over its OCR error.</summary>
    private protected static ( SourceBuffer Buffer, TextEditor Code, string Draft ) DraftRevisionCode( StudioWindow studio, string replacement )
    {
        Execute( studio, "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = ReplaceDemoError( studio, buffer, replacement );
        return ( buffer, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ], draft );
    }

    /// <summary>Rewrites the book's package document with <paramref name="edit"/>, which receives the package and its namespace.</summary>
    private protected static void EditPackage( Book book, Action<XDocument, XNamespace> edit )
    {
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        edit( package, package.Root!.Name.Namespace );
        book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
    }

    /// <summary>Appends a package element with <paramref name="attributes"/> to the package's only <paramref name="parent"/>.</summary>
    private static void AppendPackageElement( Book book, string parent, string name, params ( string Name, string Value )[] attributes ) =>
        EditPackage( book,
            ( package, ns ) => package.Descendants( ns + parent ).Single().Add(
                new XElement( ns + name, attributes.Select( attribute => new XAttribute( attribute.Name, attribute.Value ) ) ) ) );

    /// <summary>Adds a resource with the text <paramref name="content"/> to the book and its manifest.</summary>
    private protected static void AddManifestResource( Book book, string id, string href, string mediaType, string content )
    {
        AppendPackageElement( book, "manifest", "item", ( "id", id ), ( "href", href ), ( "media-type", mediaType ) );
        book.Resources[ href ] = [ .. Encoding.UTF8.GetBytes( content ) ];
    }

    /// <summary>Adds an XHTML document with <paramref name="source"/> to the book's manifest and the end of its spine.</summary>
    private protected static void AddSpineDocument( Book book, string id, string href, string source )
    {
        AddManifestResource( book, id, href, "application/xhtml+xml", source );
        AppendPackageElement( book, "spine", "itemref", ( "idref", id ) );
    }

    /// <summary>Replaces the navigation document of the sample and reloads the book from its exported bytes.</summary>
    private protected static async Task<Book> WithNavigationAsync( Book book, string navigation )
    {
        book.Resources[ "nav.xhtml" ] = [ .. Encoding.UTF8.GetBytes( navigation ) ];
        return await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() );
    }

    private protected Book NavigationBook() => Task.Run( async () =>
    {
        var book = await Book.LoadAsync( Path.Combine( RepositoryRoot, "samples/revision.epub" ) );
        var paragraphs = string.Join( "\n", Enumerable.Range( 0, 45 ).Select( i => $"<p>Paragraph {i}: Enough text to place the target beyond the initial viewport.</p>" ) );
        AddSpineDocument( book, "second", "second.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body>\n<h1 id='start'>Shared title</h1>\n" + paragraphs + "\n<h2 id='target-heading'>Shared title</h2>\n<p id='target-paragraph'>Target <span id='inline-anchor'>inline anchor</span>.</p></body></html>" );
        return await WithNavigationAsync( book, "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contents</title></head><body><h1 id='toc-heading'>Contents</h1><nav id='contents'><ol><li><a href='second.xhtml#target-heading'>Second chapter</a></li></ol></nav></body></html>" );
    } ).GetAwaiter().GetResult();

    private protected static ( ScrollViewer Scroll, double Origin, bool Outer ) SourceViewport( TextEditor editor )
    {
        var outer = editor.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault( viewer => viewer.Content is StackPanel { Classes: var classes } && classes.Contains( "studio-resource-stack" ) );
        if ( outer?.Content is Control content )
        {
            return ( outer, editor.TranslatePoint( default, content )?.Y ?? 0, true );
        }

        var inner = editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().First( viewer => viewer.GetVisualAncestors().Contains( editor ) );
        return ( inner, 0, false );
    }

    private protected static void ScrollSource( TextEditor editor, double y )
    {
        var ( scroll, origin, _ ) = SourceViewport( editor );
        scroll.Offset = new( scroll.Offset.X, origin + y );
    }

    private protected static byte[] PdfPng( int width )
    {
        using var bitmap = new SKBitmap( width, 40 );
        using var canvas = new SKCanvas( bitmap );
        canvas.Clear( SKColors.White );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, 100 );
        return encoded.ToArray();
    }

    private protected static void RunFind( StudioWindow studio, string query, int scope )
    {
        Execute( studio, "find" );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = scope;
        Find<TextBox>( studio, "StudioFind" ).Text = query;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "find-run" );
    }

    /// <summary>How long a test waits for a UI task or state before it fails instead of hanging.</summary>
    private protected static readonly TimeSpan UiWaitTimeout = TimeSpan.FromSeconds( 20 );

    private protected static void Pump( Task task ) => Pump( () => task );

    private protected static void Pump( Func<Task> currentTask )
    {
        var watch = Stopwatch.StartNew();
        while ( watch.Elapsed < UiWaitTimeout )
        {
            Dispatcher.UIThread.RunJobs();
            var task = currentTask();
            if ( task.IsCompleted )
            {
                task.GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();
                if ( ReferenceEquals( task, currentTask() ) )
                    return;
            }
            Thread.Sleep( 1 );
        }
        throw new TimeoutException( "UI task did not complete" );
    }

    /// <summary>
    /// After an input that ran a command: waits for that command, rethrowing its failure, and then until the interface is
    /// idle, so a check does not have to know which background work the command starts (TD-87, #640). Each check states
    /// its own provenance.
    /// </summary>
    private protected static void PumpCommand( StudioWindow studio )
    {
        Pump( studio.CommandTask );
        Pump( studio.WhenIdleAsync() );
    }

    /// <summary>
    /// Waits until the window is idle and has finished what features do by themselves a while after an edit or a move:
    /// the position status, typing completion, live proofing, the draft review and the style pass (TD-87, #640). A
    /// follow-up that failed fails the wait. Each check states its own provenance.
    /// </summary>
    private protected static void Settle( StudioWindow studio )
    {
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenSettledAsync() );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Runs the jobs and the timers that are due, as the message loop of a window does. The dispatcher looks at its timers only after a job, so without one a timer waited for unrelated work: the drag
    /// that scrolls Design (#478) went on when the recovery copy was written, ten seconds after the book was opened, and exceeded the limit on a busy machine (#414).
    /// </summary>
    private protected static void RunDueWork()
    {
        Dispatcher.UIThread.Post( static () =>
        {
        } );
        Dispatcher.UIThread.RunJobs();
    }

    private protected static void WaitForUi( Func<bool> ready, Func<string>? describeState = null )
    {
        var watch = Stopwatch.StartNew();
        while ( !ready() && watch.Elapsed < UiWaitTimeout )
        {
            RunDueWork();
            Thread.Sleep( 1 );
        }
        if ( ready() )
            return;
        var state = describeState is null ? "" : " " + describeState();
        throw new CheckFailedException( "The expected UI state did not arrive." + state );
    }
}
