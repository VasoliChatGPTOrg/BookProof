namespace BookProof.App.Dialogs;

/// <summary>Asks for a style's new name and previews that its selector, and therefore every reference, stays unchanged.</summary>
internal sealed class RenameStyleDialog : StudioDialog
{
    internal RenameStyleDialog( NamedStyle style )
    {
        Title = UiText.Format( UiText.RenameNamedStyleAction, BookStyles.DisplayName( style ) );
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var name = TextField( "RenameStyleName", BookStyles.DisplayName( style ), UiText.StyleName );
        name.MaxLength = BookStyles.MaximumNameLength;
        var rename = PrimaryButton( UiText.RenameStyleAction, () => name.Text?.Trim() );
        Register( "RenameStyleConfirm", rename );
        void Update() => rename.IsEnabled = !string.IsNullOrWhiteSpace( name.Text ) && name.Text.Trim() != BookStyles.DisplayName( style );
        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.RenameStyleHelp, style.Selector ) ) ],
            rename,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { StudioControls.Text( UiText.StyleName ), name }
            } );
    }
}
