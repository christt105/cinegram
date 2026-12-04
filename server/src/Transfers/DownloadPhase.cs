namespace Cinegram.Transfers;

/// <summary>The stage a running download is in; the persisted status stays "downloading" through all of them.</summary>
public enum DownloadPhase
{
    Downloading,
    Extracting,
    Moving,
}
