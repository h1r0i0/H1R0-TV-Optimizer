using System.Text;

namespace H1R0.TV;

internal static class BoundedProcessOutput
{
    internal static async Task<string?> ReadAsync(TextReader reader, int limit, CancellationToken token)
    {
        var output = new StringBuilder();
        var buffer = new char[8192];
        bool oversized = false;
        int count;
        while ((count = await reader.ReadAsync(buffer, token)) > 0)
        {
            if (count > limit - output.Length) oversized = true;
            if (!oversized) output.Append(buffer, 0, count);
        }
        return oversized ? null : output.ToString();
    }
}
