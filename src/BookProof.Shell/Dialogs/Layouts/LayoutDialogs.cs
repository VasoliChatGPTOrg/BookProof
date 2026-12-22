using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>What a layout name is checked against: the saved layouts, the built-in names and the layout being renamed.</summary>
public sealed record LayoutNameRequest( IReadOnlyList<NamedWorkspaceLayout> Layouts, IReadOnlyList<string> Reserved, string? Renaming = null );

/// <summary>
/// Asks for the name of a saved layout. A built-in name or, when renaming, another layout's name cannot be confirmed;
/// saving under an existing name says that it replaces that layout.
/// </summary>
public sealed class LayoutNameDialog : DialogView
{
    public LayoutNameDialog( LayoutNameRequest request )
    {
        CanResize = true;
        var renaming = request.Renaming is not null;
        Title = renaming ? ControlsText.Format( ShellText.RenameLayoutTitle, request.Renaming ) : ShellText.SaveCurrentLayout;
        SizeToContent = SizeToContent.Height;
        Classes.Add( StudioClasses.RenameStyleDialog );
        var name = Forms.TextField( "LayoutName", request.Renaming ?? "", ShellText.LayoutName );
        name.MaxLength = NamedLayouts.MaximumNameLength;
        var note = Forms.Register( "LayoutNameNote", WrappedText( "" ) );
        var confirm = Forms.PrimaryButton( renaming ? ControlsText.RibbonRename : ControlsText.Save, () => name.Text?.Trim() );
        Forms.Register( "LayoutNameConfirm", confirm );

        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ],
            confirm,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( ShellText.LayoutName ), name, note }
            } );
        return;

        void Update()
        {
            var problem = NamedLayouts.Check( request.Layouts, request.Reserved, name.Text, request.Renaming );
            // Saving may replace a layout of the same name; renaming onto another layout would lose one of them.
            var replaces = problem == LayoutNameProblem.Taken && !renaming;
            confirm.IsEnabled = problem == LayoutNameProblem.None && name.Text?.Trim() != request.Renaming || replaces;
            note.Text = problem switch
            {
                LayoutNameProblem.Reserved => ShellText.LayoutNameReserved,
                LayoutNameProblem.Taken => replaces ? ShellText.LayoutNameReplaces : ShellText.LayoutNameTaken,
                LayoutNameProblem.TooLong => ShellText.LayoutNameTooLong,
                _ => ShellText.LayoutNameHelp
            };
        }
    }
}

/// <summary>Manages the saved layouts. Built-in layouts are not listed and cannot be changed.</summary>
public sealed class ManageLayoutsDialog( IEnumerable<NamedWorkspaceLayout> layouts, IReadOnlyList<string> reserved, Func<WorkspaceLayoutKind, string> kindTitle )
    : KeptListDialog<NamedWorkspaceLayout>( "ManagedLayout",
        layouts,
        new( ShellText.ManageLayoutsTitle, ShellText.LayoutName, ShellText.ManageLayoutsHelp, ShellText.NoSavedLayouts ),
        new( NamedLayouts.MaximumCount,
            NamedLayouts.MaximumNameLength,
            Name: layout => layout.Name,
            Kind: layout => kindTitle( layout.Kind ),
            CanRename: ( entries, layout, name ) => NamedLayouts.Check( entries, reserved, name, layout.Name ) == LayoutNameProblem.None,
            Rename: ( entries, layout, name ) => NamedLayouts.Rename( entries, layout.Name, name ),
            Duplicate: ( entries, layout ) => NamedLayouts.Duplicate( entries, reserved, layout.Name ),
            Delete: ( entries, layout ) => NamedLayouts.Delete( entries, layout.Name ) ) );

/// <summary>Manages the workspaces a person keeps. Built-in workspaces are not listed and cannot be changed.</summary>
public sealed class ManageWorkspacesDialog( IEnumerable<CustomWorkspace> kept, Func<WorkspaceKind, string> kindTitle )
    : KeptListDialog<CustomWorkspace>( "ManagedWorkspace",
        kept,
        new( ShellText.ManageWorkspacesTitle, ShellText.WorkspaceName, ShellText.ManageWorkspacesHelp, ShellText.NoKeptWorkspaces ),
        new( CustomWorkspaces.MaximumCount,
            CustomWorkspaces.MaximumNameLength,
            Name: workspace => workspace.Name,
            Kind: workspace => kindTitle( workspace.Base ),
            CustomWorkspaces.CanRename,
            CustomWorkspaces.Rename,
            CustomWorkspaces.Duplicate,
            CustomWorkspaces.Delete ) );
