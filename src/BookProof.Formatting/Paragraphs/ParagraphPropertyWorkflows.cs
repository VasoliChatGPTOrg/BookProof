using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>The paragraphs a property dialog was opened for, as the workspace captured them.</summary>
public interface IParagraphDialogTarget
{
    ParagraphSelection Selection { get; }

    /// <summary>The selected range of the document, when the selection covers more than the inspected paragraph.</summary>
    DocumentSelection? Range { get; }

    /// <summary>The document as the workspace shows it, read when the dialog needs the paragraphs' formatting.</summary>
    DesignDocument Model { get; }

    /// <summary>Whether the document, its draft, the selection and the book are still the ones the dialog was opened for.</summary>
    bool IsCurrent { get; }
}

/// <summary>A paragraph property the dialog offers, with the caption the workspace shows for it.</summary>
public sealed record ParagraphPropertyCaption( string Property, string Label );

/// <summary>
/// The questions the paragraph property workflows ask their user. Every answer is the user's choice, or
/// <see langword="null"/> when the user cancelled; a dialog changes nothing itself.
/// </summary>
public interface IParagraphPropertyDialogs
{
    Task<ImmutableDictionary<string, string>?> PropertiesAsync( ParagraphFormatRequest request );

    Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( StyleUpdatePreview preview );

    Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( StyleSeed seed, string suggestedName );
}

/// <summary>
/// What the paragraph property workflows need from the workspace that hosts them beyond a style target: the edit
/// queue, the command refusal, the captured paragraphs and the one transaction that changes the selected paragraphs.
/// </summary>
public interface IParagraphPropertyHost : IStyleSelectionHost
{
    /// <summary>The properties the paragraph dialog offers, in the order and with the captions the workspace shows.</summary>
    IReadOnlyList<ParagraphPropertyCaption> ParagraphProperties { get; }

    /// <summary>Runs a workflow that changes sources; the newest wins and a superseded ticket stops being current.</summary>
    Task RunAsync( Func<LatestOperation.Ticket, Task> workflow );

    /// <summary>Whether <paramref name="command"/> is unavailable now; the host shows the reason.</summary>
    bool Refused( string command );

    IParagraphDialogTarget CaptureParagraphs();

    /// <summary>Runs the edit and reports expected workspace failures, returning false when the edit failed.</summary>
    Task<bool> TryEditParagraphsAsync( Func<Task> edit );
}

/// <summary>
/// Applies paragraph commands to the current range. Dialog answers are valid only while their captured
/// document and selection remain current.
/// </summary>
public sealed class ParagraphPropertyWorkflows( IParagraphPropertyHost host, IParagraphPropertyDialogs dialogs )
{
    /// <summary>The command that opens the direct paragraph formatting dialog.</summary>
    public const string PropertiesCommand = "paragraph-properties";
    public const string TagPrefix = "paragraph-tag:";
    public const string LineSpacingPrefix = "line-spacing:";
    private const string PageBreakCommand = "insert-page-break";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Breaks { get; } = [ ( PageBreakCommand, "RibbonPageBreak", "page-break" ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Properties { get; } = [ ( PropertiesCommand, "DirectParagraphFormatting", "settings" ) ];

    private static readonly ImmutableArray<( string Command, string Alignment )> Alignments =
    [
        ( "align-left", "left" ), ( "align-center", "center" ), ( "align-right", "right" ), ( "justify", "justify" )
    ];

    public static ImmutableArray<string> AlignmentIds { get; } = [ .. Alignments.Select( entry => entry.Command ) ];

    public void Register<T>( CommandRegistry<T> router, Func<bool> canApply ) where T : ICommandDeclaration
    {
        router.Register( PropertiesCommand, EditPropertiesAsync, Unavailable );
        router.Register( [ .. AlignmentIds ], AlignAsync, _ => Unavailable() );
        router.RegisterPrefix( TagPrefix, RetagAsync, Unavailable );
        router.RegisterPrefix( LineSpacingPrefix, LineSpacingAsync, Unavailable );
        router.Register( PageBreakCommand, InsertPageBreakAsync, Unavailable );
        return;

        string? Unavailable() => canApply() ? null : FormattingText.SelectAWritableRevisionParagraphFirst;
    }

    private readonly BookStyleTargets _targets = new( host );

    private async Task ChangeSelectedParagraphsAsync( string command, Func<ParagraphSelection, ImmutableArray<int>, Task> change, string status )
    {
        if ( host.Refused( command ) )
            return;
        var target = _targets.Capture();
        var paragraphs = host.CaptureParagraphs();
        var selection = paragraphs.Selection;
        var indices = paragraphs.Model.SelectedBlockIndices( paragraphs.Range, selection.Index );
        if ( await host.TryEditParagraphsAsync( () => change( selection, indices ) ) )
        {
            await _targets.CompleteAsync( target, status );
        }
    }

    private Task AlignAsync( string command ) =>
        ChangeSelectedParagraphsAsync( command,
            ( selection, indices ) => host.Session.AlignParagraphsAsync( selection, indices, Alignments.Single( entry => entry.Command == command ).Alignment ),
            FormattingText.ParagraphAlignmentApplied );

    private Task RetagAsync( string command ) =>
        ChangeSelectedParagraphsAsync( command,
            ( selection, indices ) => host.Session.RetagParagraphsAsync( selection, indices, command[ TagPrefix.Length .. ] ), FormattingText.ParagraphTagChanged );

    private Task LineSpacingAsync( string command ) =>
        ApplyPropertiesAsync( command, new()
        {
            [ CssProperties.LineHeight ] = command[ LineSpacingPrefix.Length .. ]
        }, FormattingText.LineSpacingApplied );

    // EPUB 2 readers use page-break-before. Both properties request the same layout break.
    private Task InsertPageBreakAsync() =>
        ApplyPropertiesAsync( PageBreakCommand, new()
        {
            [ CssProperties.BreakBefore ] = "page",
            [ CssProperties.PageBreakBefore ] = "always"
        }, FormattingText.PageBreakInserted );

    private Task ApplyPropertiesAsync( string command, Dictionary<string, string> properties, string status ) =>
        ChangeSelectedParagraphsAsync( command,
            ( selection, indices ) => host.Session.ApplyParagraphPropertiesAsync( selection, indices, properties ), status );

    public Task EditPropertiesAsync() => host.RunAsync( async work =>
    {
        if ( host.Refused( PropertiesCommand ) )
            return;
        var target = host.CaptureParagraphs();
        var model = target.Model;
        var indices = model.SelectedBlockIndices( target.Range, target.Selection.Index );
        var formatting = ParagraphFormatting.ReadBlocks( model, indices );
        var classes = indices.Select( index => model.Blocks[ index ].ClassList.ToArray() ).ToArray();
        var layer = classes.Any( tokens => tokens.Any( DirectFormatting.OwnsClass ) )
            ? DirectFormattingLayer.Read( host.Session.Project.After!, work.Token ) : null;
        HashSet<string> local = layer is null ? [] : classes.SelectMany( tokens => layer.PropertiesFor( tokens ).Keys ).ToHashSet( StringComparer.Ordinal );
        var fields = host.ParagraphProperties
            .Select( field => new ParagraphFormatField( field.Property, field.Label, formatting.Values[ field.Property ].Value,
                formatting.Values[ field.Property ].Mixed, local.Contains( field.Property ) ) )
            .ToImmutableArray();
        var requested = await dialogs.PropertiesAsync( new( formatting.Count, fields ) );
        if ( requested is null || !work.IsCurrent || !StillAsked( target ) )
            return;
        var inherit = requested.Count > 0 && requested.All( pair => pair.Value == string.Empty && local.Contains( pair.Key ) );
        await ChangeSelectedParagraphsAsync( PropertiesCommand,
            ( selected, blocks ) => inherit
                ? host.Session.ClearParagraphPropertiesAsync( selected, blocks, requested.Keys.ToImmutableHashSet( StringComparer.Ordinal ), work.Token )
                : host.Session.ApplyParagraphPropertiesAsync( selected, blocks, requested, work.Token ),
            FormattingText.DirectParagraphFormattingApplied );
    } );

    public Task UpdateStyleAsync( string styleId ) => host.RunAsync( async work =>
    {
        if ( host.Refused( StyleCommands.Update ) )
            return;
        var target = host.CaptureParagraphs();
        var preview = host.Session.PreviewStyleUpdate( target.Selection, styleId, target.Range, work.Token );
        var changes = await dialogs.StyleUpdateAsync( preview );
        if ( changes is null || !work.IsCurrent || !StillAsked( target ) )
            return;
        await host.Session.UpdateStyleFromSelectionAsync( preview, changes, work.Token );
        host.StyleSelection = target.Selection with
        {
            Revision = host.Session.Open( target.Selection.Side, target.Selection.Path ).Revision
        };
        await host.RefreshAsync( true );
        host.Report( ControlsText.Format( FormattingText.NamedStyleUpdatedFromSelection, preview.Name ) );
    } );

    /// <summary>
    /// Creates a new style from the checked local properties of the selected paragraphs. The paragraphs and the
    /// existing styles stay as they are; cancelling leaves the book untouched.
    /// </summary>
    public Task CreateStyleAsync() => host.RunAsync( async work =>
    {
        if ( host.Refused( StyleCommands.FromSelection ) )
            return;
        var target = host.CaptureParagraphs();
        var seed = host.Session.PreviewStyleFromSelection( target.Selection, FormattingText.NewStyle, target.Range, work.Token );
        var choice = await dialogs.StyleFromSelectionAsync( seed, ControlsText.Format( FormattingText.StyleFromSelectionName, BookStyles.DisplayName( seed.Template ) ) );
        if ( choice is null || !work.IsCurrent || !StillAsked( target ) )
            return;
        var created = await host.Session.CreateStyleFromSelectionAsync( seed, choice.Name, choice.Properties, work.Token );
        host.SelectedStyleId = created.Id;
        await host.RefreshAsync( true );
        host.Report( ControlsText.Format( FormattingText.StyleCreatedFromSelection, BookStyles.DisplayName( created ), created.Selector ) );
    } );

    /// <summary>Tells the user when the paragraphs changed while the dialog was open, so the answer is not applied elsewhere.</summary>
    private bool StillAsked( IParagraphDialogTarget target )
    {
        if ( target.IsCurrent )
            return true;
        host.Report( FormattingText.DirectParagraphTargetChanged );
        return false;
    }
}
