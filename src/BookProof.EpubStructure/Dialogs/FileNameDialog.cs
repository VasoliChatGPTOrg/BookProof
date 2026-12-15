namespace Vipl.BookProof.EpubStructure;

/// <summary>The file name dialog's input: its heading, the suggested name, and for a new document its suggested title.</summary>
public sealed record FileNameRequest( string Heading, string Name, string? DocumentTitle = null );

/// <summary>The chosen file name, and for a new document its title.</summary>
public sealed record FileNameChoice( string Name, string? DocumentTitle );

/// <summary>Asks for a file name, and for a new document its title; the file operation validates both.</summary>
public sealed class FileNameDialog : DialogView
{
    private readonly TextBox _name;
    private readonly TextBox? _title;

    public FileNameDialog( FileNameRequest request )
    {
        Classes.Add( StudioClasses.FileNameDialog );
        Title = request.Heading;
        _name = Forms.TextField( "FileName", request.Name, EpubStructureText.FileName );
        _title = request.DocumentTitle is { } title ? Forms.TextField( "FileDocumentTitle", title, EpubStructureText.DocumentTitle ) : null;
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogPanel },
            Children = { Labeled( EpubStructureText.FileName, _name ) }
        };
        if ( _title is not null )
        {
            fields.Children.Add( Labeled( EpubStructureText.DocumentTitle, _title ) );
        }

        Content = Forms.ScrollingForm( [ DialogTitle( request.Heading ), WrappedText( EpubStructureText.FileNameExplanation ) ], Forms.PrimaryButton( EpubStructureText.ApplyFileName, Candidate ), fields );
    }

    public FileNameChoice Candidate() => new( _name.Text ?? "", _title?.Text );
}
