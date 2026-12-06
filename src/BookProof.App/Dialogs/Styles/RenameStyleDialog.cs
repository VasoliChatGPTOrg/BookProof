namespace Vipl.BookProof.App.Dialogs;

/// <summary>Names one control pair for a rename prompt: the name field and its confirming button.</summary>
internal sealed record RenameControls( string Field, string Confirm );

/// <summary>Asks for a new name that differs from the current one; the subclass states what the rename keeps.</summary>
internal abstract class RenameDialog : StudioDialog
{
    protected RenameDialog( string title, string current, int maximumLength, string label, string action, string help, RenameControls controls )
    {
        Title = title;
        SizeToContent = SizeToContent.Height;
        var name = TextField( controls.Field, current, label );
        name.MaxLength = maximumLength;
        var rename = PrimaryButton( action, () => name.Text?.Trim() );
        Register( controls.Confirm, rename );
        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( help ) ],
            rename,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { StudioControls.Text( label ), name }
            } );
        return;
        void Update() => rename.IsEnabled = !string.IsNullOrWhiteSpace( name.Text ) && name.Text.Trim() != current;
    }
}

/// <summary>Asks for a style's new name and previews that its selector, and therefore every reference, stays unchanged.</summary>
internal sealed class RenameStyleDialog : RenameDialog
{
    internal RenameStyleDialog( NamedStyle style )
        : base( UiText.Format( UiText.RenameNamedStyleAction, BookStyles.DisplayName( style ) ),
            BookStyles.DisplayName( style ),
            BookStyles.MaximumNameLength,
            UiText.StyleName,
            UiText.RenameStyleAction,
            UiText.Format( UiText.RenameStyleHelp, style.Selector ),
            new( "RenameStyleName", "RenameStyleConfirm" ) )
    {
        Classes.Add( "studio-rename-style-dialog" );
    }
}

/// <summary>Asks for a saved book design's new name; its identity, styles and the book's palette stay as they are.</summary>
internal sealed class RenameBookDesignDialog : RenameDialog
{
    internal RenameBookDesignDialog( BookTheme design )
        : base( UiText.Format( UiText.RenameBookDesignTitle, design.Name ), design.Name, BookThemes.MaximumNameLength,
            UiText.BookDesignName, UiText.RenameBookDesignAction, UiText.RenameBookDesignHelp, new( "RenameBookDesignName", "RenameBookDesignConfirm" ) )
    {
        Classes.Add( "studio-rename-style-dialog" );
    }
}
