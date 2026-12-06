namespace Vipl.BookProof.App.Dialogs;

/// <summary>What a layout name is checked against: the saved layouts, the built-in names and the layout being renamed.</summary>
internal sealed record LayoutNameRequest( IReadOnlyList<NamedWorkspaceLayout> Layouts, IReadOnlyList<string> Reserved, string? Renaming = null );

/// <summary>
/// Asks for the name of a saved layout. A built-in name or, when renaming, another layout's name cannot be confirmed;
/// saving under an existing name says that it replaces that layout.
/// </summary>
internal sealed class LayoutNameDialog : StudioDialog
{
    internal LayoutNameDialog( LayoutNameRequest request )
    {
        var renaming = request.Renaming is not null;
        Title = renaming ? UiText.Format( UiText.RenameLayoutTitle, request.Renaming ) : UiText.SaveCurrentLayout;
        SizeToContent = SizeToContent.Height;
        Classes.Add( "studio-rename-style-dialog" );
        var name = TextField( "LayoutName", request.Renaming ?? "", UiText.LayoutName );
        name.MaxLength = NamedLayouts.MaximumNameLength;
        var note = Register( "LayoutNameNote", StudioControls.WrappedText( "" ) );
        var confirm = PrimaryButton( renaming ? UiText.RibbonRename : UiText.Save, () => name.Text?.Trim() );
        Register( "LayoutNameConfirm", confirm );

        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = ScrollingForm( [ DialogTitle( Title ) ],
            confirm,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { StudioControls.Text( UiText.LayoutName ), name, note }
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
                LayoutNameProblem.Reserved => UiText.LayoutNameReserved,
                LayoutNameProblem.Taken => replaces ? UiText.LayoutNameReplaces : UiText.LayoutNameTaken,
                LayoutNameProblem.TooLong => UiText.LayoutNameTooLong,
                _ => UiText.LayoutNameHelp
            };
        }
    }
}

/// <summary>
/// Lists the saved layouts for renaming, copying and deleting. Built-in layouts are not listed and cannot be changed.
/// Nothing is stored until the dialog is confirmed; Cancel keeps the list as it was.
/// </summary>
internal sealed class ManageLayoutsDialog : StudioDialog
{
    private ImmutableArray<NamedWorkspaceLayout> _layouts;

    internal ManageLayoutsDialog( IReadOnlyList<NamedWorkspaceLayout> layouts, IReadOnlyList<string> reserved, Func<WorkspaceLayoutKind, string> kindTitle )
    {
        _layouts = [ .. layouts ];
        Title = UiText.ManageLayoutsTitle;
        Classes.Add( "studio-manage-layouts-dialog" );
        var list = Register( "ManagedLayouts", new ListBox(), UiText.ManageLayoutsTitle );
        var name = TextField( "ManagedLayoutName", "", UiText.LayoutName );
        name.MaxLength = NamedLayouts.MaximumNameLength;
        var note = Register( "ManagedLayoutNote", StudioControls.WrappedText( "" ) );

        Button rename, duplicate, delete;
        rename = ActionButton( "ManagedLayoutRename",
            UiText.RibbonRename,
            () =>
        {
            var renamed = name.Text!.Trim();
            _layouts = NamedLayouts.Rename( _layouts, Selected()!, renamed );
            ShowLayouts( renamed );
        } );
        duplicate = ActionButton( "ManagedLayoutDuplicate", UiText.DuplicateStyle, () =>
        {
            var source = Selected()!;
            _layouts = NamedLayouts.Duplicate( _layouts, reserved, source );
            ShowLayouts( source );
        } );
        delete = ActionButton( "ManagedLayoutDelete", UiText.RibbonDelete, () =>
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

        var done = PrimaryButton( UiText.Apply, () => _layouts );
        Register( "ManagedLayoutsApply", done );
        Content = ScrollingForm( [ DialogTitle( Title ), note ],
            done,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    list, StudioControls.Text( UiText.LayoutName ), name, StudioControls.Row( rename, duplicate, delete )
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
                    Content = UiText.Format( UiText.TwoPartDetail, layout.Name, kindTitle( layout.Kind ) )
                } );
            }
            list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault( item => string.Equals( item.Tag as string, select, StringComparison.OrdinalIgnoreCase ) );
            note.Text = _layouts.IsEmpty ? UiText.NoSavedLayouts : UiText.ManageLayoutsHelp;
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
