using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

internal static partial class RowCommandManager
{
	static readonly Regex clipboardIndexPattern = ReplacedPattern();
	const string currentDirectoryMarker = "__CDX_CURRENT_DIRECTORY__";
	public static (string output, string error, DirectoryInfo currentDirectory) Execute(string command, DirectoryInfo currentDirectory, Clipboard clipboard)
	{
		string[] commandParts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		StringBuilder formattedCommand = new();

		for (int i = 0; i < commandParts.Length; i++)
		{
			string part = commandParts[i];
			string formattedPart = part;
			if (clipboardIndexPattern.IsMatch(part))
			{
				Match match = clipboardIndexPattern.Match(part);
				int index = int.Parse(match.Groups["index"].Value);
				string prefix = match.Groups["prefix"].Value;
				string suffix = match.Groups["suffix"].Value;

				if (clipboard.Values.Count > index)
				{
					IEnumerable<FileSystemInfo> clipboardItems = clipboard.Values[index].Info;
					List<string> formattedFilePaths = [];
					foreach (FileSystemInfo clipboardItem in clipboardItems)
					{
						string formattedFilePath = string.Empty;
						if (clipboardItem is DirectoryInfo directory)
						{
							formattedFilePath = Path.Combine(
								directory.Parent?.FullName ?? string.Empty,
								$"{prefix}{directory.Name}{suffix}"
							);
						}
						else if (clipboardItem is FileInfo file)
						{
							formattedFilePath = Path.Combine(
								file.DirectoryName ?? string.Empty,
								$"{prefix}{Path.GetFileNameWithoutExtension(file.Name)}{suffix}{Path.GetExtension(file.Name)}"
							);
						}
						formattedFilePaths.Add($"\"{formattedFilePath}\"");
					}
					formattedPart = string.Join(",", formattedFilePaths);
				}
			}
			formattedCommand.Append($" {formattedPart}");
		}

		try
		{
			ProcessStartInfo startInfo = new()
			{
				FileName = "pwsh",
				WorkingDirectory = currentDirectory.FullName,
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			};
			startInfo.ArgumentList.Add("-NonInteractive");
			startInfo.ArgumentList.Add("-Command");
			startInfo.ArgumentList.Add(
				$$"""
				[Console]::InputEncoding = [Text.Encoding]::UTF8;
				[Console]::OutputEncoding = [Text.Encoding]::UTF8;
				$OutputEncoding = [Console]::OutputEncoding;
				$PSStyle.OutputRendering = 'PlainText';
				$ErrorView = 'NormalView';
				try
				{
					{{formattedCommand}}
				}
				finally
				{
					Write-Output '{{currentDirectoryMarker}}' (Get-Location).Path;
				}
				""");
			using Process process = new() { StartInfo = startInfo };
			process.Start();
			string output = process.StandardOutput.ReadToEnd();
			string error = process.StandardError.ReadToEnd();
			process.WaitForExit();

			DirectoryInfo finalCurrentDirectory = currentDirectory;
			int markerIndex = output.LastIndexOf(currentDirectoryMarker, StringComparison.Ordinal);
			if (markerIndex >= 0)
			{
				string currentDirectoryPath = output[(markerIndex + currentDirectoryMarker.Length)..].Trim();
				if (string.IsNullOrWhiteSpace(currentDirectoryPath) == false)
				{
					finalCurrentDirectory = new(currentDirectoryPath);
				}
				output = output[..markerIndex].TrimEnd();
			}

			return (output, error, finalCurrentDirectory);
		}
		catch (Exception ex)
		{
			Console.WriteLine($"An error occurred while executing the command: {ex.Message}");
			return (string.Empty, ex.Message, currentDirectory);
		}
	}

	[GeneratedRegex(@"(?<prefix>.*)<(?<index>\d+)>(?<suffix>.*)")]
	private static partial Regex ReplacedPattern();
}
