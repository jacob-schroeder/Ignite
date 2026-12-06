using System.Diagnostics;

namespace Ignite.ModelHosting.Processes;

internal sealed class ProcessOutputTail
{
    private readonly Queue<string> lines = new();
    public void Receive(object sender, DataReceivedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(args.Data)) return;
        var line = args.Data.Trim();
        lock (lines)
        {
            if (lines.Count == 4) lines.Dequeue();
            lines.Enqueue(line.Length <= 280 ? line : line[..280]);
        }
    }

    public string Recent() { lock (lines) return string.Join(" ", lines); }
}
