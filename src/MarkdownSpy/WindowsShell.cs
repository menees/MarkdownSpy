namespace MarkdownSpy;

#region Using directives

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Menees.Shell;

#endregion

internal static partial class WindowsShell
{
	#region Shell operations

	internal static void OpenLink(Uri uri)
		=> Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();

	internal static bool CanOpenLocalLink(string path)
	{
		bool canOpen = false;
		string? root = Path.GetPathRoot(path);
		if (!string.IsNullOrEmpty(root) && !path.AsSpan(root.Length).Contains(':'))
		{
			string extension = Path.GetExtension(path.TrimEnd(' ', '.')).ToUpperInvariant();
			canOpen = Directory.Exists(path) || (extension.Length > 0 && extension is not (".LNK" or ".URL" or ".WEBSITE")
				&& !AssocIsDangerous(extension));
		}

		return canOpen;
	}

	internal static string? FindEditor(bool useVsCode)
	{
		string executable = useVsCode ? "Code.exe" : "notepad++.exe";
		string installDirectory = useVsCode ? "Microsoft VS Code" : "Notepad++";
		string? editor = null;
		Environment.SpecialFolder[] locations =
		[
			Environment.SpecialFolder.LocalApplicationData,
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86,
		];
		foreach (Environment.SpecialFolder location in locations)
		{
			string directory = Environment.GetFolderPath(location);
			if (directory.Length > 0)
			{
				if (location == Environment.SpecialFolder.LocalApplicationData)
				{
					directory = Path.Combine(directory, "Programs");
				}

				string installedPath = Path.Combine(directory, installDirectory, executable);
				if (File.Exists(installedPath))
				{
					editor = installedPath;
					break;
				}
			}
		}

		editor ??= ShellUtility.SearchPath(executable);
		if (editor is null && useVsCode && ShellUtility.SearchPath("code.cmd") is { } launcher)
		{
			// The standard Code PATH entry points to the bin directory containing code.cmd.
			string? parent = Path.GetDirectoryName(Path.GetDirectoryName(launcher));
			if (parent is not null && File.Exists(Path.Combine(parent, executable)))
			{
				editor = Path.Combine(parent, executable);
			}
		}

		return editor;
	}

	internal static void OpenEditor(string executable, string path)
	{
		ProcessStartInfo startInfo = new(executable) { UseShellExecute = true };
		startInfo.ArgumentList.Add(path);
		using Process? process = Process.Start(startInfo);
	}

	internal static void AddRecentDocument(string path)
	{
		// Windows supplies the Recent category for file types associated with this executable.
		const uint PathUnicode = 3;
		SHAddToRecentDocs(PathUnicode, path);
	}

	internal static bool OwnsHiddenForegroundWindow(nint formHandle)
	{
		const uint OwnerWindow = 4;
		bool ownsForeground = false;
		nint foreground = GetForegroundWindow();
		if (foreground != 0 && !IsWindowVisible(foreground))
		{
			for (nint owner = GetWindow(foreground, OwnerWindow); owner != 0; owner = GetWindow(owner, OwnerWindow))
			{
				if (owner == formHandle)
				{
					ownsForeground = true;
					break;
				}
			}
		}

		return ownsForeground;
	}

	#endregion

	#region Native methods

	[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static partial void SHAddToRecentDocs(uint flags, string path);

	[LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool AssocIsDangerous(string association);

	[LibraryImport("user32.dll")]
	private static partial nint GetForegroundWindow();

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool IsWindowVisible(nint window);

	[LibraryImport("user32.dll")]
	private static partial nint GetWindow(nint window, uint command);

	#endregion
}
