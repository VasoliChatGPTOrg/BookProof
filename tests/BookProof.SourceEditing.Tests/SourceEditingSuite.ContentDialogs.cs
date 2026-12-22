using System.Collections.Immutable;
using Avalonia.Headless;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Typography;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // e5c643a07 and #581. The dialog belongs to the element at the selection. Applying is one Undo step, an unchanged answer and
    // Cancel change nothing, and an answer for a selection that moved meanwhile is refused.
    [ Fact( DisplayName = "Editing attributes changes the selected element once and refuses an answer for another selection" ) ]
    public async Task AppliesEditedAttributes()
    {
        var ( session, buffer, view ) = await DesignSelectionAsync();
        Select( "After" );
        using var host = new DesignHost( session );
        var editor = new SourceAttributeEditor( host );
        var target = default( AttributeTarget );
        host.Attributes = request =>
        {
            target = request.Target;
            return [ .. request.Target.Attributes, new( "title", "Lead" ) ];
        };
        await editor.EditAsync();
        Assert.True( target is { Element: "p", Path: Path, Attributes: [] } );
        Assert.Contains( "<p title=\"Lead\">After</p>", session.Project.After!.GetDocumentSource( Path ), StringComparison.Ordinal );
        Assert.Equal( [ "refresh", SourceEditingText.AttributesChanged ], host.Shown() );
        Assert.Equal( 1, session.HistoryCount );

        Select( "After" );
        host.Attributes = request => request.Target.Attributes;
        await editor.EditAsync();
        Assert.Equal( [ SourceEditingText.AttributesUnchanged ], host.Shown() );
        host.Attributes = _ => null;
        await editor.EditAsync();
        Assert.Empty( host.Shown() );

        host.Attributes = _ =>
        {
            Select( Path );
            return [];
        };
        await editor.EditAsync();
        Assert.Equal( [ SourceEditingText.AttributesContextChanged ], host.Shown() );

        // The title is outside the body, so the element has no attributes to offer.
        host.Attributes = _ => throw new InvalidOperationException();
        await editor.EditAsync();
        Assert.Equal( [ ControlsText.Format( SourceEditingText.AttributesCouldNotBeChanged, BlockEditingErrors.SelectABodyElementToEditItsAttributes ) ], host.Shown() );
        Assert.Equal( 1, session.HistoryCount );
        return;

        void Select( string text ) => SelectText( buffer, view, text );
    }

    // #291 (6bd810dd5) and #581. Detection only suggests a language. Confirming marks the selected range in one Undo step, and an
    // answer for a selection that moved meanwhile marks nothing.
    [ Fact( DisplayName = "A detected language marks the selected text only after confirmation at the same selection" ) ]
    public Task MarksDetectedLanguage() => InterfaceAsync( async () =>
    {
        const string text = "the and that this with from";
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( Path, $"<p>{text} is English</p><p>Second</p>" ) ) );
        session.Workspace.Editor = EditorView.Design;
        var buffer = session.Open( BookSide.Revision, Path );
        var view = session.Workspace.ViewFor( buffer.Side, Path );
        using var host = new DesignHost( session );
        var review = new SourceLanguageReview( host );
        SelectText( buffer, view, text );
        host.Answer = _ => null;
        await review.DetectAsync();
        Assert.Empty( host.Shown() );

        host.Answer = _ =>
        {
            SelectText( buffer, view, "Second" );
            return "en";
        };
        await review.DetectAsync();
        Assert.Equal( [ SourceEditingText.LanguageTargetChangedSelectTheCurrentTargetAndRetry ], host.Shown() );
        Assert.Equal( 0, session.HistoryCount );

        SelectText( buffer, view, text );
        host.Answer = dialog => dialog is LanguageDetectionDialog ? "en" : throw new InvalidOperationException();
        await review.DetectAsync();
        Assert.Equal( [ SourceEditingText.DetectedLanguageApplied ], host.Shown() );
        Assert.Contains( $">{text}</span> is English</p>", buffer.Draft, StringComparison.Ordinal );
        Assert.Contains( "<span lang=\"en\"", buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( 1, session.HistoryCount );
    } );

    // #292 (f98258c9a) and #581. The list reads valid drafts, leaves out invalid ones and changes nothing. A choice opens its place
    // unless the book changed while the list was open.
    [ Fact( DisplayName = "The language list opens the chosen place and refuses a choice from an older book" ) ]
    public Task ListsLanguages() => InterfaceAsync( async () =>
    {
        const string body = "<p lang='de'>Eins</p><p>Two</p>";
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( Path, body ) ) );
        var source = session.Project.After!.GetDocumentSource( Path );
        var german = ContentLanguages.Read( Path, source ).Single( use => use.Language == "de" );
        using var host = new DesignHost( session );
        var review = new SourceLanguageReview( host );
        using LatestOperation requests = new();
        host.Answer = dialog => dialog is LanguageInventoryDialog ? german : throw new InvalidOperationException();
        await requests.RunAsync( review.ShowInventoryAsync );
        Assert.Equal( [ $"open {Path} {source.IndexOf( "Eins", StringComparison.Ordinal )}" ], host.Shown() );

        host.Answer = _ => null;
        await requests.RunAsync( review.ShowInventoryAsync );
        Assert.Empty( host.Shown() );

        host.Answer = _ =>
        {
            session.Touch();
            return german;
        };
        await requests.RunAsync( review.ShowInventoryAsync );
        Assert.Equal( [ SourceEditingText.LanguageInventoryChanged ], host.Shown() );

        host.Refused = true;
        host.Answer = _ => throw new InvalidOperationException();
        await requests.RunAsync( review.ShowInventoryAsync );
        Assert.Empty( host.Shown() );
        Assert.Equal( 0, session.HistoryCount );
    } );

    private static void SelectText( SourceBuffer buffer, DocumentViewState view, string text )
    {
        var start = buffer.Draft.IndexOf( text, StringComparison.Ordinal );
        DocumentLocation first = new( buffer.Side, buffer.Path )
        {
            SourceOffset = start
        };
        view.Selection = new( first, first with
        {
            SourceOffset = start + text.Length
        } );
        view.Position = view.Selection.Active;
    }

    private static Task InterfaceAsync( Func<Task> check ) => HeadlessUnitTestSession.GetOrStartForAssembly( typeof( SourceEditingSuite ).Assembly )
        .Dispatch( async () =>
    {
        await check();
        return true;
    },
            TestContext.Current.CancellationToken );

    // #581. The commands run in Design, where the position is the target. The check answers their dialogs, and the log keeps what
    // they showed in the order in which they did it.
    private sealed class DesignHost( EditingSession session ) : ISourceDialogHost, IDesignTypingHost, IDisposable
    {
        private readonly List<string> _log = [];

        private DesignSelectionHost Selection => field ??= new( session, _log );

        public EditingSession Session => session;

        public SourceSelectionState Selections => Selection.Selections;

        public SourceContentEdits ContentEdits => Selection.Edits;

        public bool Closed => false;

        public bool Refused { get; set; }

        /// <summary>Why typing cannot edit now.</summary>
        public string? Unavailable { get; set; }

        /// <summary>Answers the attribute dialog.</summary>
        public Func<AttributeDialogRequest, ImmutableArray<ElementAttribute>?> Attributes { get; set; } = _ => throw new InvalidOperationException();

        /// <summary>Answers any other dialog.</summary>
        public Func<DialogView, object?> Answer { get; set; } = _ => throw new InvalidOperationException();

        /// <summary>What was shown since the last call.</summary>
        public string[] Shown() => TakeShown( _log );

        public bool CommandRefused( string id ) => Refused;

        public string? EditingUnavailable() => Unavailable;

        public void ResumeParagraph( SourceBuffer buffer ) => _log.Add( "resume" );

        public Task<T> ShowAsync<T>( DialogView view ) => Task.FromResult( ( T ) Answer( view )! );

        public Task<ImmutableArray<ElementAttribute>?> AttributesAsync( AttributeDialogRequest request ) => Task.FromResult( Attributes( request ) );

        public Task OpenAsync( DocumentLocation location )
        {
            _log.Add( $"open {location.Path} {location.SourceOffset}" );
            return Task.CompletedTask;
        }

        public Task RefreshAfterStructureChangeAsync()
        {
            _log.Add( "refresh" );
            return Task.CompletedTask;
        }

        public void ShowStatus( string message ) => _log.Add( message );

        public void ReportFailure( Exception failure, string operation, string message ) => _log.Add( ControlsText.Format( message, failure.Message ) );

        public void Dispose() => Selection.Dispose();
    }
}
