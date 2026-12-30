namespace Wheel.Core.Files;

/// <summary>Writing without ever leaving half a file, and cleaning up without ever failing the job.</summary>
public static class SafeFile
{
    /// <summary>Replaces the whole file in one step: a crash or a full disk leaves the old one as it was.</summary>
    public static void WriteAllText(string path, string text)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            Delete(temp);
            throw;
        }
    }

    /// <summary>Deletes a file if it can. A file that's locked or read-only stays; that's never worth an error.</summary>
    public static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Deletes a folder and what's in it if it can.</summary>
    public static void DeleteFolder(string path)
    {
        try { Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
