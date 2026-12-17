using System.Collections.Immutable;
using Vipl.BookProof.Core;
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

/// <summary>
/// Lists the saved layouts for renaming, copying and deleting. Built-in layouts are not listed and cannot be changed.
/// Nothing is stored until the dialog is confirmed; Cancel keeps the list as it was.
/// </summary>
public sealed class ManageLayoutsDialog : DialogView
{
    private ImmutableArray<NamedWorkspaceLayout> _layouts;

    public ManageLayoutsDialog( IReadOnlyList<NamedWorkspaceLayout> layouts, IReadOnlyList<string> reserved, Func<WorkspaceLayoutKind, string> kindTitle )
    {
        CanResize = true;
        _layouts = [ .. layouts ];
        Title = ShellText.ManageLayoutsTitle;
        var list = Forms.Register( "ManagedLayouts", new ListBox(), ShellText.ManageLayoutsTitle );
        var name = Forms.TextField( "ManagedLayoutName", "", ShellText.LayoutName );
        name.MaxLength = NamedLayouts.MaximumNameLength;
        var note = Forms.Register( "ManagedLayoutNote", WrappedText( "" ) );

        var rename = Forms.ActionButton( "ManagedLayoutRename",
            ControlsText.RibbonRename,
            () =>
        {
            var renamed = name.Text!.Trim();
            _layouts = NamedLayouts.Rename( _layouts, Selected()!, renamed );
            ShowLayouts( renamed );
        } );
        var duplicate = Forms.ActionButton( "ManagedLayoutDuplicate", ShellText.DuplicateStyle, () =>
        {
            var source = Selected()!;
            _layouts = NamedLayouts.Duplicate( _layouts, reserved, source );
            ShowLayouts( source );
        } );
        var delete = Forms.ActionButton( "ManagedLayoutDelete", ShellText.RibbonDelete, () =>
        {
            _layouts = NamedLayouts.Delete( _layouts, Selected()! );
            ShowLayouts( null );
        } );
        list.SelectionChanged += ( _, _ ) =>
        {
            name.Text = Selected() ?? "";
            Update();
        };
        name.TextChanged += ( _, _ ) => Update();
        ShowLayouts( null );
        Update();

        var done = Forms.PrimaryButton( ControlsText.Apply, () => _layouts );
        Forms.Register( "ManagedLayoutsApply", done );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), note ],
            done,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    list, Text( ShellText.LayoutName ), name, Row( rename, duplicate, delete )
                }
            } );
        return;

        string? Selected() => ( list.SelectedItem as ListBoxItem )?.Tag as string;

        void ShowLayouts( string? select )
        {
            list.Items.Clear();
            foreach ( var layout in _layouts )
            {
                list.Items.Add( new ListBoxItem
                {
                    Tag = layout.Name,
                    Content = ControlsText.Format( ControlsText.TwoPartDetail, layout.Name, kindTitle( layout.Kind ) )
                } );
            }
            list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault( item => string.Equals( item.Tag as string, select, StringComparison.OrdinalIgnoreCase ) );
            note.Text = _layouts.IsEmpty ? ShellText.NoSavedLayouts : ShellText.ManageLayoutsHelp;
        }

        void Update()
        {
            var selected = Selected();
            var problem = selected is null ? LayoutNameProblem.Empty : NamedLayouts.Check( _layouts, reserved, name.Text, selected );
            rename.IsEnabled = selected is not null && problem == LayoutNameProblem.None && name.Text?.Trim() != selected;
            duplicate.IsEnabled = selected is not null && _layouts.Length < NamedLayouts.MaximumCount;
            delete.IsEnabled = selected is not null;
            name.IsEnabled = selected is not null;
        }
    }
}
