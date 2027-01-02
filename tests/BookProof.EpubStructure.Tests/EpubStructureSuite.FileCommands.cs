using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubStructure.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

public sealed partial class EpubStructureSuite
{
    [ Fact( DisplayName = "Metadata reports read and apply refusals and refreshes once before reporting a committed edit" ) ]
    public Task ReportsMetadataFormOutcomes() => WithRevision( async ( view, session ) =>
    {
        var host = new FileHost( session, view );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        host.Editor.RegisterPackage( router );
        var book = session.Project.After!;
        var path = book.PackagePath!;
        var original = book.Resources[ path ];
        var version = session.ChangeVersion;
        var refusal = $"{EpubStructureText.Metadata}: {EpubStructureText.MetadataCouldNotBeChanged}";

        await Edit( _ => null );
        Assert.Empty( host.Shown() );
        await Edit( form => form );
        Assert.Equal( [ EpubStructureText.MetadataUnchanged ], host.Shown() );
        await Edit( form => form with
        {
            Title = " "
        } );
        Assert.Equal( [ refusal ], host.Shown() );
        Assert.Equal( version, session.ChangeVersion );
        Assert.False( session.CanUndo );

        await Edit( form => form with
        {
            Title = "New title"
        } );
        Assert.Equal( [ "refresh", EpubStructureText.MetadataChanged ], host.Shown() );
        Assert.Equal( "New title", PackageMetadata.Read( session.Project.After! ).Title );
        Assert.Equal( 1, session.HistoryCount );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( original.ToArray(), session.Project.After!.Resources[ path ].ToArray() );

        session.Project.After!.Resources[ path ] = [ .. "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'/>"u8 ];
        await Edit( _ => throw new InvalidOperationException( "An unreadable package must not open the dialog." ) );
        Assert.Equal( [ refusal ], host.Shown() );
        Assert.False( session.CanUndo );
        return;

        async Task Edit( Func<MetadataForm, MetadataForm?> answer )
        {
            host.Metadata = answer;
            Assert.Null( await router.ExecuteAsync( "metadata" ) );
        }
    } );

    // #39 (fe7d0cf76) and #581. Each file command names its result. Only an added document opens, a refusal is reported with the
    // book unchanged, and Cancel shows nothing.
    [ Fact( DisplayName = "File commands name the changed file, open an added document and report a refusal" ) ]
    public Task ReportsFileCommands() => WithRevision( async ( view, session ) =>
    {
        FileHost host = new( session, view );
        var editor = host.Editor;
        await Change( EpubFileAction.Add, Extra, $"open {Extra}", "refresh", ControlsText.Format( EpubStructureText.DocumentAdded, Extra ) );
        host.Selected = Extra;
        await Change( EpubFileAction.MoveUp, null, "refresh", ControlsText.Format( EpubStructureText.DocumentMoved, Extra ) );
        const string renamed = "middle.xhtml";
        await Change( EpubFileAction.Rename, renamed, "refresh", ControlsText.Format( EpubStructureText.FileRenamed, Extra, renamed ) );
        host.Selected = renamed;
        await Change( EpubFileAction.Remove, null, "refresh", ControlsText.Format( EpubStructureText.FileRemoved, renamed ) );
        var revision = session.Project.After;
        await Change( EpubFileAction.Add, null );
        host.Selected = First;
        await Change( EpubFileAction.Rename, Last, $"{host.BookTitle}: {EpubStructureText.FileOperationFailed}" );
        Assert.Same( revision, session.Project.After );
        return;

        async Task Change( EpubFileAction action, string? name, params string[] shown )
        {
            host.Name = _ => name;
            await editor.ChangeFileAsync( action, () => host.Selected );
            Assert.Equal( shown, host.Shown() );
        }
    } );

    // #734. A second Add must propose an unused name even on a case-insensitive filesystem.
    [ Fact( DisplayName = "Chapter names avoid existing files and cancellation leaves the package untouched" ) ]
    public Task SuggestFreeChapterName() => WithRevision( async ( view, session ) =>
    {
        session.SetBook( BookSide.Revision, await ChapterBook( ( "NEW-DOCUMENT.xhtml", "<p>A</p>" ), ( "new-document-2.xhtml", "<p>B</p>" ) ) );
        var book = session.Project.After;
        string? suggestion = null;
        FileHost host = new( session, view )
        {
            Name = request =>
            {
                suggestion = request.Name;
                return null;
            }
        };
        await host.Editor.ChangeFileAsync( EpubFileAction.Add, () => null );
        Assert.Equal( "new-document-3.xhtml", suggestion );
        Assert.Same( book, session.Project.After );
        Assert.False( session.CanUndo );
    } );

    // #755. Both paths can move earlier, and a replacement can have identical paths. Approval belongs to the previewed target.
    [ Theory( DisplayName = "A late spine move approval cannot reorder another selection or a replacement revision" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public Task RejectsStaleSpineMove( bool replaceRevision ) => WithRevision( async ( view, session ) =>
    {
        session.SetBook( BookSide.Revision, await Chapters() );
        TaskCompletionSource<bool> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        FileHost host = new( session, view )
        {
            Selected = Last,
            SpineAnswer = answer.Task
        };
        var pending = host.Editor.ChangeFileAsync( EpubFileAction.MoveUp, () => host.Selected );
        await Task.WhenAny( host.ReviewOpened.Task, pending );
        Assert.False( pending.IsCompleted );
        if ( replaceRevision )
        {
            session.SetBook( BookSide.Revision, await Chapters() );
        }
        else
        {
            host.Selected = Extra;
        }
        var version = session.ChangeVersion;
        answer.SetResult( true );
        await pending;
        Assert.Equal( version, session.ChangeVersion );
        Assert.False( session.CanUndo );
        Assert.Equal( [ First, Extra, Last ], session.Project.After!.Documents.Select( document => document.Path ) );
        return;

        static Task<Book> Chapters() => ChapterBook( ( First, "<p>A</p>" ), ( Extra, "<p>B</p>" ), ( Last, "<p>C</p>" ) );
    } );

    // #471 and #581. The proposed name is free, the new document opens, and the split is one Undo step. A caret or a source that
    // changed while the name was being chosen leaves the document whole.
    [ Fact( DisplayName = "A section break proposes a free name and is refused once its target changed" ) ]
    public Task BreaksSections() => WithChapters( "<p>A</p><p>B</p>",
        "<p>C</p>",
        async ( host, session ) =>
    {
        var editor = host.Editor;
        var caret = host.Buffer.Draft.IndexOf( "</p>", StringComparison.Ordinal );
        host.Select( caret, caret );
        List<string> proposed = [];
        host.Name = request =>
        {
            proposed.Add( request.Name );
            return request.Name;
        };
        host.Stays = false;
        await editor.InsertSectionBreakAsync();
        Assert.Equal( [ EpubStructureText.SectionBreakTargetChanged ], host.Shown() );
        Assert.False( session.CanUndo );

        host.Stays = true;
        await editor.InsertSectionBreakAsync();
        Assert.Equal( [ "open first-2.xhtml", "refresh", ControlsText.Format( EpubStructureText.SectionBreakInserted, First, "first-2.xhtml" ) ], host.Shown() );
        Assert.True( session.Project.After!.Documents.Select( document => document.Path ).SequenceEqual( [ First, "first-2.xhtml", Last ] ) );
        Assert.Equal( 1, session.HistoryCount );

        host.Name = request =>
        {
            proposed.Add( request.Name );
            return null;
        };
        await editor.InsertSectionBreakAsync();
        Assert.Equal( [ "first-2.xhtml", "first-2.xhtml", "first-3.xhtml" ], proposed );
        Assert.Empty( host.Shown() );
    } );

    // #463 ("Reorder/split/merge ... through existing or individually tracked atomic operations; update nav and links safely"). A merge names both
    // documents, and a move of the selected blocks opens the other document at them. Each one is a single Undo step.
    [ Fact( DisplayName = "A merge and a move of selected blocks report their documents, and a refused one changes nothing" ) ]
    public Task ReportsMovedContent() => WithChapters( "<p>One</p>\n<p>Two</p>",
        "<p>Three</p>",
        async ( host, session ) =>
    {
        var editor = host.Editor;
        host.Select( "Two" );
        await editor.MoveSelectedBlocksAsync( 1 );
        Assert.Equal( [ $"open {Last}", "refresh", $"open {Last} at <p>Two", ControlsText.Format( EpubStructureText.BlocksMoved, Last ) ], host.Shown() );
        await editor.MoveSelectedBlocksAsync( - 1 );
        Assert.Equal( [ $"{host.BookTitle}: {EpubStructureText.FileOperationFailed}" ], host.Shown() );
        await editor.ChangeFileAsync( EpubFileAction.MergeNext, () => First );
        Assert.Equal( [ "refresh", ControlsText.Format( EpubStructureText.DocumentsMerged, Last, First ) ], host.Shown() );
        Assert.True( session.Project.After!.Documents is [ { Path: First } ] && session.HistoryCount == 2 );
        await editor.ChangeFileAsync( EpubFileAction.MergeNext, () => First );
        Assert.Equal( [ $"{host.BookTitle}: {EpubStructureText.FileOperationFailed}" ], host.Shown() );
        Assert.Equal( 2, session.HistoryCount );
    } );

    private static Task WithChapters( string first, string last, Func<FileHost, EditingSession, Task> verify ) => WithRevision( async ( view, session ) =>
    {
        session.SetBook( BookSide.Revision, await ChapterBook( ( First, first ), ( Last, last ) ) );
        await verify( new( session, view ), session );
    } );

    // #581. Answers the name dialog, and the log keeps what the commands showed in the order in which they did it.
    private sealed class FileHost( EditingSession session, EpubStructureSession files ) : SelectedContent( session, First, TestContext.Current.CancellationToken ),
        IEpubStructureHost<object>, IEpubStructureDialogs<object>
    {
        public EpubStructureEditor<object> Editor => new( this, new( () => Session, key => key ) );

        public EpubStructureSession Files => files;

        public object Owner => this;

        public IEpubStructureDialogs<object> Dialogs => this;

        public bool Closed => false;

        public string? Status
        {
            get;
            set
            {
                field = value;
                Log.Add( value! );
            }
        }

        public string BookTitle => "book";

        public string? Selected { get; set; }

        public Task<bool> SpineAnswer { get; init; } = Task.FromResult( true );

        public TaskCompletionSource ReviewOpened { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        public Task<bool> ReviewSpineMoveAsync( object owner, SpineMoveReview review )
        {
            ReviewOpened.TrySetResult();
            return SpineAnswer;
        }

        /// <summary>Answers the name dialog; no name cancels it.</summary>
        public Func<FileNameRequest, string?> Name { get; set; } = _ => throw new InvalidOperationException();

        public Func<MetadataForm, MetadataForm?> Metadata { get; set; } = _ => throw new InvalidOperationException();

        /// <summary>The file that replaces the inspected resource; none cancels the picker.</summary>
        public Func<string?> Pick { get; set; } = () => throw new InvalidOperationException();

        public Func<byte[]> Read { get; set; } = () => throw new InvalidOperationException();

        public string[] Shown() => TakeShown( Log );

        public void SelectDocument( string path, bool focus = false ) => Log.Add( "open " + path );

        public Task<FileNameChoice?> FileNameAsync( object owner, FileNameRequest request ) =>
            Task.FromResult( Name( request ) is { } name ? new FileNameChoice( name, request.DocumentTitle ) : null );

        public Task<MetadataForm?> MetadataAsync( object owner, MetadataForm current, MetadataValue first ) => Task.FromResult( Metadata( current ) );

        public Task RefreshAfterStructureChangeAsync()
        {
            Log.Add( "refresh" );
            return Task.CompletedTask;
        }

        public bool IsExpected( Exception failure ) => failure is InvalidDataException or BookOperationRefusedException;

        public void Report( Exception failure, string operation, string context ) => Log.Add( $"{operation}: {context}" );

        public Task<T> ShowAsync<T>( object owner, DialogView view ) => throw new InvalidOperationException();

        public void ShowResource( Book book, DocumentLocation location, BookResource resource, string? replacementUnavailable, bool reveal ) =>
            Log.Add( $"show {location.Side} {resource.Path} {replacementUnavailable} {reveal}" );

        public void HideResource() => Log.Add( "hide" );

        public Task<string?> PickResourceAsync( string title, string[] patterns ) => Task.FromResult( Pick() );

        public Task<ImmutableArray<byte>> ReadResourceAsync( string file ) => Task.FromResult<ImmutableArray<byte>>( [ .. Read() ] );

        /// <summary>Logs the text at the place up to the next tag, so a check sees that it is the exact one.</summary>
        public Task OpenAsync( DocumentLocation location )
        {
            var place = "";
            if ( location.SourceOffset is { } offset )
            {
                var source = Session.Open( location.Side, location.Path ).Draft;
                var end = source.IndexOf( '<', offset + 1 );
                place = " at " + ( end < 0 ? source[ offset .. ] : source[ offset .. end ] );
            }

            Log.Add( "open " + location.Path + ( location.ElementId is { } id ? "#" + id : place ) );
            return Opened( location );
        }

        public Func<DocumentLocation, Task> Opened { get; set; } = _ => Task.CompletedTask;

        public Task<Func<Task>?> PrepareCoverAsync( EditingSession owner, BookCoverChoice choice ) => throw new InvalidOperationException();
    }
}
