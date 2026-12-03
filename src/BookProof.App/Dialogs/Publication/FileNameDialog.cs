namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>The file name dialog's input: its heading, the suggested name, and for a new document its suggested title.</summary>
internal sealed record FileNameRequest( string Heading, string Name, string? DocumentTitle = null );

/// <summary>The chosen file name, and for a new document its title.</summary>
internal sealed record FileNameChoice( string Name, string? DocumentTitle );

/// <summary>Asks for a file name, and for a new document its title; the file operation validates both.</summary>
internal sealed class FileNameDialog : StudioDialog
{
    private readonly TextBox _name;
    private readonly TextBox? _title;

    internal FileNameDialog( FileNameRequest request )
    {
        Classes.Add( "studio-file-name-dialog" );
        Title = request.Heading;
        _name = TextField( "FileName", request.Name, UiText.FileName );
        _title = request.DocumentTitle is { } title ? TextField( "FileDocumentTitle", title, UiText.DocumentTitle ) : null;
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-panel" },
            Children = { StudioControls.Labeled( UiText.FileName, _name ) }
        };
        if ( _title is not null )
        {
            fields.Children.Add( StudioControls.Labeled( UiText.DocumentTitle, _title ) );
        }

        Content = ScrollingForm( [ DialogTitle( request.Heading ), WrappedText( UiText.FileNameExplanation ) ], PrimaryButton( UiText.ApplyFileName, () => Candidate() ), fields );
    }

    internal FileNameChoice Candidate() => new( _name.Text ?? "", _title?.Text );
}
