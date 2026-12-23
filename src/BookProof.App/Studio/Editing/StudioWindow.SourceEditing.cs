using Avalonia.Input;
using AvaloniaEdit.CodeCompletion;
using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The source-changing command workflows: one at a time, newest wins (see <see cref="SourceCommandWorkflows"/>).</summary>
    private readonly SourceCommandWorkflows _sourceEdits = new();

    /// <summary>Completion by command or while typing; it supersedes only an earlier completion, never a command workflow (TD-80).</summary>
    // Session: reset by CleanupLiveViews, which retires the editor it completes in.
    private readonly LatestOperation _sourceCompletion = new();

    private SourceCommandHost SourceHost => field ??= new( this );

    private SourceDraftCommands SourceDraftActions => field ??= new( SourceHost );

    private SourceCompletionPresenter Completion => field ??= new( SourceHost, _sourceCompletion );

    private SourceLanguageEditor LanguageEditor => field ??= new( SourceHost );

    private SourceLanguageReview LanguageReview => field ??= new( SourceHost );

    internal CompletionWindow? ActiveSourceCompletion => Completion.ActiveSourceCompletion;

    internal Task TypingCompletionTask => Completion.TypingCompletionTask;

    /// <summary>The clock of the typing pause. A GUI test holds it to act while a keystroke's completion is still queued (#640).</summary>
    internal TimeProvider SourceTypingClock { get; set; } = TimeProvider.System;

    private async Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map )
    {
        if ( Views.CodeInUse( State, buffer ) is null )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        SourceSelection.Replace( SourceSelectionHost.EditorFor( buffer ), text, map );
    }

    private void AttachSourceContextMenu( NativeEditor editor, SourceBuffer buffer, SourceGrammar grammar ) =>
        editor.ContextMenu = SourceContextMenu.Create( editor,
            grammar,
            menu => DraftHistory.AddMenu( menu, buffer, EditorView.Code ),
            () => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ),
            CommandUnavailable,
            StartCommand,
            SourceFormattingMenu.Entries( UiText.Lookup ) );

    private void CompletionPreferenceChanged( string status )
    {
        UpdateEditorContext();
        GlobalStatus.Text = status;
    }

    private Button LanguageMenu()
    {
        var button = WithCommandMenu( Cmd( SourceLanguageCommands.Menu, UiText.Language2, "typography" ),
            ( UiText.SourceSelectedLanguageMenu, SourceLanguageCommands.Element ),
            ( SourceEditingText.SourceDocumentLanguageMenu, SourceLanguageCommands.Document ) );
        var menu = button.ContextMenu!;
        foreach ( var item in menu.Items.OfType<MenuItem>() )
        {
            menu.Opening += ( _, _ ) => item.IsEnabled = CommandUnavailable( ( string ) item.Tag! ) is null;
        }

        return button;
    }

    private Task EditLanguageAsync( bool document ) => _sourceEdits.RunAsync( work => LanguageEditor.EditLanguageAsync( document, work ) );

    private void RegisterSourceCommands()
    {
        SessionViews.Add( CancelSourceWork );
        Activity.WaitWhenSettled( () => TypingCompletionTask );
        SourceLanguageCommands languages = new( () => SessionParticipants?.Find<SourceEditingSession>(), () => PdfFocused,
            () => Selections.UsesCode, () => StyleSelection, InlineFormattingUnavailable, UiText.Lookup );
        languages.Register( _commandRouter, () => OpenCommandMenu( SourceLanguageCommands.Menu ), EditLanguageAsync, LanguageReview.DetectAsync,
            () => _sourceWork.RunAsync( LanguageReview.ShowInventoryAsync ) );
        SourceTransformCommands transforms = new( () => SessionParticipants?.Find<SourceEditingSession>(), () => PdfFocused,
            HasSourceEditor, ContentEditingUnavailable, UiText.Lookup );
        transforms.Register( _commandRouter, SourceDraftActions.Actions );
        SourceCommands commands = new( () => SessionParticipants?.Find<SourceEditingSession>(), HasSourceEditor, CurrentSourceFolds, UiText.Lookup );
        commands.Register( _commandRouter, ChangeSourceFolding, Navigator.NavigateAsync, FindSourceAsync );
        Navigator.Register( _commandRouter, UiText.Lookup );
        SourceCompletionCommands completion = new( () => SessionParticipants?.Find<SourceEditingSession>(), HasSourceEditor, UiText.Lookup );
        completion.Register( _commandRouter, Completion.CompleteSourceAsync, CompletionPreferenceChanged, OpenStylesheetEditorAsync );
    }

    private Task OpenStylesheetEditorAsync( string css )
    {
        ActiveDocument.SelectForRebuild( BookSide.Revision, css );
        State.Scope = BookViewScope.CurrentHtml;
        State.ViewFor( BookSide.Revision, css ).Editor = EditorView.Code;
        State.Editor = EditorView.Code;
        return RefreshAfterStructureChangeAsync();
    }

    private SourceBuffer? ActiveBuffer => Session.ActiveBuffer;

    private bool WritableHtmlSelected => State.ActiveSide == BookSide.Revision && Selections.ActiveHtml;

    /// <summary>The Code editor of the active source in which the reader works.</summary>
    private NativeEditor? ActiveCode => ActiveBuffer is { } buffer ? Views.CodeInUse( State, buffer ) : null;

    private bool HasSourceEditor( BookSide side, string path ) => !PdfFocused && Session.FindBuffer( side, path ) is { } buffer && Views.CodeInUse( State, buffer ) is not null;

    private sealed class SourceCommandHost( StudioWindow window ) : FeatureHost( window ), ISourceCommandHost
    {
        public SourceEditingSession? SourceSession => Window.SessionParticipants?.Find<SourceEditingSession>();

        public ParagraphSelection? StyleSelection
        {
            get => Window.StyleInspector.StyleSelection;
            set => Window.StyleInspector.StyleSelection = value;
        }

        public SourceBuffer? ActiveBuffer => Window.ActiveBuffer;

        public ViewChoice<string>[] SourceScopes => [ new( SourceTransformCommands.Chapter, ControlsText.OptimizationCurrentHtml ),
            new( SourceTransformCommands.Book, RibbonText.RibbonWholeBook ), new( SourceTransformCommands.Selection, ControlsText.OptimizationSelection ) ];

        public SourceCommandWorkflows SourceEdits => Window._sourceEdits;

        public bool ActiveSourceIsCss => !Window.PdfFocused && SourceTransformCommands.WritableStylesheet( Session );

        public string UndoShortcut => ShortcutConvention.Current.Describe( Key.Z, ShortcutKeys.Command );

        public TimeProvider TypingClock => Window.SourceTypingClock;

        public string ValidationProfileKey() => Window.Session.Project.Profile.ToJson();

        public void ActivateRenderedSubview( BookSide side, string path, EditorView renderer ) => Window.ActivateRenderedSubview( side, path, renderer );

        public void CancelSynchronization() => Window.CancelSynchronization();

        public void UpdateStyleInspector() => Window.UpdateStyleInspector();

        public NativeEditor? RevisionEditor( string path ) => Session.FindBuffer( BookSide.Revision, path ) is { } buffer ? Window.Views.CodeInUse( State, buffer ) : null;

        public bool IsCurrent( SourceBuffer buffer, NativeEditor editor ) => Window.Views.IsCurrent( buffer, editor );

        public string Text( string key ) => UiText.Lookup( key );

        public Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map ) => Window.ReplaceSourceAsync( buffer, text, map );

        public Task<SourceCleanupPreview?> CleanupAsync( string source ) => Window.Dialogs.CleanupAsync( Window, source );

        public Task<string?> SourceTagAsync( bool wrap ) => Window.Dialogs.SourceTagAsync( Window, wrap );

        public Task<LanguageSetting?> LanguageAsync( string path, SourceLanguageTarget target, bool canSet ) => Window.Dialogs.LanguageAsync( Window, path, target, canSet );

        public Task<ImmutableArray<ElementAttribute>?> AttributesAsync( AttributeDialogRequest request ) => Window.Dialogs.AttributesAsync( Window, request );

        public Task OpenAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );
    }
}
