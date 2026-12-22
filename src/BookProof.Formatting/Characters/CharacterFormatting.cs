using Vipl.BookProof.DocumentSurfaces.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.SourceEditing;
using Vipl.BookProof.Validation.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>What formatting the selected text needs from the workspace: its selection, its edits and the failures it shows (#581).</summary>
public interface ICharacterFormattingHost
{
    EditingSession Session { get; }
    SourceSelectionState Selections { get; }
    SourceContentEdits ContentEdits { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }

    /// <summary>Why the selected content cannot be edited now, or null.</summary>
    string? EditingUnavailable();

    /// <summary>Why no place in the content is selected, or null.</summary>
    string? SelectionUnavailable();

    /// <summary>Shows the commands and controls that follow the selection and the copied format again.</summary>
    void UpdateContentCommands();

    /// <summary>A color as CSS, or null when cancelled.</summary>
    Task<string?> PickColorAsync();

    bool IsExpected( Exception failure );

    void ReportFailure( Exception failure, string operation, string? message );

    void ShowStatus( string message );
}

/// <summary>Formats the text selected in Code or Design and keeps the format that the painter copied.</summary>
public sealed class CharacterFormatting( ICharacterFormattingHost host )
{
    public const string DefaultTextColor = "color-default";
    public const string CustomTextColor = "custom-text-color";
    public const string CustomHighlight = "custom-highlight";
    private InlineFormat? _copied;

    /// <summary>A format and a color need a selected range. Copying needs a content position. Applying needs a copied format first.</summary>
    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        foreach ( var ( id, format ) in InlineFormattingCommands.Formats )
        {
            router.Register( id, () => ToggleAsync( id, format ), RangeUnavailable );
        }

        router.Register( InlineFormattingCommands.Clear, ClearAsync, RangeUnavailable );
        router.Register( InlineFormattingCommands.Copy, CopyAsync, host.SelectionUnavailable );
        router.Register( InlineFormattingCommands.Apply, ApplyCopiedAsync, () => _copied is null ? FormattingText.CopyInlineFormattingFirst : RangeUnavailable() );
        RegisterColor( FormattingMenus.TextColorPrefix, CssProperties.Color );
        RegisterColor( FormattingMenus.HighlightPrefix, CssProperties.BackgroundColor );
        router.Register( DefaultTextColor, () => ApplyAsync( DefaultTextColor, CssProperties.Color, "inherit" ), RangeUnavailable );
        router.Register( [ CustomTextColor, CustomHighlight ], ApplyPickedColorAsync, _ => RangeUnavailable() );
        return;

        void RegisterColor( string prefix, string property ) => router.RegisterPrefix( prefix, id => ApplyAsync( id, property, id[ prefix.Length .. ] ), RangeUnavailable );
    }

    /// <summary>Why no selected text can be formatted now, or null.</summary>
    public string? RangeUnavailable() => host.EditingUnavailable() ?? ( host.ContentEdits.HasSelectedText ? null : FormattingText.SelectTextForInlineFormatting );

    public static CharacterTarget Target( ContentSelection input ) => new( input.Source.Buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );

    private async Task ToggleAsync( string command, InlineFormat format )
    {
        if ( host.ContentEdits.Capture( command ) is not { } input )
            return;
        var script = format switch
        {
            InlineFormat.Superscript => HtmlTags.Superscript,
            InlineFormat.Subscript => HtmlTags.Subscript,
            _ => null
        };
        if ( script is not null && !host.Session.Project.Profile.AllowedElements.Contains( script ) )
        {
            throw new InvalidDataException( ValidationErrors.ProfileDisallowsInlineFormatting );
        }

        await host.ContentEdits.TransformAsync( input, ( source, anchor, active, ct ) => SourceInlineFormatting.Toggle( source, anchor, active, format, ct ), FormattingText.InlineFormattingUpdatedDraft );
    }

    private Task ClearAsync() => host.ContentEdits.Capture( InlineFormattingCommands.Clear ) is { } input
        ? host.ContentEdits.TransformAsync( input, SourceInlineFormatting.Clear, FormattingText.InlineFormattingCleared )
        : Task.CompletedTask;

    private Task CopyAsync() => host.ContentEdits.RunDialogAsync( InlineFormattingCommands.Copy,
        async ( context, work ) =>
    {
        var formats = await SourceContentEdits.DescribeAsync( context.Selection, work, SourceInlineFormatting.Capture );
        if ( !work.IsCurrent || !host.Selections.IsCurrent( context.Selection ) )
            return;
        _copied = formats;
        host.ShowStatus( FormattingText.InlineFormattingCopied );
        host.UpdateContentCommands();
    } );

    private async Task ApplyCopiedAsync()
    {
        if ( host.ContentEdits.Capture( InlineFormattingCommands.Apply ) is not { } input || _copied is not { } formats )
            return;
        var profile = host.Session.Project.Profile;
        var version = host.Session.ChangeVersion;
        await host.ContentEdits.TransformAsync( input,
            ( source, anchor, active, ct ) => ProfileFormatting.Paint( source, anchor, active, formats, profile, ct ),
            FormattingText.CopiedFormattingApplied,
            () => host.Session.ChangeVersion == version );
    }

    /// <summary>
    /// Gives the selected text a CSS value through the isolated direct-formatting stylesheet. Pending drafts commit with the change
    /// as one undoable transaction, and the selection keeps covering the same text.
    /// </summary>
    public Task ApplyAsync( string command, string property, string value ) => host.ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        SourceStructureResult result;
        try
        {
            result = await host.Session.ApplyCharacterStyleAsync( Target( context.Selection ), property, value, work.Token );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.ReportFailure( error, DocumentSurfacesText.Font, FormattingText.CharacterFormattingCouldNotBeApplied );
            return;
        }

        await host.ContentEdits.ShowTransactionAsync( context.Selection, result, FormattingText.CharacterFormattingApplied );
    } );

    /// <summary>Applies a picked text color or highlight if the selection it was picked for is still the current one.</summary>
    private async Task ApplyPickedColorAsync( string command )
    {
        var target = host.Selections.Capture();
        if ( await host.PickColorAsync() is { } color && host.ContentEdits.IsCurrent( target ) )
        {
            await ApplyAsync( command, command == CustomHighlight ? CssProperties.BackgroundColor : CssProperties.Color, color );
        }
    }

    /// <summary>Marks the script buttons whose format covers the selected text and names a format that covers only a part of it.</summary>
    public void ShowScripts()
    {
        ( InlineFormat Common, InlineFormat Present ) state = default;
        if ( RangeUnavailable() is null )
        {
            var input = host.Selections.Peek();
            try
            {
                state = SourceInlineFormatting.Inspect( input.Source.Text, input.Range.Anchor, input.Range.Active );
            }
            catch ( InvalidDataException )
            {
                // The selection can cross markup that does not have a representable text format.
            }
        }

        Show( InlineFormattingCommands.Superscript, InlineFormat.Superscript, FormattingText.RibbonSuperscript );
        Show( InlineFormattingCommands.Subscript, InlineFormat.Subscript, FormattingText.RibbonSubscript );
        return;

        void Show( string id, InlineFormat format, string label )
        {
            var selected = state.Common.HasFlag( format );
            var mixed = !selected && state.Present.HasFlag( format );
            foreach ( var button in ( host.Commands.GetValueOrDefault( id ) ?? [] ).OfType<Button>() )
            {
                button.Classes.Set( StudioClasses.EditorActive, selected );
                Describe( button, label, mixed ? FormattingText.MixedFormattingValues : null );
            }
        }
    }
}
