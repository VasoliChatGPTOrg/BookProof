using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Formatting.Themes;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Formatting;

/// <summary>Both hosts supply the typing delay and a low-priority dispatch on their editor thread.</summary>
public interface IDraftStyleScheduler
{
    Task WaitAsync( CancellationToken cancellation );

    Task<bool> DispatchAsync( Func<bool> apply );
}

public sealed class FormattingModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
    /// <summary>The Classes pane, which a workspace shows and saves under this ID.</summary>
    public const string InventoryPane = "module-style-inventory";

    public ModuleDescriptor Descriptor { get; } = new( new( "formatting" ) );

    public IEnumerable<string> EditorContextCommands =>
    [
        .. InlineFormattingCommands.ToggleIds,
        .. InlineFormattingCommands.CharacterIds,
        .. TypographyCommands.Corrections.Select( entry => entry.Id ),
        .. TypographyCommands.Tools.Select( entry => entry.Id ),
        .. TypographyCommands.Characters.Select( entry => entry.Id )
    ];

    public ResourceManager Texts => FormattingText.Resources;

    public Styles CreateStyles() => new FormattingLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<FormattingGallery, Control>( "styles", () => FormattingText.Styles,
            panel => new( panel.StylesPanelList ) ) );
        services.AddSingleton( new PanelPlacement( "styles", "new-style", 10, () => FormattingText.NewStyle, "plus" ) );
        services.AddSingleton( new PanelPlacement( "styles", "modify-style", 20, () => FormattingText.ModifyStyle, "edit" ) );
        services.AddSingleton( new PanelPlacement( "styles", "stylesheet", 30, () => FormattingText.Stylesheet, "stylesheet" ) );
        services.AddSingleton<PanelDefinition>( new PanelDefinition<StyleInventoryPanel, Control>( InventoryPane, () => FormattingText.StyleInventoryClasses,
            panel => new( panel.Content, _ => panel.Refresh() ) )
        {
            DefaultRegion = ToolDockRegion.Right
        } );
        services.AddScoped<ISessionParticipant<EditingSession>, DraftStyleOptimizer>();
    }
}
