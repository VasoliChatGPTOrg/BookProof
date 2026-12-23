using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>
/// The second view of a split document (#623) in Code, in Design or in both. It shows the document's one draft and shares its history. Its split remembers a caret, a selection and a place of its own. Its Design is
/// for reading and copying: the first view and Code edit the draft, so the Design selection and its synchronization keep one owner.
/// </summary>
internal sealed class SecondDocumentView : IDisposable
{
    private readonly IDocumentSplitHost _host;
    private readonly DocumentSplitView _split;
    private readonly List<Action> _release = [];
    private readonly SuppressionScope _moving = new();

    // Session: kept, the view ends with the pane that a new session replaces.
    private readonly LatestOperation _redraw = new();
    private readonly ContentControl _preview = new();
    private readonly TextBlock _validity = SplitSurface.ValidityNote();
    private RenderedDesignDocument? _document;
    private IDisposable? _viewport;
    private bool _queued;

    public SecondDocumentView( IDocumentSplitHost host, SourceBuffer buffer, DocumentSplitView split )
    {
        ( _host, Buffer, _split ) = ( host, buffer, split );
        if ( split.View != EditorView.Split )
        {
            Place.ActiveSubview = split.View;
        }

        if ( split.View != EditorView.Design )
        {
            Code = host.CreateCodeView( buffer, _release.Add );
            // In the whole book the reader can have gone on in another document meanwhile.
            Code.TextArea.GotFocus += ( _, _ ) => host.ActivateBookSource( buffer.Side, buffer.Path );
            host.Linked.WorkBeside( buffer, Code, Place, _release.Add );
            Code.TextArea.TextView.ScrollOffsetChanged += ( _, _ ) => Follow( EditorView.Code );
            Lead( Code, EditorView.Code );
        }

        if ( split.View != EditorView.Code )
        {
            Draw();
            Lead( _preview, EditorView.Design );
            buffer.Changed += FollowDraft;
            _release.Add( () => buffer.Changed -= FollowDraft );
        }

        Content = Arrange();
    }

    public SourceBuffer Buffer { get; }

    public EditorView Shown => _split.View;

    public Control Content { get; }

    public NativeCodeEditor? Code { get; private set; }

    private DocumentViewState Place => _split.Second;

    private ScrollViewer? Design => _preview.Content as ScrollViewer;

    /// <summary>The same choice links the halves of the pane's own Split.</summary>
    private bool Linked => _host.Session.Workspace.IsSplitScrollLinked( Buffer.Side );

    public void Focus()
    {
        if ( Place.ActiveSubview == EditorView.Code && Code is { } code )
        {
            code.TextArea.Focus();
        }
        else
        {
            Design?.Focus();
        }
    }

    /// <summary>Remembers the caret, the selection and the place of this view in its split.</summary>
    public void Capture()
    {
        // The draft of a renamed document or of a project that was closed has no place to remember.
        if ( !ReferenceEquals( _host.Session.FindBuffer( Buffer.Side, Buffer.Path ), Buffer ) )
            return;
        if ( Code is { Bounds.Height: > 0 } code )
        {
            _host.Linked.CapturePlace( Buffer, code, Place );
        }

        if ( Design is { Bounds.Height: > 0, Content: DocumentFlowPanel flow } design && _document is { } document )
        {
            Place.DesignReading = flow.ReadPosition( design.Offset.Y, document.DesignBlocks );
        }

        Place.Reading = ( Place.ActiveSubview == EditorView.Code ? Place.CodeReading : Place.DesignReading ) ?? Place.Reading;
    }

    /// <summary>Shows what the split remembers, once the view is laid out.</summary>
    public void Restore()
    {
        var independent = _split.View == EditorView.Split && !Linked;
        using ( _moving.Enter() )
        {
            if ( Code is { } code )
            {
                _host.Linked.RestorePlace( Buffer, code, Place, DocumentViewport.PlaceIn( Place, EditorView.Code, independent ) );
            }

            if ( DocumentViewport.PlaceIn( Place, EditorView.Design, independent ) is { } reading && _host.Linked.BlockOf( Buffer, reading.Location ) is { } block )
            {
                _document?.ScrollDesignBlock( Design, block, reading.Fraction, reading.OffBand );
            }

            Content.UpdateLayout();
        }

        FollowLeader();
    }

    public void Dispose()
    {
        Capture();
        foreach ( var step in _release )
        {
            step();
        }

        _redraw.Dispose();
        _viewport?.Dispose();
        _document?.Dispose();
        Code = null;
    }

    private Control Arrange()
    {
        if ( Code is { } code && _split.View == EditorView.Code )
            return code;
        var design = SplitSurface.Preview( _preview, _validity );
        if ( Code is not { } half )
            return design;
        // The halves stand across the split, so that neither becomes a narrow strip.
        LinkedSplitLayout layout = new( _split.Orientation == DocumentSplitOrientation.Right,
            Place.SplitRatio,
            half,
            design,
            ratio => Place.SplitRatio = DocumentViewState.NormalizeSplit( ratio ) );
        _release.Add( layout.Dispose );
        return layout.Grid;
    }

    /// <summary>The half that the reader works in leads the other one.</summary>
    private void Lead( Control half, EditorView renderer )
    {
        half.AddHandler( InputElement.PointerPressedEvent, Take, RoutingStrategies.Tunnel, true );
        half.AddHandler( InputElement.PointerWheelChangedEvent, Take, RoutingStrategies.Tunnel, true );
        // The wheel over the other half leaves the keyboard here.
        half.AddHandler( InputElement.KeyDownEvent, Take, RoutingStrategies.Tunnel, true );
        half.AddHandler( InputElement.GotFocusEvent, Take, RoutingStrategies.Bubble, true );
        return;

        void Take( object? sender, RoutedEventArgs args ) => Place.ActiveSubview = renderer;
    }

    /// <summary>The other half follows the leading one after the scrolling of one dispatcher turn.</summary>
    private void Follow( EditorView moved )
    {
        if ( _queued || _moving.Suppressed || _split.View != EditorView.Split || Place.ActiveSubview != moved )
            return;
        _queued = true;
        Dispatcher.UIThread.Post( () =>
        {
            _queued = false;
            FollowLeader();
        }, DispatcherPriority.Background );
    }

    private void FollowLeader()
    {
        if ( Code is not { } code || Design is not { } design || _document is not { IsCurrent: true } document || !Linked || Buffer.Error is not null )
            return;
        Capture();
        if ( Place.Reading is not { Location.BlockIndex: { } block } reading || document.RealizeBlock( block ) is not { } target )
            return;
        using ( _moving.Enter() )
        {
            if ( Place.ActiveSubview == EditorView.Code )
            {
                Place.DesignReading = LinkedEditors.ShowInDesign( reading, target, design, document.Model );
            }
            else
            {
                Place.CodeReading = _host.Linked.ShowInCode( reading, Buffer, document.Model, target, code ) ?? Place.CodeReading;
            }

            Content.UpdateLayout();
        }
    }

    private void FollowDraft( object? sender, EventArgs args )
    {
        SplitSurface.ShowValidity( _validity, [ Buffer ], stale: false );
        _host.Events.Start( () => _redraw.RunAsync( RedrawAsync ) );
        return;

        async Task RedrawAsync( LatestOperation.Ticket ticket )
        {
            await _host.WaitForPauseAsync( ticket.Token );
            if ( !ticket.IsCurrent )
                return;
            Capture();
            Draw();
            Content.UpdateLayout();
            Restore();
        }
    }

    /// <summary>Draws the last valid draft.</summary>
    private void Draw()
    {
        _viewport?.Dispose();
        _document?.Dispose();
        _document = new( Buffer, _host.Session.BookFor( Buffer.Side ) );
        ( var design, _viewport ) = _host.DrawDesign( _document );
        design.Name = "StudioSecondDesignView";
        design.Focusable = true;
        design.ScrollChanged += ( _, _ ) => Follow( EditorView.Design );
        AutomationProperties.SetName( design, DocumentSplitPresenter.Identity( Buffer ) );
        _preview.Content = design;
        SplitSurface.ShowValidity( _validity, [ Buffer ], stale: false );
    }
}
