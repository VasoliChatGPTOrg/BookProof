namespace Vipl.BookProof.App;

// The print preview of the Print workspace (#446): a pane beside the revision that shows the print of the revision with
// its drafts and the project's profile, laid out again in the background once either changed. Before and after (#591)
// lays out the print it is compared with too, by the same engine, and shows both at one scale.
public sealed partial class StudioWindow
{
    // Session: kept, the session's Changed refresh queues a new preview on this slot, and a preview is shown only for its own source stamp.
    private readonly LatestOperation _printPreviewRefresh = new();
    private PrintPreviewPanel? _printPreview;

    /// <summary>The revision, its resources, documents and drafts, and the profile the shown or awaited print was asked for.</summary>
    private ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) _printPreviewSource;

    /// <summary>What the print compared with was asked for from, while the view compares.</summary>
    private PrintBeforeSource? _printBeforeSource;

    /// <summary>The last print laid out of the revision and of what it is compared with, kept while their sources stay the same so that neither is laid out twice.</summary>
    private ( ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) Source, PrintArtifacts Print )? _laidOutPrint;

    private ( PrintBeforeSource Source, PrintArtifacts Print )? _laidOutBefore;

    /// <summary>What the print compared with depends on: what it is, the book it prints with its versions and drafts, and the profile it is laid out with.</summary>
    private readonly record struct PrintBeforeSource( EditingSession Session, PrintComparisonBasis Basis, Book Book, long Resources, long Documents, int Drafts, string Profile );

    /// <summary>The print compared with as asked for now: its source, the profile it is laid out with and what its caption calls it.</summary>
    private readonly record struct PrintBeforeRequest( PrintBeforeSource Source, PrintProfile Profile, string Caption );

    internal PrintPreviewPanel PrintPreview => _printPreview ??= BuildPrintPreview();

    /// <summary>Completes once the print asked for last is shown, refused or replaced by a newer request.</summary>
    internal Task PrintPreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the workspace shows the print preview: the Print workspace, over an open revision.</summary>
    private bool PrintPreviewOffered => ActiveWorkspace.Kind == WorkspaceKind.Print && State.Mode == WorkMode.Edit && Session.Project.After is not null;

    private PrintPreviewPanel BuildPrintPreview()
    {
        var panel = new PrintPreviewPanel( Options.Print );
        panel.ViewChanged += ShowPrintPreviewState;
        return panel;
    }

    /// <summary>The preview as a pane of the workspace. The panel outlives the rebuilds of the workspace, so its print, view and images stay.</summary>
    private Border PrintPreviewPane()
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
            case ContentControl host:
                host.Content = null;
                break;
        }

        QueuePrintPreview();
        return SourcePane( SourcePaneKind.Pdf, UiText.PrintPreviewCaption, PrintSettings.Profile.Name, panel, role: ControlsText.ReadOnly );
    }

    /// <summary>
    /// Lays the print out again once the revision, a draft or the profile changed while the preview is offered. The shown
    /// print stays, marked as updating, until the new one arrives; a result for a state that is no longer current is
    /// dropped, and leaving the workspace cancels the work.
    /// </summary>
    private void QueuePrintPreview()
    {
        if ( !PrintPreviewOffered )
        {
            _printPreviewRefresh.Cancel();
            _printPreviewSource = default;
            _printBeforeSource = null;
            return;
        }

        if ( !PrintEngine.IsSupported )
        {
            PrintPreview.ShowMessage( UiText.PrintPreviewNeedsDesktop );
            return;
        }

        var session = Session;
        var source = PrintSourceStamp();
        var before = PrintPreview.View.Compare ? PrintBeforeAsked() : null;
        if ( source == _printPreviewSource && before?.Source == _printBeforeSource )
            return;

        _printPreviewSource = source;
        _printBeforeSource = before?.Source;
        var profile = PrintSettings.Profile;
        var compare = PrintPreview.View.Compare;
        PrintPreview.ShowStale();
        PrintPreviewTask = _printPreviewRefresh.RunAsync( async work =>
        {
            await Task.Delay( Options.Print.RefreshMilliseconds, work.Token );
            PrintArtifacts artifacts;
            try
            {
                artifacts = _laidOutPrint is { } laidOut && laidOut.Source == source
                    ? laidOut.Print
                    : await PrintEngine.RenderAsync( await session.CaptureRevisionWithDraftsAsync( work.Token ), profile, work.Token );
            }
            catch ( Exception error ) when ( error is not OperationCanceledException )
            {
                if ( work.IsCurrent && !_closed && ReferenceEquals( Session, session ) )
                {
                    PrintPreview.ShowMessage( UiText.Format( UiText.PrintPreviewFailed, error.Message ) );
                }

                return;
            }

            _laidOutPrint = ( source, artifacts );
            var ( compared, note ) = before is { } asked ? await PrintBeforeAsync( session, asked, artifacts, work.Token ) : ( null, compare ? UiText.PrintCompareNoBasis : null );
            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, session ) )
                return;
            PrintPreview.Show( artifacts, profile, compared, note );
        } );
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
                    ? session.CaptureOriginal( cancellationToken ) ?? throw new BookOperationRefusedException( UiText.PrintCompareNoBasis )
                    : await session.CaptureRevisionWithDraftsAsync( cancellationToken );
                print = await PrintEngine.RenderAsync( book, asked.Profile, cancellationToken );
                _laidOutBefore = ( asked.Source, print );
            }

            return ( new( print, asked.Profile, asked.Source.Basis, asked.Caption, PrintComparison.Create( print.PageTexts, after.PageTexts ) ), null );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            return ( null, UiText.Format( UiText.PrintCompareFailed, error.Message ) );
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

        var earlier = PrintSettings.LastChange;
        switch ( PrintComparison.BasisFor( session.Project.Before is not null, earlier is not null ) )
        {
            case PrintComparisonBasis.Original:
                var original = session.Project.Before!;
                return new( new( session, PrintComparisonBasis.Original, original, original.Resources.Revision, original.AllDocuments.Sum( document => document.Revision ), 0,
                    PrintProfileFile.Serialize( PrintSettings.Profile ) ),
                    PrintSettings.Profile,
                    UiText.PrintCompareBeforeOriginal );
            case PrintComparisonBasis.EarlierProfile:
                var ( _, book, resources, documents, drafts, _ ) = PrintSourceStamp();
                return new( new( session, PrintComparisonBasis.EarlierProfile, book!, resources, documents, drafts, PrintProfileFile.Serialize( earlier!.Before ) ),
                    earlier.Before,
                    UiText.Format( UiText.PrintCompareBeforeProfile, earlier.Description ) );
            default:
                return null;
        }
    }

    /// <summary>What a print of the revision depends on, as it stands now: the book, its resources, documents and drafts, and the profile.</summary>
    private ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) PrintSourceStamp()
    {
        var session = Session;
        if ( session.Project.After is not { } book )
            return default;
        var drafts = session.Buffers.Where( buffer => buffer.Modified ).Aggregate( 0, ( stamp, buffer ) => HashCode.Combine( stamp, buffer.Path, buffer.Revision ) );
        return ( session, book, book.Resources.Revision, book.AllDocuments.Sum( document => document.Revision ), drafts, State.PrintProfile );
    }

    /// <summary>Changes what the preview shows; the profile, the book and the print stay as they are.</summary>
    private void RunPrintPreviewCommand( PrintPreviewCommand command )
    {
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
            _ => plan.Step( view, command == PrintPreviewCommand.Next )
        } );
        if ( command == PrintPreviewCommand.Compare )
        {
            // Comparing needs the print compared with; it is laid out in the background like the print itself.
            QueuePrintPreview();
        }

        GlobalStatus.Text = PrintPreview.Message ?? PrintPreview.StatusText;
    }

    /// <summary>Whether a preview command states what the view shows now.</summary>
    private bool PrintPreviewCommandState( PrintPreviewCommand command )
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
            _ => false
        };
    }

    private string? PrintPreviewUnavailable() => RevisionUnavailable() ?? ( PrintEngine.IsSupported ? null : UiText.PrintPreviewNeedsDesktop );

    /// <summary>Why Before and after cannot start comparing: the preview cannot be shown, or there is nothing to compare with. Comparing can always be stopped.</summary>
    private string? PrintCompareUnavailable() => PrintPreviewUnavailable()
        ?? ( PrintPreview.View.Compare || PrintBeforeAsked() is not null ? null : UiText.Format( UiText.PrintCompareNeedsBasis, PrintSetupText.PrintCommandCompare ) );

    /// <summary>Shows the view of the preview in the commands that state it.</summary>
    private void ShowPrintPreviewState()
    {
        foreach ( var command in _printCommands.Values.Where( command => command is { Checkable: true, Binding.Preview: not null } ) )
        {
            ShowCommandToggle( command.Id, PrintPreviewCommandState( command.Binding.Preview!.Value ) );
        }

        ShowPrintCompareAvailability();
    }

    /// <summary>Enables Before and after while there is something to compare with; otherwise its tooltip says what it needs.</summary>
    private void ShowPrintCompareAvailability()
    {
        const string command = "print-compare";
        var reason = CommandUnavailable( command );
        var tip = reason ?? CommandTip( command, PrintSetupText.PrintCommandCompare );
        foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
        {
            control.IsEnabled = reason is null;
            ToolTip.SetTip( control, tip );
            ToolTip.SetShowOnDisabled( control, true );
        }
    }
}
