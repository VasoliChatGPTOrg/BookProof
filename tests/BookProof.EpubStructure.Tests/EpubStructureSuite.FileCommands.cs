using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentModel;
using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.EpubStructure.Localization;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

public sealed partial class EpubStructureSuite
{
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
            await editor.ChangeFileAsync( action );
            Assert.Equal( shown, host.Shown() );
        }
    } );

    // #471 and #581. The proposed name is free, the new document opens, and the split is one Undo step. A caret or a source that
    // changed while the name was being chosen leaves the document whole.
    [ Fact( DisplayName = "A section break proposes a free name and is refused once its target changed" ) ]
    public Task BreaksSections() => WithRevision( async ( view, session ) =>
    {
        session.SetBook( BookSide.Revision, await ChapterBook( ( First, "<p>A</p><p>B</p>" ), ( Last, "<p>C</p>" ) ) );
        FileHost host = new( session, view );
        var editor = host.Editor;
        var source = session.Project.After!.GetDocumentSource( First );
        SectionBreakTarget target = new( First, source, source.IndexOf( "</p>", StringComparison.Ordinal ) );
        List<string> proposed = [];
        host.Name = request =>
        {
            proposed.Add( request.Name );
            return request.Name;
        };
        await editor.InsertSectionBreakAsync( target, () => false, TestContext.Current.CancellationToken );
        Assert.Equal( [ EpubStructureText.SectionBreakTargetChanged ], host.Shown() );
        Assert.False( session.CanUndo );

        await editor.InsertSectionBreakAsync( target, () => true, TestContext.Current.CancellationToken );
        Assert.Equal( [ "open first-2.xhtml", "refresh", ControlsText.Format( EpubStructureText.SectionBreakInserted, First, "first-2.xhtml" ) ], host.Shown() );
        Assert.True( session.Project.After!.Documents.Select( document => document.Path ).SequenceEqual( [ First, "first-2.xhtml", Last ] ) );
        Assert.Equal( 1, session.HistoryCount );

        host.Name = request =>
        {
            proposed.Add( request.Name );
            return null;
        };
        await editor.InsertSectionBreakAsync( target, () => true, TestContext.Current.CancellationToken );
        Assert.Equal( [ "first-2.xhtml", "first-2.xhtml", "first-3.xhtml" ], proposed );
        Assert.Empty( host.Shown() );
    } );

    // #581. Answers the name dialog, and the log keeps what the commands showed in the order in which they did it.
    private sealed class FileHost( EditingSession session, EpubStructureSession files ) : IEpubStructureHost<object>, IEpubStructureDialogs<object>
    {
        private readonly List<string> _log = [];

        public EpubStructureEditor<object> Editor => new( this, new( () => session, key => key ) );

        public EditingSession Session => session;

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
                _log.Add( value! );
            }
        }

        public string ContentsTitle => "contents";

        public string BookTitle => "book";

        public string? Selected { get; set; }

        /// <summary>Answers the name dialog; no name cancels it.</summary>
        public Func<FileNameRequest, string?> Name { get; set; } = _ => throw new InvalidOperationException();

        public string[] Shown() => TakeShown( _log );

        public string? SelectedFile() => Selected;

        public void SelectDocument( string path ) => _log.Add( "open " + path );

        public Task<FileNameChoice?> FileNameAsync( object owner, FileNameRequest request ) =>
            Task.FromResult( Name( request ) is { } name ? new FileNameChoice( name, request.DocumentTitle ) : null );

        public Task RefreshAsync()
        {
            _log.Add( "refresh" );
            return Task.CompletedTask;
        }

        public bool IsExpected( Exception failure ) => failure is InvalidDataException or BookOperationRefusedException;

        public void Report( Exception failure, string operation, string context ) => _log.Add( $"{operation}: {context}" );

        public Task<T> ShowAsync<T>( object owner, DialogView view ) => throw new InvalidOperationException();

        public Task<string?> PickResourceAsync( string title, string[] patterns ) => throw new InvalidOperationException();

        public Task<ImmutableArray<byte>> ReadResourceAsync( string file ) => throw new InvalidOperationException();

        public void FollowUp( string command ) => throw new InvalidOperationException();

        public Task OpenAsync( DocumentLocation location ) => throw new InvalidOperationException();

        public Task<Func<Task>?> PrepareCoverAsync( EditingSession owner, BookCoverChoice choice ) => throw new InvalidOperationException();
    }
}
