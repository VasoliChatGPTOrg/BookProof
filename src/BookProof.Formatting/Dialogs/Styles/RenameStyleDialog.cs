namespace Vipl.BookProof.Formatting;

/// <summary>Names one control pair for a rename prompt: the name field and its confirming button.</summary>
public sealed record RenameControls( string Field, string Confirm );

/// <summary>Asks for a new name that differs from the current one; the subclass states what the rename keeps.</summary>
public abstract class RenameDialog : DialogView
{
    protected RenameDialog( string title, string current, int maximumLength, string label, string action, string help, RenameControls controls )
    {
        Title = title;
        SizeToContent = SizeToContent.Height;
        var name = Forms.TextField( controls.Field, current, label );
        name.MaxLength = maximumLength;
        var rename = Forms.PrimaryButton( action, () => name.Text?.Trim() );
        Forms.Register( controls.Confirm, rename );
        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( help ) ],
            rename,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( label ), name }
            } );
        return;
        void Update() => rename.IsEnabled = !string.IsNullOrWhiteSpace( name.Text ) && name.Text.Trim() != current;
    }
}

/// <summary>Asks for a style's new name and previews that its selector, and therefore every reference, stays unchanged.</summary>
public sealed class RenameStyleDialog : RenameDialog
{
    public RenameStyleDialog( NamedStyle style )
        : base( FormattingText.Format( FormattingText.RenameNamedStyleAction, BookStyles.DisplayName( style ) ),
            BookStyles.DisplayName( style ),
            BookStyles.MaximumNameLength,
            FormattingText.StyleName,
            FormattingText.RenameStyleAction,
            FormattingText.Format( FormattingText.RenameStyleHelp, style.Selector ),
            new( "RenameStyleName", "RenameStyleConfirm" ) )
    {
        Classes.Add( StudioClasses.RenameStyleDialog );
    }
}

/// <summary>Asks for a saved book design's new name; its identity, styles and the book's palette stay as they are.</summary>
public sealed class RenameBookDesignDialog : RenameDialog
{
    public RenameBookDesignDialog( BookTheme design )
        : base( FormattingText.Format( FormattingText.RenameBookDesignTitle, design.Name ), design.Name, BookThemes.MaximumNameLength,
            FormattingText.BookDesignName, FormattingText.RenameBookDesignAction, FormattingText.RenameBookDesignHelp, new( "RenameBookDesignName", "RenameBookDesignConfirm" ) )
    {
        Classes.Add( StudioClasses.RenameStyleDialog );
    }
}
