namespace Cinegram.Library;

/// <summary>Told by the catalog whenever a new file row is stored, so follow-up work can be scheduled.</summary>
public interface INewFileSignal
{
    void FileAdded();
}
