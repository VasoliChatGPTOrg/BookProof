using Avalonia.Input;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using NativeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private async Task FormatSourceAsync()
    {
        if ( CommandUnavailable( "format-source" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        var result = SourceFormatting.FormatXhtml( buffer.Draft );
        if ( result.Edits.Count == 0 )
        {
            GlobalStatus.Text = UiText.SourceAttributesAreAlreadyFormatted;
            return;
        }
        await ReplaceSourceAsync( buffer, result.Text, result.MapOffset );
        GlobalStatus.Text = UiText.SourceTagAttributesFormattedTextWhitespacePreservedCtrlCmd;
    }

    private async Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map )
    {
        var editors = Views[ buffer.Side ].Editors;
        if ( !editors.ContainsKey( buffer.Path ) )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        SourceSelection.Replace( editors[ buffer.Path ], text, map );
    }

    internal Func<string, Task<SourceCleanupPreview?>>? CleanupDialogOverride;

    private async Task CleanSourceAsync()
    {
        if ( CommandUnavailable( "clean-html" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var session = Session;
        var buffer = Session.Open( BookSide.Revision, State.ActivePath! );
        var source = buffer.Draft;
        var revision = buffer.Revision;
        var preview = CleanupDialogOverride is not null ? await CleanupDialogOverride( source ) : await new SourceCleanupDialog( source ).ShowDialog<SourceCleanupPreview?>( this );
        if ( preview is null || _closed )
            return;
        if ( !ReferenceEquals( session, Session ) || buffer.Revision != revision || State.ActiveSide != BookSide.Revision || State.ActivePath != buffer.Path || _pdfFocused || FileWriteInProgress )
        {
            GlobalStatus.Text = UiText.SourceContextChangedWhileTheCleanupPreviewWasOpen;
            return;
        }
        if ( preview.Before != source )
        {
            throw new InvalidDataException( UiText.TheCleanupPreviewDoesNotMatchThisDraft );
        }

        SourceBuffer.ValidateXhtml( preview.After );
        if ( preview.Before == preview.After )
        {
            GlobalStatus.Text = UiText.NoCleanupChangesSelected;
            return;
        }
        await ReplaceSourceAsync( buffer, preview.After, preview.MapOffset );
        GlobalStatus.Text = UiText.Format( UiText.CleanupEditsPlacedInTheActiveDraftCtrlCmd, preview.Changes.Count );
    }

    internal Func<bool, Task<string?>>? SourceTagDialogOverride;

    private async Task EditSourceStructureAsync( string command )
    {
        if ( CommandUnavailable( command ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var context = CaptureSourceContext();
        var buffer = context.Buffer;
        var editor = context.Editor;
        string? tag = null;
        if ( command != "source-unwrap" )
        {
            var wrap = command == "source-wrap";
            tag = SourceTagDialogOverride is not null ? await SourceTagDialogOverride( wrap ) : await new SourceTagDialog( wrap ).ShowDialog<string?>( this );
            if ( tag is null || _closed )
                return;
        }
        if ( !CurrentSourceContext( context ) || CommandUnavailable( command ) is not null )
        {
            GlobalStatus.Text = UiText.SourceOrSelectionChangedRetryTheStructuralCommandFrom;
            return;
        }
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
        GlobalStatus.Text = UiText.SourceStructureUpdatedInTheActiveDraftCtrlCmd;
    }

    private void AttachSourceContextMenu( AvaloniaEdit.TextEditor editor, SourceBuffer buffer, SourceGrammar grammar )
    {
        var menu = new ContextMenu();
        AddDraftHistoryMenu( menu, buffer, EditorView.Code );
        var copy = new MenuItem
        {
            Header = UiText.CopySelectedSource
        };
        var all = new MenuItem
        {
            Header = UiText.SelectResourceSource
        };
        copy.Click += ( _, _ ) => editor.Copy();
        all.Click += ( _, _ ) => editor.SelectAll();
        menu.Items.Add( copy );
        menu.Items.Add( all );
        menu.Items.Add( new Separator() );
        var commands = new List<( MenuItem Item, string Id )>();
        menu.Opening += ( _, _ ) =>
        {
            copy.IsEnabled = editor.SelectionLength > 0;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            foreach ( var ( item, id ) in commands )
            {
                item.IsEnabled = CommandUnavailable( id ) is null;
            }
        };
        AddSourceCommands( menu, SourceNavigationMenu( grammar ) );
        var folding = new MenuItem
        {
            Header = UiText.Folding
        };
        menu.Items.Add( folding );
        AddSourceCommands( folding, SourceFoldingMenu );
        menu.Items.Add( new Separator() );
        AddSourceCommands( menu, SourceTransformMenu );
        editor.ContextMenu = menu;

        void AddSourceCommands( ItemsControl parent, ( string Title, string Id )[] entries )
        {
            foreach ( var ( title, id ) in entries )
            {
                var item = new MenuItem
                {
                    Header = title
                };
                item.Click += async ( _, _ ) =>
                {
                    ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
                    await ExecuteAsync( id );
                };
                commands.Add( ( item, id ) );
                parent.Items.Add( item );
            }
        }
    }

    /// <summary>Line, matching CSS bracket or XML tag, reference, find and replace navigation for the resource's grammar.</summary>
    private static ( string Title, string Id )[] SourceNavigationMenu( SourceGrammar grammar ) =>
    [
        ( UiText.SourceGoToLineMenu, "source-go-line" ),
        grammar == SourceGrammar.Css ? ( UiText.SourceMatchCssBracketMenu, "source-match-bracket" ) : ( UiText.GoToMatchingXMLTag, "source-match-tag" ),
        ( UiText.SourceOpenReferenceMenu, "source-open-reference" ),
        ( UiText.SourceFindMenu, "source-find" ),
        ( UiText.SourceReplaceMenu, "source-replace" )
    ];

    private static ( string Title, string Id )[] SourceFoldingMenu =>
    [
        ( UiText.SourceToggleFoldMenu, "source-toggle-fold" ),
        ( UiText.CollapseSourceFolds, "source-collapse-folds" ),
        ( UiText.ExpandSourceFolds, "source-expand-folds" )
    ];

    /// <summary>Completion, formatting, cleanup, language, wrapping and rename commands that change the source draft.</summary>
    private static ( string Title, string Id )[] SourceTransformMenu =>
    [
        ( UiText.SourceCompleteXhtmlMenu, "source-complete" ),
        ( UiText.SourceFormatAttributesMenu, "format-source" ),
        ( UiText.SourceCleanHtmlMenu, "clean-html" ),
        ( UiText.SourceElementLanguageMenu, "element-language" ),
        ( UiText.SourceDocumentLanguageMenu, "document-language" ),
        ( UiText.SourceWrapMenu, "source-wrap" ),
        ( UiText.SourceUnwrapMenu, "source-unwrap" ),
        ( UiText.SourceRenameMenu, "source-rename" )
    ];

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

    private readonly LatestOperation _sourceEdits = new();

    private Task CompleteSourceAsync() => _sourceEdits.RunAsync( CompleteSourceAsync );

    private async Task CompleteSourceAsync( LatestOperation.Ticket work )
    {
        if ( CommandUnavailable( "source-complete" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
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
        GlobalStatus.Text = UiText.CollectingLocalXHTMLSuggestions;
        var result = await Task.Run( () => SourceCompletion.Suggest( catalog, source, path, caret, work.Token ), work.Token );
        if ( !work.IsCurrent || !CurrentSourceOwner( context ) || profile != ValidationProfileKey() || buffer.Revision != context.Revision || editor.CaretOffset != caret || CommandUnavailable( "source-complete" ) is not null )
            return;
        if ( result is null || result.Entries.Count == 0 )
        {
            GlobalStatus.Text = UiText.NoLocalXHTMLCompletionsInThisSourceContext;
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
    }

    private void AttachSourceCompletion( AvaloniaEdit.TextEditor editor, SourceBuffer buffer )
    {
        editor.AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( e.Key != Key.Space || !( e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta ) ) )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            await ExecuteAsync( "source-complete" );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    internal Func<SourceLanguageTarget, Task<LanguageSetting?>>? LanguageDialogOverride;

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
        ParagraphSelection? Paragraph );

    private bool LanguageUsesCode => State.Editor == EditorView.Code || State.Editor == EditorView.Split && State.ViewFor( State.ActiveSide, State.ActivePath! ).ActiveSubview == EditorView.Code;

    private string? LanguageUnavailable( bool document )
    {
        if ( Mockup || Session is null )
            return UiText.OpenALiveRevisionXHTMLResourceFirst;
        if ( _pdfFocused || State.ActiveSide != BookSide.Revision || Session.Project.After is not { IsEpub: true } book || book.FindDocument( State.ActivePath ) is null )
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

    private Control LanguageMenu()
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

    private bool CurrentLanguageContext( LanguageContext context, bool document ) => !_closed && !FileWriteInProgress && !_pdfFocused && ReferenceEquals( Session, context.Session ) && ReferenceEquals( Session.Project.After, context.Book ) && State.ActiveSide == BookSide.Revision && State.ActivePath == context.Buffer.Path && State.Editor == context.Editor && context.Buffer.Revision == context.Revision && context.Buffer.Draft == context.Text && ValidationProfileKey() == context.Profile &&
        ( document || ( context.Code is not null ? LanguageUsesCode && Views.IsCurrent( context.Buffer, context.Code ) && context.Code.CaretOffset == context.Caret && context.Code.SelectionStart == context.Start && context.Code.SelectionLength == context.Length : !LanguageUsesCode && StyleSelection == context.Paragraph ) );

    private Task EditLanguageAsync( bool document ) => _sourceEdits.RunAsync( work => EditLanguageAsync( document, work ) );

    private async Task EditLanguageAsync( bool document, LatestOperation.Ticket work )
    {
        if ( LanguageUnavailable( document ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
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
        var choice = LanguageDialogOverride is not null ? await LanguageDialogOverride( target ) : await new LanguageDialog( context.Buffer.Path, target, canSet ).ShowDialog<LanguageSetting?>( this );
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
        if ( context.Paragraph is null || context.Paragraph.Index < 0 || context.Paragraph.Index >= model.Blocks.Count || model.Blocks[ context.Paragraph.Index ].SourceReference?.Position.Index is not { } offset || offset < 0 )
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

    private void RegisterSourceCommands()
    {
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
        _commandRouter.Register( "format-source", FormatSourceAsync, SourceTransformUnavailable );
        _commandRouter.Register( "clean-html", CleanSourceAsync, SourceTransformUnavailable );
        _commandRouter.Register( [ "source-toggle-fold", "source-collapse-folds", "source-expand-folds" ], ChangeSourceFolding, _ => SourceFoldingUnavailable() );
        _commandRouter.Register( [ "source-go-line", "source-match-bracket", "source-match-tag", "source-open-reference" ], async id =>
        {
            SourceNavigationTask = NavigateSourceAsync( id );
            await SourceNavigationTask;
        }, SourceNavigationUnavailable );
        _commandRouter.Register( "source-find", () => FindSourceAsync( false ), () => SourceNavigationUnavailable( "source-find" ) );
        _commandRouter.Register( "source-replace", () => FindSourceAsync( true ), () => SourceNavigationUnavailable( "source-replace" ) );
        _commandRouter.Register( "source-complete", CompleteSourceAsync, () => SourceStructureUnavailable( false ) );
        _commandRouter.Register( [ "source-wrap", "source-unwrap", "source-rename" ], EditSourceStructureAsync, _ => SourceStructureUnavailable( true ) );
        _commandRouter.Register( "apply-drafts", async () =>
        {
            await Session.ApplyDraftsAsync();
            await RefreshLiveAsync();
        }, () => Session.HasDrafts ? null : UiText.ThereAreNoModifiedDrafts );
        _commandRouter.Register( "discard-draft",
            async () =>
        {
            var current = ActiveBuffer;
            current?.Discard();
            await RefreshLiveAsync();
        },
            () => ActiveBuffer?.Modified == true ? null : UiText.TheActiveResourceHasNoDraftToDiscard );
        _commandRouter.Register( "undo", () => UndoOrRedoAsync( false ), () => HistoryUnavailable( false ) );
        _commandRouter.Register( "redo", () => UndoOrRedoAsync( true ), () => HistoryUnavailable( true ) );
        _commandRouter.Register( "stylesheet",
            async () =>
        {
            if ( FirstRevisionStylesheet is { } css )
            {
                State.ActiveSide = BookSide.Revision;
                State.ActivePath = css;
                State.Scope = BookViewScope.CurrentHtml;
                State.ViewFor( BookSide.Revision, css ).Editor = EditorView.Code;
                State.Editor = EditorView.Code;
                await RefreshLiveAsync();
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
