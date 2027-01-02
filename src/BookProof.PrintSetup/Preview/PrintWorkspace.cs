using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

/// <summary>Owns preview rendering, comparison, preflight and output for one workspace across session changes.</summary>
public sealed partial class PrintWorkspace( IPrintWorkspaceHost host ) : IDisposable
{
    private EditingSession Session => host.Session;

    private PrintSettingsPanel PrintSettings => host.Settings;

    public void Cancel()
    {
        StopPreview();
        _printOutput.Cancel();
        _printPreviewSource = default;
        _printBeforeSource = null;
    }

    /// <summary>Gives up the layout the preview waits for (#418). It starts again with the next change, or when the preview is opened anew.</summary>
    private void StopLayout()
    {
        StopPreview();
        PrintPreview.ShowMessage( PrintSetupText.PrintPreviewStopped );
    }

    private void StopPreview()
    {
        _awaitedStatus = null;
        _refreshRange = null;
        _priority.Cancel();
        _printPreviewRefresh.Cancel();
    }

    public void Dispose()
    {
        _refreshRange = null;
        _priority.Dispose();
        _printPreviewRefresh.Dispose();
        _printOutput.Dispose();
        _printing.Dispose();
        _printPreview?.Dispose();
    }

    // Session: kept, the session's Changed refresh queues a new preview on this slot, and a preview is shown only for its own source stamp.
    private readonly LatestOperation _printPreviewRefresh = new();
    private PrintPreviewPanel? _printPreview;
    // Session: kept, a part of a preview is shown only for the source stamp of that preview.
    private readonly LatestOperation _priority = new();
    private PrintPosition? _requested;
    private PrintPosition? _editorPosition;
    private Book? _editorBook;
    private Func<Task>? _refreshRange;
    private ImmutableArray<string> _previewDocuments = [];
    // What a preview command reported while a print was still being laid out; the print it waits for replaces it.
    private string? _awaitedStatus;

    /// <summary>The revision, its resources, documents and drafts, and the profile the shown or awaited print was asked for.</summary>
    private ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) _printPreviewSource;

    /// <summary>What the print compared with was asked for from, while the view compares.</summary>
    private PrintBeforeSource? _printBeforeSource;

    /// <summary>The last print laid out of the revision and of what it is compared with, kept while their sources stay the same so that neither is laid out twice.</summary>
    private ( ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) Source, PrintArtifacts Print )? _laidOutPrint;

    private ( PrintBeforeSource Source, PrintArtifacts Print )? _laidOutBefore;

    /// <summary>The project's profile read last and the part of it that a print is laid out from; none where there is no readable one.</summary>
    private ( string? Stored, string? Layout ) _laidOutProfile;

    /// <summary>What the print compared with depends on: what it is, the book it prints with its versions and drafts, and the profile it is laid out with.</summary>
    private readonly record struct PrintBeforeSource( EditingSession Session, PrintComparisonBasis Basis, Book Book, long Resources, long Documents, int Drafts, string Profile );

    /// <summary>The print compared with as asked for now: its source, the profile it is laid out with and what its caption calls it.</summary>
    private readonly record struct PrintBeforeRequest( PrintBeforeSource Source, PrintProfile Profile, string Caption );

    public PrintPreviewPanel PrintPreview => _printPreview ??= BuildPrintPreview();

    /// <summary>Completes once the print asked for last is shown, refused or replaced by a newer request.</summary>
    public Task PrintPreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the workspace shows the print preview: the Print workspace, over an open revision.</summary>
    private bool PrintPreviewOffered => host.PreviewOffered;

    /// <summary>Reuse the live panel and its view when either host rebuilds the workspace layout.</summary>
    public PrintPreviewPanel PreparePreviewPane()
    {
        var panel = PrintPreview;
        switch ( panel.Parent )
        {
            case Panel parent:
                parent.Children.Remove( panel );
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
            case ContentControl container:
                container.Content = null;
                break;
        }

        QueuePrintPreview();
        return panel;
    }

    private PrintPreviewPanel BuildPrintPreview()
    {
        var panel = new PrintPreviewPanel( host.Options );
        panel.PageRequested += position =>
        {
            var changedChapter = position?.Path != _requested?.Path;
            _requested = position;
            if ( HasCurrentRange )
            {
                _priority.Cancel();
            }
            else if ( changedChapter && panel.View.Surface == PrintPreviewSurface.Pages && _refreshRange is { } refresh )
            {
                _ = refresh();
            }
        };
        panel.SourceRequested += OpenChangeSource;
        panel.ViewChanged += host.ViewChanged;
        return panel;
    }

    /// <summary>
    /// Lays the print out again once the revision, a draft or the profile changed while the preview is offered. The shown
    /// print stays, marked as updating, until the new one arrives; a result for a state that is no longer current is
    /// dropped, and leaving the workspace cancels the work.
    /// </summary>
    public void QueuePrintPreview()
    {
        if ( !PrintPreviewOffered )
        {
            StopPreview();
            _printPreviewSource = default;
            _printBeforeSource = null;
            return;
        }

        if ( !host.IsSupported )
        {
            PrintPreview.ShowMessage( PrintSetupText.PrintPreviewNeedsDesktop );
            return;
        }

        PrintPreview.ShowRange( PrintOutputRange.Read( PrintSettings.Profile ) );
        var session = Session;
        PrintPreview.Rulers.Show( session.Workspace.ShowRuler ? PrintSettingsPanel.UnitOf( PrintSettings.Profile ) : null );
        var source = PrintSourceStamp();
        var before = PrintPreview.View.Compare ? PrintBeforeAsked() : null;
        var editor = EditorPosition( session );
        var pendingChapter = _priority.IsRunning && _requested?.Path == editor?.Path;
        // The place in the preview outlives a visit to another workspace (#757), unless the editor went elsewhere there.
        var moved = editor != _editorPosition || source.Book != _editorBook;
        _editorPosition = editor;
        _editorBook = source.Book;
        if ( moved )
        {
            _requested = editor;
        }
        if ( source == _printPreviewSource && before?.Source == _printBeforeSource )
        {
            if ( !moved || PrintPreview.View is not { Compare: false, Surface: PrintPreviewSurface.Pages } )
                return;
            if ( ( !PrintPreview.Stale || HasCurrentRange ) && PrintPreview.Artifacts?.PageFor( editor ) is { } page )
            {
                _priority.Cancel();
                PrintPreview.Change( ( view, plan ) => plan.Go( view, page ) );
            }
            else if ( !pendingChapter && _refreshRange is { } refresh )
            {
                _ = refresh();
            }

            return;
        }

        _refreshRange = null;
        _priority.Cancel();

        _previewDocuments = [];
        _printPreviewSource = source;
        _printBeforeSource = before?.Source;
        var profile = PrintSettings.Profile;
        var compare = PrintPreview.View.Compare;
        PrintPreview.ShowStale();
        PrintPreviewTask = _printPreviewRefresh.RunAsync( async work =>
        {
            await Task.Delay( host.Options.RefreshMilliseconds, work.Token );
            PrintArtifacts artifacts;
            try
            {
                if ( _laidOutPrint is { } laidOut && laidOut.Source == source )
                {
                    artifacts = laidOut.Print;
                }
                else
                {
                    using var running = host.BeginWork( PrintWork.LayingOut, PrintSetupText.PrintWorkLayingOut, StopLayout );
                    var snapshot = await session.CaptureRevisionWithDraftsAsync( work.Token );
                    if ( !work.IsCurrent || host.Closed || source != PrintSourceStamp() )
                        return;
                    if ( !compare && PrintPreview.View.Surface == PrintPreviewSurface.Pages && IsLongBook( snapshot ) )
                    {
                        _refreshRange = () => _priority.RunAsync( async request =>
                        {
                            var range = PreviewRange( snapshot, _requested );
                            if ( range is null )
                                return;
                            var draft = await TryPreviewAsync( range, profile, request.Token );
                            if ( request.IsCurrent && work.IsCurrent && !host.Closed && source == PrintSourceStamp()
                                && PrintPreview.View.Surface == PrintPreviewSurface.Pages
                                && draft is { PageCount: > 0, PagesPdf.IsDefaultOrEmpty: false } )
                            {
                                _previewDocuments = range.ReadingOrder;
                                PrintPreview.Show( draft, profile, partialPreview: true, position: _requested );
                                ReplaceAwaitedStatus( true );
                            }
                        } );
                        await _refreshRange();
                    }

                    work.Token.ThrowIfCancellationRequested();
                    artifacts = await host.RenderAsync( snapshot, profile, work.Token );
                }
            }
            catch ( Exception error ) when ( error is not OperationCanceledException )
            {
                if ( !work.IsCurrent || host.Closed || !ReferenceEquals( Session, session ) )
                    return;
                _refreshRange = null;
                _priority.Cancel();
                PrintPreview.ShowMessage( ControlsText.Format( PrintSetupText.PrintPreviewFailed, error.Message ) );
                ReplaceAwaitedStatus( false );
                return;
            }

            if ( !work.IsCurrent || host.Closed || source != PrintSourceStamp() )
                return;
            _refreshRange = null;
            _priority.Cancel();
            _laidOutPrint = ( source, artifacts );
            var ( compared, note ) = before is { } asked ? await PrintBeforeAsync( session, asked, artifacts, work.Token ) : ( null, compare ? PrintSetupText.PrintCompareNoBasis : null );
            if ( !work.IsCurrent || host.Closed || source != PrintSourceStamp() )
                return;
            PrintPreview.Show( artifacts, profile, compared, note, position: _requested );
            ReplaceAwaitedStatus( false );
        } );
    }

    /// <summary>States in the status line what the preview shows, or that it is being prepared, after a preview command.</summary>
    private void ReportView()
    {
        var status = PrintPreview.Message ?? PrintPreview.StatusText;
        host.Report( status );
        _awaitedStatus = PrintPreviewTask.IsCompleted ? null : status;
    }

    /// <summary>
    /// Issue #688 (preview readiness): a command that ran while a print was being laid out said so in the status line. Once
    /// the print is shown, the line states what it shows, unless something else has been reported in the meantime.
    /// </summary>
    /// <param name="partial">Whether only a part of the print is shown, and the rest is still awaited.</param>
    private void ReplaceAwaitedStatus( bool partial )
    {
        if ( _awaitedStatus is null )
            return;
        if ( host.Status != _awaitedStatus )
        {
            _awaitedStatus = null;
            return;
        }

        ReportView();
        _awaitedStatus = partial ? _awaitedStatus : null;
    }

    /// <summary>
    /// The print compared with, laid out by the same engine as the print itself, or why it could not be made. The Original
    /// and the earlier profile are only read.
    /// </summary>
    private async Task<( PrintComparisonPrint? Print, string? Note )> PrintBeforeAsync( EditingSession session, PrintBeforeRequest asked, PrintArtifacts after, CancellationToken cancellationToken )
    {
        try
        {
            PrintArtifacts print;
            if ( _laidOutBefore is { } laidOut && laidOut.Source == asked.Source )
            {
                print = laidOut.Print;
            }
            else
            {
                var book = asked.Source.Basis == PrintComparisonBasis.Original
                    ? session.CaptureOriginal( cancellationToken ) ?? throw new BookOperationRefusedException( PrintSetupText.PrintCompareNoBasis )
                    : await session.CaptureRevisionWithDraftsAsync( cancellationToken );
                print = await host.RenderAsync( book, asked.Profile, cancellationToken );
                cancellationToken.ThrowIfCancellationRequested();
                _laidOutBefore = ( asked.Source, print );
            }

            return ( new( print, asked.Profile, asked.Source.Basis, asked.Caption, PrintComparison.Create( print.PageTexts, after.PageTexts ) ), null );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            return ( null, ControlsText.Format( PrintSetupText.PrintCompareFailed, error.Message ) );
        }
    }

    /// <summary>
    /// What the print of the revision can be compared with now: the Original with the same profile, or else the revision
    /// with the profile before its last change; null when the project has neither.
    /// </summary>
    private PrintBeforeRequest? PrintBeforeAsked()
    {
        var session = Session;
        if ( session.Project.After is null )
            return null;

        var earlier = PrintSettings.LastLayoutChange;
        switch ( PrintComparison.BasisFor( session.Project.Before is not null, earlier is not null ) )
        {
            case PrintComparisonBasis.Original:
                var original = session.Project.Before!;
                return new( new( session, PrintComparisonBasis.Original, original, original.Resources.Revision, original.AllDocuments.Sum( document => document.Revision ), 0,
                    LayoutOf( PrintSettings.Profile ) ),
                    PrintSettings.Profile,
                    PrintSetupText.PrintCompareBeforeOriginal );
            case PrintComparisonBasis.EarlierProfile:
                var ( _, book, resources, documents, drafts, _ ) = PrintSourceStamp();
                return new( new( session, PrintComparisonBasis.EarlierProfile, book!, resources, documents, drafts, LayoutOf( earlier!.Before ) ),
                    earlier.Before,
                    ControlsText.Format( PrintSetupText.PrintCompareBeforeProfile, earlier.Description ) );
            default:
                return null;
        }
    }

    /// <summary>
    /// What a print of the revision depends on, as it stands now: the book, its resources, documents and drafts, and the profile
    /// without the range of pages an output writes, which the layout does not read (#418).
    /// </summary>
    private ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) PrintSourceStamp()
    {
        var session = Session;
        if ( session.Project.After is not { } book )
            return default;
        var drafts = session.Buffers.Where( buffer => buffer.Modified ).Aggregate( 0, ( stamp, buffer ) => HashCode.Combine( stamp, buffer.Path, buffer.Revision ) );
        return ( session, book, book.Resources.Revision, book.AllDocuments.Sum( document => document.Revision ), drafts, LayoutOf( session.Workspace.PrintProfile ) );
    }

    /// <summary>
    /// The part of the project's profile that a print is laid out from, read again only when that profile changed. A project without
    /// one is laid out with the profile the inspector shows, which it keeps with the first setting that is stated: when that
    /// is the range, the print is still the same.
    /// </summary>
    private string LayoutOf( string? stored )
    {
        if ( stored != _laidOutProfile.Stored )
        {
            _laidOutProfile = ( stored, PrintProfileFile.Restore( stored ) is { } profile ? LayoutOf( profile ) : null );
        }

        return _laidOutProfile.Layout ?? LayoutOf( PrintSettings.Profile );
    }

    private static string LayoutOf( PrintProfile profile ) => PrintProfileFile.Serialize( PrintOutputRange.Without( profile ) );

    /// <summary>Changes what the preview shows; the profile, the book and the print stay as they are.</summary>
    public void RunPrintPreviewCommand( PrintPreviewCommand command )
    {
        if ( command is PrintPreviewCommand.Next or PrintPreviewCommand.Previous && TryStepBeyondRange( command == PrintPreviewCommand.Next ) )
            return;

        PrintPreview.Change( ( view, plan ) => command switch
        {
            PrintPreviewCommand.Single => view with
            {
                Arrangement = PrintPreviewArrangement.Single
            },
            PrintPreviewCommand.Facing => view with
            {
                Arrangement = PrintPreviewArrangement.Facing
            },
            PrintPreviewCommand.Multiple => view with
            {
                Arrangement = PrintPreviewArrangement.Multiple
            },
            PrintPreviewCommand.FitPage => view with
            {
                Zoom = PrintPreviewZoom.FitPage
            },
            PrintPreviewCommand.ActualSize => view with
            {
                Zoom = PrintPreviewZoom.ActualSize
            },
            PrintPreviewCommand.Guides => view with
            {
                Guides = !view.Guides
            },
            PrintPreviewCommand.Pages => view with
            {
                Surface = PrintPreviewSurface.Pages
            },
            PrintPreviewCommand.Sheets => view with
            {
                Surface = PrintPreviewSurface.Sheets
            },
            PrintPreviewCommand.Compare => view with
            {
                Compare = !view.Compare
            },
            PrintPreviewCommand.Changes => view with
            {
                Changes = !view.Changes
            },
            _ => plan.Step( view, command == PrintPreviewCommand.Next )
        } );
        if ( command == PrintPreviewCommand.Compare )
        {
            // Comparing needs the print compared with; it is laid out in the background like the print itself.
            QueuePrintPreview();
        }

        ReportView();
    }

    /// <summary>Whether a preview command states what the view shows now.</summary>
    public bool PrintPreviewCommandState( PrintPreviewCommand command )
    {
        var view = PrintPreview.View;
        return command switch
        {
            PrintPreviewCommand.Single => view.Arrangement == PrintPreviewArrangement.Single,
            PrintPreviewCommand.Facing => view.Arrangement == PrintPreviewArrangement.Facing,
            PrintPreviewCommand.Multiple => view.Arrangement == PrintPreviewArrangement.Multiple,
            PrintPreviewCommand.FitPage => view.Zoom == PrintPreviewZoom.FitPage,
            PrintPreviewCommand.ActualSize => view.Zoom == PrintPreviewZoom.ActualSize,
            PrintPreviewCommand.Guides => view.Guides,
            PrintPreviewCommand.Pages => view.Surface == PrintPreviewSurface.Pages,
            PrintPreviewCommand.Sheets => view.Surface == PrintPreviewSurface.Sheets,
            PrintPreviewCommand.Compare => view.Compare,
            PrintPreviewCommand.Changes => view.Changes,
            _ => false
        };
    }

    public string? PrintPreviewUnavailable() => host.RevisionUnavailable() ?? ( host.IsSupported ? null : PrintSetupText.PrintPreviewNeedsDesktop );

    /// <summary>Why Before and after cannot start comparing: the preview cannot be shown, or there is nothing to compare with. Comparing can always be stopped.</summary>
    public string? PrintCompareUnavailable() => PrintPreviewUnavailable()
        ?? ( PrintPreview.View.Compare || PrintBeforeAsked() is not null ? null : ControlsText.Format( PrintSetupText.PrintCompareNeedsBasis, PrintSetupText.PrintCommandCompare ) );
}
