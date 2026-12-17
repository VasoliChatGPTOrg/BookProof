using System.Xml;
using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.RichContent;

/// <summary>Asks for a new anchor's ID and refuses an ID the resource already uses before the user confirms.</summary>
public sealed class AnchorDialog : DialogView
{
    public AnchorDialog( string path, ImmutableHashSet<string> usedIds, string suggested )
    {
        Title = RichContentText.RibbonAnchor;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var name = Forms.TextField( "AnchorId", suggested, RichContentText.AnchorId );
        var status = Forms.Register( "AnchorStatus", WrappedText( "" ) );
        var insert = Forms.PrimaryButton( RichContentText.InsertAnchorAction, () => name.Text?.Trim() );
        Forms.Register( "AnchorInsert", insert );

        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ControlsText.Format( RichContentText.AnchorHelp, path ) ) ],
            insert,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( RichContentText.AnchorId ), name, status }
            } );
        return;

        void Update()
        {
            var id = name.Text?.Trim() ?? "";
            status.Text = usedIds.Contains( id ) ? ErrorText.Format( BlockEditingErrors.AnchorIdAlreadyUsed, id )
                : IsName( id ) ? "" : BlockEditingErrors.AnchorIdInvalid;
            insert.IsEnabled = status.Text.Length == 0;
        }
    }

    private static bool IsName( string id )
    {
        try
        {
            XmlConvert.VerifyNCName( id );
            return true;
        }
        catch ( XmlException )
        {
            return false;
        }
        catch ( ArgumentNullException )
        {
            return false;
        }
    }
}
