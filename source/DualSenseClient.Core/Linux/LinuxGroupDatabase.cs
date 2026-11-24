namespace DualSenseClient.Core.Linux;

/// <summary>
/// Reads group IDs from a Linux group database file.
/// </summary>
public static class LinuxGroupDatabase
{
    /// <summary>
    /// Resolves a group name to its numeric GID from a group database file.
    /// </summary>
    /// <param name="groupFile">Group database path, normally <c>/etc/group</c>.</param>
    /// <param name="groupName">Exact group name to find.</param>
    /// <param name="gid">Resolved GID when found; zero otherwise.</param>
    /// <returns><c>true</c> when the group exists; otherwise <c>false</c>.</returns>
    public static bool TryGetGid(string groupFile, string groupName, out uint gid)
    {
        gid = 0;

        try
        {
            foreach (string line in File.ReadLines(groupFile))
            {
                string[] parts = line.Split(':');
                if (parts.Length < 3 || !string.Equals(parts[0], groupName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (uint.TryParse(parts[2], out uint parsed))
                {
                    gid = parsed;
                    return true;
                }

                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }
}