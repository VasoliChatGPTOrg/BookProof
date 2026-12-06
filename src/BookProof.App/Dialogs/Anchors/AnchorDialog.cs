using System.Xml;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>Asks for a new anchor's ID and refuses an ID the resource already uses before the user confirms.</summary>
internal sealed class AnchorDialog : StudioDialog
{
    internal AnchorDialog( string path, ImmutableHashSet<string> usedIds, string suggested )
    {
        Title = UiText.RibbonAnchor;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var name = TextField( "AnchorId", suggested, UiText.AnchorId );
        var status = Register( "AnchorStatus", StudioControls.WrappedText( "" ) );
        var insert = PrimaryButton( UiText.InsertAnchorAction, () => name.Text?.Trim() );
        Register( "AnchorInsert", insert );

        name.TextChanged += ( _, _ ) => Update();
        Update();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.AnchorHelp, path ) ) ],
            insert,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { StudioControls.Text( UiText.AnchorId ), name, status }
            } );
        return;

        void Update()
        {
            var id = name.Text?.Trim() ?? "";
            status.Text = usedIds.Contains( id ) ? Core.Localization.ErrorText.Format( Core.Localization.ErrorText.AnchorIdAlreadyUsed, id )
                : IsName( id ) ? "" : Core.Localization.ErrorText.AnchorIdInvalid;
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
