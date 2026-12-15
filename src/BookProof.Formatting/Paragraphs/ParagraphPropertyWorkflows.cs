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
public interface IParagraphPropertyHost : IStyleTargetHost
{
    string SelectedStyleId { get; set; }

    /// <summary>The properties the paragraph dialog offers, in the order and with the captions the workspace shows.</summary>
    IReadOnlyList<ParagraphPropertyCaption> ParagraphProperties { get; }

    /// <summary>Runs a workflow that changes sources; the newest wins and a superseded ticket stops being current.</summary>
    Task RunAsync( Func<LatestOperation.Ticket, Task> workflow );

    /// <summary>Whether <paramref name="command"/> is unavailable now; the host shows the reason.</summary>
    bool Refused( string command );

    IParagraphDialogTarget CaptureParagraphs();

    /// <summary>
    /// Applies <paramref name="change"/> to the paragraphs the selection covers as one undoable transaction, shows the
    /// result and reports <paramref name="status"/>; an expected failure is shown instead.
    /// </summary>
    Task ChangeSelectedParagraphsAsync( string command, Func<ParagraphSelection, ImmutableArray<int>, Task> change, string status );
}

/// <summary>
/// The workflows that ask which paragraph properties to change: direct formatting of the selected paragraphs, updating
/// a named style from them and creating a style from them. Each asks first and changes the book only when the answer
/// still belongs to the paragraphs it was asked for.
/// </summary>
public sealed class ParagraphPropertyWorkflows( IParagraphPropertyHost host, IParagraphPropertyDialogs dialogs )
{
    /// <summary>The command that opens the direct paragraph formatting dialog.</summary>
    public const string PropertiesCommand = "paragraph-properties";

    public Task EditPropertiesAsync() => host.RunAsync( async work =>
    {
        if ( host.Refused( PropertiesCommand ) )
            return;
        var target = host.CaptureParagraphs();
        var formatting = ParagraphFormatting.Read( target.Model, target.Range, target.Selection.Index );
        var fields = host.ParagraphProperties
            .Select( field => new ParagraphFormatField( field.Property, field.Label, formatting.Values[ field.Property ].Value, formatting.Values[ field.Property ].Mixed ) )
            .ToImmutableArray();
        var requested = await dialogs.PropertiesAsync( new( formatting.Count, fields ) );
        if ( requested is null || !work.IsCurrent || !StillAsked( target ) )
            return;
        await host.ChangeSelectedParagraphsAsync( PropertiesCommand,
            ( selected, indices ) => host.Session.ApplyParagraphPropertiesAsync( selected, indices, requested, work.Token ), FormattingText.DirectParagraphFormattingApplied );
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
        host.Report( FormattingText.Format( FormattingText.NamedStyleUpdatedFromSelection, preview.Name ) );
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
        var choice = await dialogs.StyleFromSelectionAsync( seed, FormattingText.Format( FormattingText.StyleFromSelectionName, BookStyles.DisplayName( seed.Template ) ) );
        if ( choice is null || !work.IsCurrent || !StillAsked( target ) )
            return;
        var created = await host.Session.CreateStyleFromSelectionAsync( seed, choice.Name, choice.Properties, work.Token );
        host.SelectedStyleId = created.Id;
        await host.RefreshAsync( true );
        host.Report( FormattingText.Format( FormattingText.StyleCreatedFromSelection, BookStyles.DisplayName( created ), created.Selector ) );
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
