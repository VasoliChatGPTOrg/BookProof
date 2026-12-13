using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private async Task FormatSourceAsync()
    {
        if ( CommandRefused( "format-source" ) )
            return;
        var buffer = ActiveBuffer ?? Session.Open( BookSide.Revision, State.ActivePath! );
        var settings = State.ViewFor( buffer.Side, buffer.Path ).SourceFormat;
        if ( ActiveSourceIsCss )
        {
            await FormatConfiguredSourceAsync( buffer, settings ?? new(), true );
            return;
        }
        if ( _sourceScope is not null )
        {
            await TransformScopedSourceAsync( "format-source", UiText.FormatSource, false );
            return;
        }
        if ( settings is not null )
        {
            await FormatConfiguredSourceAsync( buffer, settings, false );
            return;
        }
        var result = SourceFormatting.FormatXhtml( buffer.Draft );
        if ( result.Edits.Count == 0 )
        {
            GlobalStatus.Text = UiText.SourceAttributesAreAlreadyFormatted;
            return;
        }
        await ReplaceSourceAsync( buffer, result.Text, result.MapOffset );
        GlobalStatus.Text = UiText.Format( UiText.SourceTagAttributesFormattedTextWhitespacePreserved, UndoShortcut );
    }

    /// <summary>Refuses a command that would add elements the active profile does not permit, before the draft changes.</summary>
    private bool ProfileRefusesElements( params string[] tags )
    {
        if ( ProfileElementsUnavailable( tags ) is not { } reason )
            return false;
        GlobalStatus.Text = reason;
        return true;
    }

    private string? ProfileElementsUnavailable( string[] tags )
    {
        var allowed = Session.Project.Profile.AllowedElements;
        if ( Array.TrueForAll( tags, allowed.Contains ) )
            return null;
        var refused = tags.Where( tag => !allowed.Contains( tag ) ).Select( tag => "<" + tag + ">" );
        return UiText.Format( UiText.TheActiveProfileDoesNotPermitElements, string.Join( ", ", refused ) );
    }

    private static string UndoShortcut => ShortcutConvention.Current.Describe( Key.Z, ShortcutKeys.Command );

    private async Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map )
    {
        var editors = Views[ buffer.Side ].Editors;
        if ( !editors.ContainsKey( buffer.Path ) )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        SourceSelection.Replace( editors[ buffer.Path ], text, map );
    }

    private async Task CleanSourceAsync()
    {
        if ( CommandRefused( "clean-html" ) )
            return;
        if ( _sourceScope is not null )
        {
            await TransformScopedSourceAsync( "clean-html", UiText.PreviewCleanHTML, true );
            return;
        }
        var snapshot = CaptureSource( Session.Open( BookSide.Revision, State.ActivePath! ) );
        var preview = await Dialogs.CleanupAsync( this, snapshot.Text );
        if ( preview is null || _closed )
            return;
        if ( !OwnsSource( snapshot ) || !snapshot.DraftUnchanged )
        {
            GlobalStatus.Text = UiText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        if ( preview.Before != snapshot.Text )
        {
            throw new InvalidDataException( UiText.TheCleanupPreviewDoesNotMatchThisDraft );
        }

        SourceBuffer.ValidateXhtml( preview.After );
        if ( preview.Before == preview.After )
        {
            GlobalStatus.Text = UiText.NoCleanupChangesSelected;
            return;
        }
        await ReplaceSourceAsync( snapshot.Buffer, preview.After, preview.MapOffset );
        GlobalStatus.Text = UiText.Format( UiText.CleanupEditsPlacedInTheActiveDraft, preview.Changes.Count, UndoShortcut );
    }

    private async Task EditSourceStructureAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var context = CaptureSourceContext();
        var buffer = context.Buffer;
        var editor = context.Editor;
        string? tag = null;
        if ( command != "source-unwrap" )
        {
            var wrap = command == "source-wrap";
            tag = await Dialogs.SourceTagAsync( this, wrap );
            if ( tag is null || _closed )
                return;
        }
        if ( !CurrentSourceContext( context ) || CommandUnavailable( command ) is not null )
        {
            GlobalStatus.Text = UiText.SourceOrSelectionChangedRetryTheStructuralCommandFrom;
            return;
        }
        if ( tag is not null && ProfileRefusesElements( tag ) )
            return;
        var result = command switch
        {
            "source-wrap" => SourceStructure.Wrap( buffer.Draft, context.Anchor, context.Caret, tag! ),
            "source-rename" => SourceStructure.Rename( buffer.Draft, context.Anchor, context.Caret, tag! ),
            _ => SourceStructure.Unwrap( buffer.Draft, context.Anchor, context.Caret )
        };
        if ( result.Text == buffer.Draft )
        {
            GlobalStatus.Text = UiText.SourceStructureIsUnchanged;
            return;
        }
        editor.Document.Replace( 0, editor.Document.TextLength, result.Text );
        new SourceSelection( result.Anchor, result.Active ).Restore( editor, true );
        GlobalStatus.Text = UiText.Format( UiText.SourceStructureUpdatedInTheActiveDraft, UndoShortcut );
    }

    private void AttachSourceContextMenu( NativeEditor editor, SourceBuffer buffer, SourceGrammar grammar ) =>
        editor.ContextMenu = SourceContextMenu.Create( editor,
            grammar,
            menu => AddDocumentHistoryMenu( menu, buffer, EditorView.Code ),
            () => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ),
            CommandUnavailable,
            StartCommand );

    internal CompletionWindow? ActiveSourceCompletion { get; private set; }

    private sealed class SourceCompletionData( SourceCompletionEntry entry, Action<ISegment, SourceCompletionEntry> insert ) : ICompletionData
    {
        public IImage? Image => null;

        public string Text => entry.Text;

        public object Content => new TextBlock
        {
            Text = entry.Text
        };

        public object Description => entry.Description;

        public double Priority => 0;

        public void Complete( TextArea textArea, ISegment completionSegment, EventArgs args ) => insert( completionSegment, entry );
    }

    /// <summary>The source-changing command workflows: one at a time, newest wins (see <see cref="SourceCommandWorkflows"/>).</summary>
    private readonly SourceCommandWorkflows _sourceEdits = new();

    /// <summary>Completion by command or while typing; it supersedes only an earlier completion, never a command workflow (TD-80).</summary>
    // Session: reset by CleanupLiveViews, which retires the editor it completes in.
    private readonly LatestOperation _sourceCompletion = new();

    /// <summary>How long typing must pause before completion is offered, so a burst of keys starts one computation.</summary>
    private static readonly TimeSpan TypingCompletionDelay = TimeSpan.FromMilliseconds( 120 );

    /// <summary>The completion that typing last asked for; it ends when the popup is shown, nothing is offered or newer work replaced it.</summary>
    internal Task TypingCompletionTask { get; private set; } = Task.CompletedTask;

    private Task CompleteSourceAsync() => _sourceCompletion.RunAsync( work => CompleteSourceAsync( work, false ) );

    /// <summary>Whether the active resource is a writable Revision stylesheet or XML resource open in a source editor.</summary>
    private bool WritableVocabularyResourceSelected => !PdfFocused && State is { ActiveSide: BookSide.Revision, ActivePath: { } path }
                                                                   && Views[ BookSide.Revision ].Editors.ContainsKey( path ) && Session.BookFor( BookSide.Revision ) is { } book && SourceCompletionCatalog.HasOwnVocabulary( book, path );

    /// <summary>Completion works in writable XHTML source and in writable stylesheets, package documents, NCX and SVG resources.</summary>
    private string? CompletionUnavailable() => WritableVocabularyResourceSelected ? null : SourceStructureUnavailable( false );

    private void ToggleAutomaticCompletion()
    {
        State.ManualCompletionOnly = !State.ManualCompletionOnly;
        UpdateEditorContext();
        GlobalStatus.Text = State.ManualCompletionOnly ? UiText.CompletionOnRequestOnly : UiText.CompletionOfferedWhileTyping;
    }

    /// <summary>
    /// Offers completion after a typed character that opens a tag, a closing tag or an attribute name or value. Typing
    /// in prose, comments or a read-only source, composed input and an open popup (which filters itself) start nothing.
    /// </summary>
    private void OfferCompletionWhileTyping( NativeEditor editor, SourceBuffer buffer, string? typed )
    {
        if ( State.ManualCompletionOnly || typed is not { Length: 1 } || ActiveSourceCompletion is not null || editor.IsReadOnly )
            return;
        var caret = editor.CaretOffset;
        var start = Math.Max( 0, caret - SourceCompletion.TypingLookback );
        var stylesheet = Session.BookFor( buffer.Side ) is { } book && SourceCompletionCatalog.IsStylesheet( book, buffer.Path );
        if ( !SourceCompletion.TypingOffersCompletion( editor.Document.GetText( start, caret - start ), stylesheet ) || CommandUnavailable( "source-complete" ) is not null )
            return;
        TypingCompletionTask = _sourceCompletion.RunAsync( async work =>
        {
            await Task.Delay( TypingCompletionDelay, work.Token );
            if ( work.IsCurrent && editor.CaretOffset == caret && ActiveSourceCompletion is null && CommandUnavailable( "source-complete" ) is null )
            {
                await CompleteSourceAsync( work, true );
            }
        } );
    }

    /// <summary>Shows the completion popup at the caret. When typing asked for it, it stays silent unless there is something to offer.</summary>
    private async Task CompleteSourceAsync( LatestOperation.Ticket work, bool whileTyping )
    {
        if ( !whileTyping && CommandRefused( "source-complete" ) )
            return;
        ActiveSourceCompletion?.Close();
        var context = CaptureSourceContext();
        var buffer = context.Buffer;
        var path = buffer.Path;
        var editor = context.Editor;
        var source = context.Text;
        var caret = context.Caret;
        var book = context.Book;
        var profile = ValidationProfileKey();
        var catalog = SourceCompletionCatalog.Capture( book, Session.Project.Profile, path );
        if ( !whileTyping )
        {
            GlobalStatus.Text = UiText.CollectingLocalXHTMLSuggestions;
        }

        var result = await Task.Run( () => SourceCompletion.Suggest( catalog, source, path, caret, work.Token ), work.Token );
        if ( !work.IsCurrent || !CurrentSourceOwner( context ) || !context.DraftUnchanged || profile != ValidationProfileKey() || editor.CaretOffset != caret || CommandUnavailable( "source-complete" ) is not null )
            return;
        if ( result is null || result.Entries.Count == 0 )
        {
            if ( !whileTyping )
            {
                GlobalStatus.Text = UiText.NoLocalXHTMLCompletionsInThisSourceContext;
            }

            return;
        }
        var before = source[ .. result.Start ];
        var after = source[ result.End .. ];
        var window = new CompletionWindow( editor.TextArea )
        {
            StartOffset = result.Start,
            EndOffset = result.End
        };
        ActiveSourceCompletion = window;
        foreach ( var entry in result.Entries )
        {
            window.CompletionList.CompletionData.Add( new SourceCompletionData( entry, Insert ) );
        }

        window.Closed += ( _, _ ) =>
        {
            if ( ReferenceEquals( ActiveSourceCompletion, window ) )
            {
                ActiveSourceCompletion = null;
            }
        };
        editor.TextArea.Focus();
        window.Show();
        GlobalStatus.Text = UiText.Format( UiText.LocalSuggestionsEnterTabInsertsEscapeCancels, result.Context, result.Entries.Count, result.Total > result.Entries.Count ? UiText.Format( UiText.SourceCompletionTruncated, result.Total ) : "" );
        return;

        void Insert( ISegment segment, SourceCompletionEntry entry )
        {
            if ( !CurrentSourceOwner( context ) || profile != ValidationProfileKey() || CommandUnavailable( "source-complete" ) is not null || segment.Offset < 0 || segment.EndOffset > buffer.Draft.Length || buffer.Draft[ .. segment.Offset ] != before || buffer.Draft[ segment.EndOffset .. ] != after )
            {
                GlobalStatus.Text = UiText.SourceContextChangedRequestCompletionAgain;
                return;
            }
            editor.Document.Replace( segment.Offset, segment.Length, entry.Text );
            editor.CaretOffset = segment.Offset + entry.Text.Length;
        }
    }

    private void AttachSourceCompletion( NativeEditor editor, SourceBuffer buffer )
    {
        editor.TextArea.TextEntered += ( _, e ) => OfferCompletionWhileTyping( editor, buffer, e.Text );
        editor.AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( e.Key != Key.Space || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            await ExecuteAsync( "source-complete" );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    internal Task LanguageTask { get; private set; } = Task.CompletedTask;

    private sealed record LanguageContext( EditingSession Session,
        Book Book,
        SourceBuffer Buffer,
        string Text,
        int Revision,
        string Profile,
        EditorView Editor,
        int Anchor,
        int Active,
        NativeEditor? Code,
        int Caret,
        int Start,
        int Length,
        ParagraphSelection? Paragraph ) : SourceSnapshot( Session, Book, Buffer, Text, Revision );

    private bool LanguageUsesCode => State.Editor == EditorView.Code || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, State.ActivePath! ).ActiveSubview == EditorView.Code;

    private string? LanguageUnavailable( bool document )
    {
        if ( PdfFocused || State.ActiveSide != BookSide.Revision || Session.Project.After is not { IsEpub: true } book || book.FindDocument( State.ActivePath ) is null )
            return UiText.SelectAWritableRevisionXHTMLResourceFirst;
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        if ( buffer.Error is not null )
            return UiText.FixTheActiveXHTMLDraftBeforeChangingItsLanguage;
        try
        {
            Session.Project.Profile.ValidateConfiguration();
        }
        catch ( InvalidDataException ex )
        {
            return ex.Message;
        }
        if ( !document && !LanguageUsesCode && ( StyleSelection is not { Side: BookSide.Revision } selection || selection.Path != buffer.Path || selection.Revision != buffer.Revision ) )
            return UiText.SelectARevisionParagraphInDesignOrPlaceThe;
        return null;
    }

    private Button LanguageMenu()
    {
        var button = Cmd( "language", UiText.Language2, "typography" );
        var menu = new ContextMenu();
        foreach ( var ( title, id ) in new[]
        {
            ( UiText.SourceSelectedLanguageMenu, "element-language" ),
            ( UiText.SourceDocumentLanguageMenu, "document-language" )
        } )
        {
            var item = new MenuItem
            {
                Header = title,
                Tag = id
            };
            Track( id, item );
            menu.Items.Add( item );
            menu.Opening += ( _, _ ) => item.IsEnabled = LanguageUnavailable( id == "document-language" ) is null;
        }
        button.ContextMenu = menu;
        return button;
    }

    private bool CurrentLanguageContext( LanguageContext context, bool document ) => OwnsSource( context ) && context.DraftUnchanged && State.Editor == context.Editor && ValidationProfileKey() == context.Profile &&
        ( document || ( context.Code is not null ? LanguageUsesCode && Views.IsCurrent( context.Buffer, context.Code ) && SameSelection( context.Code, context.Caret, context.Start, context.Length ) : !LanguageUsesCode && StyleSelection == context.Paragraph ) );

    private Task EditLanguageAsync( bool document ) => _sourceEdits.RunAsync( work => EditLanguageAsync( document, work ) );

    private async Task EditLanguageAsync( bool document, LatestOperation.Ticket work )
    {
        if ( Refused( LanguageUnavailable( document ) ) )
            return;
        CancelSynchronization();
        var context = CaptureLanguageContext();
        GlobalStatus.Text = UiText.ReadingTheLanguageTarget;
        var target = await Task.Run( () => DescribeLanguageTarget( context, document, work.Token ), work.Token );
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            GlobalStatus.Text = UiText.LanguageTargetChangedSelectTheCurrentTargetAndRetry;
            return;
        }
        var profile = ValidationProfile.FromJson( context.Profile );
        var canSet = profile.AllowedElements.Contains( target.LocalName ) && SourceLanguage.AllowsAttributes( profile );
        var choice = await Dialogs.LanguageAsync( this, context.Buffer.Path, target, canSet );
        if ( choice is null )
        {
            GlobalStatus.Text = UiText.LanguageEditCanceled;
            return;
        }
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            GlobalStatus.Text = UiText.SourceProfileOrSelectionChangedTheLanguageEditWas;
            return;
        }
        var preview = await Task.Run( () => SourceLanguage.Preview( context.Text, target, choice, profile, work.Token ), work.Token );
        if ( !work.IsCurrent )
            return;
        if ( !CurrentLanguageContext( context, document ) )
        {
            GlobalStatus.Text = UiText.SourceProfileOrSelectionChangedTheLanguageEditWas;
            return;
        }
        if ( preview.Changes.Count == 0 )
        {
            GlobalStatus.Text = UiText.TargetLanguageIsUnchanged;
            return;
        }
        ApplyLanguagePreview( context, preview );
        GlobalStatus.Text = UiText.Format( UiText.LanguageUpdatedInTheActiveDraftUndoRestoresIt, document ? UiText.LanguageDocumentTarget : UiText.Format( UiText.LanguageElementTarget, target.Name ) );
    }

    /// <summary>The active revision draft, Code selection or Design paragraph and profile that a language edit targets.</summary>
    private LanguageContext CaptureLanguageContext()
    {
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        var code = LanguageUsesCode ? Views[ BookSide.Revision ].Editors.GetValueOrDefault( buffer.Path ) : null;
        var selection = code is null ? default : SourceSelection.Capture( code );
        return new LanguageContext( Session,
            Session.Project.After!,
            buffer,
            buffer.Draft,
            buffer.Revision,
            ValidationProfileKey(),
            State.Editor,
            selection.Anchor,
            selection.Active,
            code,
            code?.CaretOffset ?? 0,
            code?.SelectionStart ?? 0,
            code?.SelectionLength ?? 0,
            StyleSelection );
    }

    /// <summary>The document root, the Code selection's element, or the Design paragraph's exact source element.</summary>
    private static SourceLanguageTarget DescribeLanguageTarget( LanguageContext context, bool document, CancellationToken token )
    {
        if ( document || context.Code is not null )
        {
            return SourceLanguage.Describe( context.Text, context.Anchor, context.Active, document, token );
        }

        using var model = new DesignDocument( context.Text );
        if ( context.Paragraph is null || context.Paragraph.Index < 0 || context.Paragraph.Index >= model.Blocks.Count || DesignDocument.SourceStart( model.Blocks[ context.Paragraph.Index ] ) is not { } offset )
        {
            throw new InvalidDataException( UiText.TheSelectedParagraphHasNoExactSourceTarget );
        }

        return SourceLanguage.Describe( context.Text, offset, offset, ct: token );
    }

    /// <summary>Writes the language preview into the draft and keeps the Code selection and Design paragraph on the same target.</summary>
    private void ApplyLanguagePreview( LanguageContext context, SourceCleanupPreview preview )
    {
        var buffer = context.Buffer;
        Session.UpdateDraft( buffer, preview.After );
        if ( context.Code is { } editor && Views.IsCurrent( buffer, editor ) )
        {
            new SourceSelection( preview.MapOffset( context.Anchor ), preview.MapOffset( context.Active ) ).Restore( editor, true );
        }

        if ( context.Paragraph is not null )
        {
            StyleSelection = context.Paragraph with
            {
                Revision = buffer.Revision
            };
        }

        UpdateDocumentStatus();
        UpdateStyleInspector();
    }

    private void RegisterDraftActions()
    {
        _commandRouter.Register( FileCommandRules.Apply, ApplySourceDraftsAsync, () => FileCommandUnavailable( FileCommandRules.Apply ) );
        _commandRouter.Register( "drafts", ShowPendingDraftsAsync, PendingDraftsUnavailable );
    }

    private void RegisterSourceCommands()
    {
        _commandRouter.Register( "detect-language", DetectLanguageAsync, LanguageDetectionUnavailable );
        _commandRouter.Register( "language",
            () =>
        {
            var languages = Commands[ "language" ].OfType<Button>().Single();
            languages.ContextMenu!.Open( languages );
        },
            () => LanguageUnavailable( true ) );
        _commandRouter.Register( [ "element-language", "document-language" ], async id =>
        {
            LanguageTask = EditLanguageAsync( id == "document-language" );
            await LanguageTask;
        }, id => LanguageUnavailable( id == "document-language" ) );
        _commandRouter.Register( "format-source", FormatSourceAsync, FormatSourceUnavailable );
        _commandRouter.Register( "source-format-options", ConfigureSourceFormattingAsync, FormatSourceUnavailable );
        _commandRouter.Register( "clean-html", CleanSourceAsync, SourceTransformUnavailable );
        RegisterScopedSourceCommands();
        _commandRouter.Register( [ "source-toggle-fold", "source-collapse-folds", "source-expand-folds" ], ChangeSourceFolding, _ => SourceFoldingUnavailable() );
        _commandRouter.Register( [ "source-go-line", "source-match-bracket", "source-match-tag", "source-open-reference" ], async id =>
        {
            SourceNavigationTask = NavigateSourceAsync( id );
            await SourceNavigationTask;
        }, SourceNavigationUnavailable );
        _commandRouter.Register( "source-find", () => FindSourceAsync( false ), () => SourceNavigationUnavailable( "source-find" ) );
        _commandRouter.Register( "source-replace", () => FindSourceAsync( true ), () => SourceNavigationUnavailable( "source-replace" ) );
        _commandRouter.Register( "source-complete", CompleteSourceAsync, CompletionUnavailable );
        _commandRouter.Register( SourceViewCommands.AutomaticCompletionCommand, ToggleAutomaticCompletion );
        _commandRouter.Register( [ "source-wrap", "source-unwrap", "source-rename" ], EditSourceStructureAsync, _ => SourceStructureUnavailable( true ) );
        _commandRouter.Register( "discard-draft",
            async () =>
        {
            var current = ActiveBuffer;
            current?.Discard();
            await RefreshAfterStructureChangeAsync();
        },
            () => ActiveBuffer?.Modified == true ? null : UiText.TheActiveResourceHasNoDraftToDiscard );
        _commandRouter.Register( "undo", () => UndoOrRedoAsync( false ), () => HistoryUnavailable( false ) );
        _commandRouter.Register( "redo", () => UndoOrRedoAsync( true ), () => HistoryUnavailable( true ) );
        _commandRouter.Register( "stylesheet",
            async () =>
        {
            if ( FirstRevisionStylesheet is { } css )
            {
                SelectDocumentForRebuild( BookSide.Revision, css );
                State.Scope = BookViewScope.CurrentHtml;
                State.ViewFor( BookSide.Revision, css ).Editor = EditorView.Code;
                State.Editor = EditorView.Code;
                await RefreshAfterStructureChangeAsync();
            }
        },
            () => FirstRevisionStylesheet is null ? UiText.ThisRevisionHasNoStylesheetResource : null );
    }

    private SourceBuffer? ActiveBuffer => Session.FindBuffer( State.ActiveSide, State.ActivePath );

    private string? FirstRevisionStylesheet =>
        Session.Project.After?.StylesheetPaths.FirstOrDefault();

    private bool WritableHtmlSelected => State.ActiveSide == BookSide.Revision && HtmlSourceSelected;

    private string? SourceTransformUnavailable() => !WritableHtmlSelected ? UiText.SelectAWritableRevisionXHTMLResourceFirst :
        ActiveBuffer?.Error is not null ? UiText.FixTheInvalidSourceDraftBeforeTransformingIt : null;

    private string? SourceStructureUnavailable( bool changesStructure )
    {
        if ( !WritableHtmlSelected || State.ActivePath is not { } path || State.Editor == EditorView.Design || !Views[ State.ActiveSide ].Editors.ContainsKey( path ) )
            return UiText.SelectWritableRevisionXHTMLInCodeOrSplitFirst;

        return changesStructure && ActiveBuffer?.Error is not null ? UiText.FixTheInvalidSourceDraftBeforeChangingStructure : null;
    }
}
