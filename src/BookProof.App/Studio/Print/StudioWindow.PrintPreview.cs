namespace Vipl.BookProof.App;

// The print preview of the Print workspace (#446): a pane beside the revision that shows the print of the revision with
// its drafts and the project's profile, laid out again in the background once either changed.
public sealed partial class StudioWindow
{
    private readonly LatestOperation _printPreviewRefresh = new();
    private PrintPreviewPanel? _printPreview;

    /// <summary>The revision, its resources, documents and drafts, and the profile the shown or awaited print was asked for.</summary>
    private ( EditingSession? Session, Book? Book, long Resources, long Documents, int Drafts, string? Profile ) _printPreviewSource;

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
        return SourcePane( SourcePaneKind.Pdf, UiText.PrintPreviewCaption, PrintSettings.Profile.Name, panel, role: UiText.ReadOnly );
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
            return;
        }

        if ( !PrintEngine.IsSupported )
        {
            PrintPreview.ShowMessage( UiText.PrintPreviewNeedsDesktop );
            return;
        }

        var session = Session;
        var source = PrintSourceStamp();
        if ( source == _printPreviewSource )
            return;

        _printPreviewSource = source;
        var profile = PrintSettings.Profile;
        PrintPreview.ShowStale();
        PrintPreviewTask = _printPreviewRefresh.RunAsync( async work =>
        {
            await Task.Delay( Options.Print.RefreshMilliseconds, work.Token ).ConfigureAwait(false);
            PrintArtifacts artifacts;
            try
            {
                var snapshot = await session.CaptureRevisionWithDraftsAsync( work.Token ).ConfigureAwait(false);
                artifacts = await PrintEngine.RenderAsync( snapshot, profile, work.Token ).ConfigureAwait(false);
            }
            catch ( Exception error ) when ( error is not OperationCanceledException )
            {
                if ( work.IsCurrent && !_closed && ReferenceEquals( Session, session ) )
                {
                    PrintPreview.ShowMessage( UiText.Format( UiText.PrintPreviewFailed, error.Message ) );
                }

                return;
            }

            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, session ) )
                return;
            PrintPreview.Show( artifacts, profile );
        } );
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
            _ => plan.Step( view, command == PrintPreviewCommand.Next )
        } );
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
            _ => false
        };
    }

    private string? PrintPreviewUnavailable() => RevisionUnavailable() ?? ( PrintEngine.IsSupported ? null : UiText.PrintPreviewNeedsDesktop );

    /// <summary>Shows the view of the preview in the commands that state it.</summary>
    private void ShowPrintPreviewState()
    {
        foreach ( var command in _printCommands.Values.Where( command => command is { Checkable: true, Binding.Preview: not null } ) )
        {
            ShowCommandToggle( command.Id, PrintPreviewCommandState( command.Binding.Preview!.Value ) );
        }
    }
}
