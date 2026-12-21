using Avalonia.Input;
using AvaloniaEdit.CodeCompletion;
using Vipl.BookProof.Formatting.Localization;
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

    internal CompletionWindow? ActiveSourceCompletion => Completion.ActiveSourceCompletion;

    internal Task TypingCompletionTask => Completion.TypingCompletionTask;

    /// <summary>The clock of the typing pause. A GUI test holds it to act while a keystroke's completion is still queued (#640).</summary>
    internal TimeProvider SourceTypingClock { get; set; } = TimeProvider.System;

    private string? ProfileElementsUnavailable( string[] tags ) => SourceDraftActions.ProfileElementsUnavailable( tags );

    private async Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map )
    {
        var editors = Views[ buffer.Side ].Editors;
        if ( !editors.ContainsKey( buffer.Path ) )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        SourceSelection.Replace( editors[ buffer.Path ], text, map );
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

    private void OpenLanguageMenu()
    {
        var button = Commands[ SourceLanguageCommands.Menu ].OfType<Button>().Single();
        button.ContextMenu!.Open( button );
    }

    private Button LanguageMenu()
    {
        var button = Cmd( SourceLanguageCommands.Menu, UiText.Language2, "typography" );
        var menu = new ContextMenu();
        foreach ( var ( title, id ) in new[]
        {
            ( UiText.SourceSelectedLanguageMenu, SourceLanguageCommands.Element ),
            ( SourceEditingText.SourceDocumentLanguageMenu, SourceLanguageCommands.Document )
        } )
        {
            var item = new MenuItem
            {
                Header = title,
                Tag = id
            };
            Track( id, item );
            menu.Items.Add( item );
            menu.Opening += ( _, _ ) => item.IsEnabled = CommandUnavailable( id ) is null;
        }
        button.ContextMenu = menu;
        return button;
    }

    private Task EditLanguageAsync( bool document ) => _sourceEdits.RunAsync( work => LanguageEditor.EditLanguageAsync( document, work ) );

    private void RegisterSourceCommands()
    {
        SessionViews.Add( CancelSourceWork );
        WaitWhenSettled( () => TypingCompletionTask );
        SourceLanguageCommands languages = new( () => SessionParticipants?.Find<SourceEditingSession>(), () => PdfFocused,
            () => Selections.UsesCode, () => StyleSelection, InlineFormattingUnavailable, UiText.Lookup );
        languages.Register( _commandRouter, OpenLanguageMenu, EditLanguageAsync, DetectLanguageAsync );
        SourceTransformCommands transforms = new( () => SessionParticipants?.Find<SourceEditingSession>(), () => PdfFocused,
            HasSourceEditor, ContentEditingUnavailable, UiText.Lookup );
        transforms.Register( _commandRouter, SourceDraftActions.Actions );
        SourceCommands commands = new( () => SessionParticipants?.Find<SourceEditingSession>(), HasSourceEditor, CurrentSourceFolds, UiText.Lookup );
        commands.Register( _commandRouter, ChangeSourceFolding, NavigateSourceAsync, FindSourceAsync );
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

    private SourceBuffer? ActiveBuffer => Session.FindBuffer( State.ActiveSide, State.ActivePath );

    private bool WritableHtmlSelected => State.ActiveSide == BookSide.Revision && HtmlSourceSelected;

    private bool HasSourceEditor( BookSide side, string path ) => !PdfFocused && Views[ side ].Editors.ContainsKey( path );

    private sealed class SourceCommandHost( StudioWindow window ) : ISourceCommandHost
    {
        public EditingSession Session => window.Session;

        public SourceEditingSession? SourceSession => window.SessionParticipants?.Find<SourceEditingSession>();

        public SourceSelectionState Selections => window.Selections;

        public EventWork Events => window.Events;

        public ParagraphSelection? StyleSelection
        {
            get => window.StyleSelection;
            set => window.StyleSelection = value;
        }

        public SourceBuffer? ActiveBuffer => window.ActiveBuffer;

        public bool Closed => window._closed;

        public ViewChoice<string>[] SourceScopes => [ new( SourceTransformCommands.Chapter, FormattingText.OptimizationCurrentHtml ),
            new( SourceTransformCommands.Book, UiText.RibbonWholeBook ), new( SourceTransformCommands.Selection, ControlsText.OptimizationSelection ) ];

        public SourceCommandWorkflows SourceEdits => window._sourceEdits;

        public SourceContentEdits ContentEdits => window.ContentEdits;

        public bool ActiveSourceIsCss => !window.PdfFocused && SourceTransformCommands.WritableStylesheet( Session );

        public string FormatTitle => UiText.FormatSource;

        public string UndoShortcut => ShortcutConvention.Current.Describe( Key.Z, ShortcutKeys.Command );

        public TimeProvider TypingClock => window.SourceTypingClock;

        public bool CommandRefused( string id ) => window.CommandRefused( id );

        public string? CommandUnavailable( string id ) => window.CommandUnavailable( id );

        public string ValidationProfileKey() => window.ValidationProfileKey();

        public Task ExecuteAsync( string id ) => window.ExecuteAsync( id );

        public void ActivateRenderedSubview( BookSide side, string path, EditorView renderer ) => window.ActivateRenderedSubview( side, path, renderer );

        public void ShowStatus( string message ) => window.GlobalStatus.Text = message;

        public void CancelSynchronization() => window.CancelSynchronization();

        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();

        public void UpdateStyleInspector() => window.UpdateStyleInspector();

        public NativeEditor? RevisionEditor( string path ) => window.Views[ BookSide.Revision ].Editors.GetValueOrDefault( path );

        public bool IsCurrent( SourceBuffer buffer, NativeEditor editor ) => window.Views.IsCurrent( buffer, editor );

        public Task<T> ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( window, view );

        public string Text( string key ) => UiText.Lookup( key );

        public void CaptureWorkspaceReading() => window.CaptureWorkspaceReading();

        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();

        public Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map ) => window.ReplaceSourceAsync( buffer, text, map );

        public Task<SourceCleanupPreview?> CleanupAsync( string source ) => window.Dialogs.CleanupAsync( window, source );

        public Task<string?> SourceTagAsync( bool wrap ) => window.Dialogs.SourceTagAsync( window, wrap );

        public Task<LanguageSetting?> LanguageAsync( string path, SourceLanguageTarget target, bool canSet ) => window.Dialogs.LanguageAsync( window, path, target, canSet );
    }
}
