using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.SourceEditing.Themes;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Source commands follow the active document in one editor view.</summary>
public sealed class SourceEditingModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
    public ModuleDescriptor Descriptor { get; } = new( new( "source-editing" ) );

    public IEnumerable<string> EditorContextCommands =>
    [
        SourceLanguageCommands.Menu, SourceLanguageCommands.Element, SourceLanguageCommands.Document,
        .. SourceTransformCommands.EditorContextCommands
    ];

    public ResourceManager Texts => SourceEditingText.Resources;

    public Styles CreateStyles() => new SourceEditingLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "source-view-preferences", 90, () => SourceEditingText.CodeAndSplitPreferences ) );
        services.AddSingleton<PanelDefinition>( new PanelDefinition<SourceToolPanel, Control>( "source", () => SourceEditingText.RibbonSourceEditor,
            panel => new( panel.Editor ) ) );
        services.AddSingleton( new PanelPlacement( "source", "view-code", 10, () => SourceEditingText.RibbonEditHtml, "code" ) );
        services.AddSingleton( new PanelPlacement( "source", "drafts", 20, () => SourceEditingText.RibbonDrafts, "draft" ) );
        services.AddScoped<ISessionParticipant<EditingSession>, SourceEditingSession>();
        services.AddScoped<ISessionParticipant<EditingSession>, ReplacementSession>();
    }
}
