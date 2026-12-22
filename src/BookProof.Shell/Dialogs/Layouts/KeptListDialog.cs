using System.Collections.Immutable;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>How a kept list names and shows its entries and what an edit makes of it. Every edit returns the list after it.</summary>
public sealed record KeptListRules<T>( int MaximumCount,
    int MaximumNameLength,
    Func<T, string> Name,
    Func<T, string> Kind,
    Func<ImmutableArray<T>, T, string?, bool> CanRename,
    Func<ImmutableArray<T>, T, string, ImmutableArray<T>> Rename,
    Func<ImmutableArray<T>, T, ImmutableArray<T>> Duplicate,
    Func<ImmutableArray<T>, T, ImmutableArray<T>> Delete );

/// <summary>What the dialog says about a kept list: its title, the label of a name, and the note above a filled and an empty list.</summary>
public sealed record KeptListTexts( string Title, string NameLabel, string Help, string Empty );

/// <summary>
/// Lists what a person keeps under names for renaming, copying and deleting. Nothing is stored until the dialog is
/// confirmed; Cancel keeps the list as it was.
/// </summary>
public abstract class KeptListDialog<T> : DialogView where T : class
{
    private readonly KeptListRules<T> _rules;
    private readonly KeptListTexts _texts;
    private readonly ListBox _list;
    private readonly TextBox _name;
    private readonly TextBlock _note;
    private readonly Button _rename, _duplicate, _delete;
    private ImmutableArray<T> _entries;

    /// <param name="id">The start of every control's name, such as ManagedLayout.</param>
    private protected KeptListDialog( string id, IEnumerable<T> entries, KeptListTexts texts, KeptListRules<T> rules )
    {
        CanResize = true;
        Classes.Add( StudioClasses.KeptListDialog );
        _rules = rules;
        _texts = texts;
        _entries = [ .. entries ];
        Title = texts.Title;
        _list = Forms.Register( id + "s", new ListBox(), texts.Title );
        _name = Forms.TextField( id + "Name", "", texts.NameLabel );
        _name.MaxLength = rules.MaximumNameLength;
        _note = Forms.Register( id + "Note", WrappedText( "" ) );
        _rename = Forms.ActionButton( id + "Rename",
            ControlsText.RibbonRename,
            () =>
        {
            var renamed = _name.Text!.Trim();
            Edit( ( entries, entry ) => rules.Rename( entries, entry, renamed ), renamed );
        } );
        _duplicate = Forms.ActionButton( id + "Duplicate", ShellText.DuplicateStyle, () => Edit( rules.Duplicate, SelectedName ) );
        _delete = Forms.ActionButton( id + "Delete", ShellText.RibbonDelete, () => Edit( rules.Delete, null ) );
        _list.SelectionChanged += ( _, _ ) =>
        {
            _name.Text = SelectedName ?? "";
            Update();
        };
        _name.TextChanged += ( _, _ ) => Update();
        ShowEntries( null );
        Update();

        var done = Forms.PrimaryButton( ControlsText.Apply, () => _entries );
        Forms.Register( id + "sApply", done );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), _note ],
            done,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    _list, Text( texts.NameLabel ), _name, Row( _rename, _duplicate, _delete )
                }
            } );
    }

    private string? SelectedName => ( _list.SelectedItem as ListBoxItem )?.Tag as string;

    private T? Selected => SelectedName is { } name ? _entries.First( entry => _rules.Name( entry ) == name ) : null;

    private void Edit( Func<ImmutableArray<T>, T, ImmutableArray<T>> edit, string? select )
    {
        _entries = edit( _entries, Selected! );
        ShowEntries( select );
    }

    private void ShowEntries( string? select )
    {
        _list.Items.Clear();
        foreach ( var entry in _entries )
        {
            _list.Items.Add( new ListBoxItem
            {
                Tag = _rules.Name( entry ),
                Content = ControlsText.Format( ControlsText.TwoPartDetail, _rules.Name( entry ), _rules.Kind( entry ) )
            } );
        }

        _list.SelectedItem = _list.Items.OfType<ListBoxItem>().FirstOrDefault( item => string.Equals( item.Tag as string, select, StringComparison.OrdinalIgnoreCase ) );
        _note.Text = _entries.IsEmpty ? _texts.Empty : _texts.Help;
    }

    private void Update()
    {
        var selected = Selected;
        _rename.IsEnabled = selected is not null && _name.Text?.Trim() != SelectedName && _rules.CanRename( _entries, selected, _name.Text );
        _duplicate.IsEnabled = selected is not null && _entries.Length < _rules.MaximumCount;
        _delete.IsEnabled = _name.IsEnabled = selected is not null;
    }
}
