using Avalonia.Controls.Primitives;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>Composes tool tabs with the same stable identities used by docking and workspace persistence.</summary>
public static class WorkspaceToolTabs
{
    public static void Navigator( TabControl tabs, WorkMode mode, Control changes, Control contents )
    {
        tabs.Items.Add( Pane( ChangesPane, ControlsText.Changes, changes ) );
        tabs.Items.Add( Pane( BookPane, ControlsText.Contents, contents ) );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultNavigator( mode ) ) );
    }

    public static void Bottom( TabControl tabs, WorkMode mode, TabItem correction, Control validation, Control find, string alignmentTitle, Control alignment )
    {
        tabs.Items.Add( correction );
        tabs.Items.Add( Pane( ValidationPane, ControlsText.Validation, validation ) );
        tabs.Items.Add( Pane( FindPane, ShellText.FindInEPUB, new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = find,
            Classes = { StudioClasses.FindScroll }
        } ) );
        tabs.Items.Add( Pane( PdfAlignmentPane, alignmentTitle, alignment ) );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultBottom( mode ) ) );
    }

    public static ScrollViewer Validation( INameScope names, Control scope, Control diagnostics, Control problems ) =>
        RegisterControl( names, "StudioValidationScroll", new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Children = { scope, diagnostics, problems }
            }
        } );

    private static TabItem Pane( string id, string title, Control content ) => new()
    {
        Header = title,
        Tag = id,
        Content = content
    };
}
