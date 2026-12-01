using System.Text;
using Shoebox.Core.Planning;

namespace Shoebox.App.ViewModels;

public static class CopyConfirmation
{
    public static string Text(CopyPlan plan, string? warning, string target)
    {
        int Skipped(SkipReason reason) => plan.Skipped.Count(s => s.Reason == reason);

        var text = new StringBuilder();
        text.AppendLine($"Copy {Format.Count(plan.Jobs.Count)} files ({Format.Bytes(plan.Bytes)}) to {target}?");
        text.AppendLine();
        text.AppendLine($"Already on the drive: {Format.Count(Skipped(SkipReason.AlreadyPresent))}");
        text.AppendLine($"Not downloaded yet: {Format.Count(Skipped(SkipReason.NotDownloaded))}");
        text.AppendLine($"Left for the next run (over the cap): {Format.Count(Skipped(SkipReason.OverCap))}");
        if (warning is not null)
        {
            text.AppendLine();
            text.AppendLine("Warning: " + warning);
        }
        return text.ToString();
    }
}
