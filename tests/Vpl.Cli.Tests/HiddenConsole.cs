using System.Diagnostics;
using System.Text;

namespace Vpl.Cli.Tests;

/// <summary>Runs a command line in a real Windows console that shows no window, and reads its screen.</summary>
/// <remarks>
/// A test that reads a pipe sees the bytes a program sent. A person sees what the console made of
/// them, and the two differ exactly when a letter does not fit the console's code page. So the command
/// gets a console of its own, and Windows PowerShell, which every Windows has, reads that console's
/// screen the way its own host does (PSHostRawUserInterface.GetBufferContents).
/// </remarks>
internal static class HiddenConsole
{
    /// <summary>What the screen showed and the code the command ended with.</summary>
    internal sealed record Shown(int ExitCode, string Screen);

    /// <summary>
    /// cmd replaces the variable before it reads the line, so the line may redirect and join commands,
    /// and its letters never pass through a code page on the way in. The rows are written without breaks
    /// between them: a long path that wraps on the screen is one path in the answer.
    /// </summary>
    private const string Script =
        """
        chcp.com $env:VPL_CODE_PAGE > $null
        cmd.exe /d /c '%VPL_COMMANDS%'
        $code = $LASTEXITCODE
        $console = $Host.UI.RawUI
        $all = New-Object Management.Automation.Host.Rectangle 0, 0, ($console.BufferSize.Width - 1), $console.CursorPosition.Y
        $screen = -join ($console.GetBufferContents($all) | ForEach-Object { $_.Character })
        [IO.File]::WriteAllText($env:VPL_SCREEN, $screen)
        exit $code
        """;

    /// <param name="codePage">The code page the console is put in before the commands run.</param>
    /// <param name="commands">The line, as a person would type it into cmd.</param>
    /// <param name="folder">Where the picture of the screen is left on its way here.</param>
    public static Shown Run(int codePage, string commands, string folder)
    {
        string screen = Path.Combine(folder, "screen.txt");
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)));
        start.Environment["VPL_CODE_PAGE"] = codePage.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.Environment["VPL_COMMANDS"] = commands;
        start.Environment["VPL_SCREEN"] = screen;

        using Process console = Process.Start(start)
            ?? throw new InvalidOperationException("Windows PowerShell could not be started.");

        if (!console.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            console.Kill(entireProcessTree: true);
            throw new TimeoutException($"The command did not finish within a minute: {commands}");
        }

        return new Shown(console.ExitCode, File.ReadAllText(screen));
    }
}
