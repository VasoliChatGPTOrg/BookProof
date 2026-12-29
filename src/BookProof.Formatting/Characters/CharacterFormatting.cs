using Vipl.BookProof.DocumentSurfaces.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.SourceEditing;
using Vipl.BookProof.Validation.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>What formatting the selected text needs from the workspace: its selection, its edits and the failures it shows (#581).</summary>
public interface ICharacterFormattingHost
{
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

    private Task ToggleAsync( string command, InlineFormat format ) => host.ContentEdits.RunAsync( command,
        edit =>
    {
        var script = format switch
        {
            InlineFormat.Superscript => HtmlTags.Superscript,
            InlineFormat.Subscript => HtmlTags.Subscript,
            _ => null
        };
        if ( script is not null && !edit.Profile.AllowedElements.Contains( script ) )
        {
            throw new InvalidDataException( ValidationErrors.ProfileDisallowsInlineFormatting );
        }

        return edit.TransformAsync( ( source, anchor, active, ct ) => SourceInlineFormatting.Toggle( source, anchor, active, format, ct ), FormattingText.InlineFormattingUpdatedDraft );
    } );

    private Task ClearAsync() => host.ContentEdits.RunAsync( InlineFormattingCommands.Clear,
        edit => edit.TransformAsync( SourceInlineFormatting.Clear, FormattingText.InlineFormattingCleared ) );

    private Task CopyAsync() => host.ContentEdits.RunAsync( InlineFormattingCommands.Copy,
        async edit =>
    {
        var formats = await edit.DescribeAsync( SourceInlineFormatting.Capture );
        if ( !edit.KeepsText )
            return;
        _copied = formats;
        edit.Report( FormattingText.InlineFormattingCopied );
        host.UpdateContentCommands();
    } );

    private Task ApplyCopiedAsync() => host.ContentEdits.RunAsync( InlineFormattingCommands.Apply,
        edit => _copied is { } formats
            ? edit.TransformAsync( ( source, anchor, active, ct ) => ProfileFormatting.Paint( source, anchor, active, formats, edit.Profile, ct ), FormattingText.CopiedFormattingApplied )
            : Task.CompletedTask );

    /// <summary>
    /// Gives the selected text a CSS value through the isolated direct-formatting stylesheet. Pending drafts commit with the change
    /// as one undoable transaction, and the selection keeps covering the same text.
    /// </summary>
    public Task ApplyAsync( string command, string property, string value ) => host.ContentEdits.RunAsync( command, edit => ApplyAsync( edit, property, value ) );

    private async Task ApplyAsync( IContentEdit edit, string property, string value )
    {
        SourceStructureResult result;
        try
        {
            result = await edit.Session.ApplyCharacterStyleAsync( new( edit.Buffer.Path, edit.Text, edit.Anchor, edit.Active ), property, value, edit.Cancellation );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.ReportFailure( error, DocumentSurfacesText.Font, FormattingText.CharacterFormattingCouldNotBeApplied );
            return;
        }

        await edit.ShowAsync( result, FormattingText.CharacterFormattingApplied );
    }

    /// <summary>Applies a picked text color or highlight if the selection it was picked for is still the current one.</summary>
    private Task ApplyPickedColorAsync( string command ) => host.ContentEdits.RunAsync( command,
        async edit =>
    {
        if ( await host.PickColorAsync() is { } color && edit.IsCurrent )
        {
            await ApplyAsync( edit, command == CustomHighlight ? CssProperties.BackgroundColor : CssProperties.Color, color );
        }
    } );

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
                var help = mixed ? FormattingText.MixedFormattingValues : null;
                Describe( button, label, help );
                // The help alone would leave the icon without a name for everyone who sees it.
                ToolTip.SetTip( button, help is null ? label : ControlsText.Format( ControlsText.TwoPartDetail, label, help ) );
            }
        }
    }
}
