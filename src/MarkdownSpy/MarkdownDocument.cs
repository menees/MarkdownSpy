namespace MarkdownSpy;

#region Using directives

using System.IO;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

#endregion

internal sealed record MarkdownDocument(string Path, string Root, string Title, string BaseUrl)
{
	#region File paths and links

	internal const string VirtualHost = "markdown.example";

	internal static MarkdownDocument FromPath(string path)
	{
		string fullPath = System.IO.Path.GetFullPath(path);
		const string ExtendedUnc = @"\\?\UNC\";
		const string ExtendedPath = @"\\?\";
		int extendedDriveSeparator = ExtendedPath.Length + 1;
		if (fullPath.StartsWith(ExtendedUnc, StringComparison.OrdinalIgnoreCase))
		{
			fullPath = @"\\" + fullPath[ExtendedUnc.Length..];
		}
		else if (fullPath.StartsWith(ExtendedPath, StringComparison.Ordinal) && fullPath.Length > extendedDriveSeparator
			&& fullPath[extendedDriveSeparator] == ':')
		{
			fullPath = fullPath[ExtendedPath.Length..];
		}

		string root = System.IO.Path.GetPathRoot(fullPath)!;
		if (!System.IO.Path.EndsInDirectorySeparator(root))
		{
			root += System.IO.Path.DirectorySeparatorChar;
		}

		string directory = System.IO.Path.GetDirectoryName(fullPath) ?? root;
		string relative = System.IO.Path.GetRelativePath(root, directory);
		string baseUrl = $"https://{VirtualHost}/";
		if (relative != ".")
		{
			baseUrl += string.Join('/', relative.Split('\\').Select(Uri.EscapeDataString)) + '/';
		}

		return new MarkdownDocument(fullPath, root, System.IO.Path.GetFileName(fullPath), baseUrl);
	}

	internal static bool IsMarkdownPath(string path)
	{
		string extension = System.IO.Path.GetExtension(path);
		return extension.Equals(".md", StringComparison.OrdinalIgnoreCase) || extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase);
	}

	internal static string? ResolveLink(Uri uri, string? mappedRoot)
	{
		string? result = null;
		if (uri.IsFile)
		{
			result = uri.LocalPath;
		}
		else if (mappedRoot is not null && uri.Host.Equals(VirtualHost, StringComparison.OrdinalIgnoreCase) && uri.Scheme == Uri.UriSchemeHttps)
		{
			string relative = Uri.UnescapeDataString(uri.AbsolutePath[1..]).Replace('/', '\\');
			if (!System.IO.Path.IsPathRooted(relative) && !relative.Contains(':') && relative.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0)
			{
				string path = System.IO.Path.GetFullPath(relative, mappedRoot);
				result = path.StartsWith(mappedRoot, StringComparison.OrdinalIgnoreCase) ? path : null;
			}
		}

		return result;
	}

	#endregion

	#region Rendering

	private static readonly Lazy<MarkdownPipeline> Pipeline = new(() => new MarkdownPipelineBuilder()
		.UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
		.UseAdvancedExtensions()
		.UseTableOfContents()
		.UseYamlFrontMatter()
		.UseEmojiAndSmiley(enableSmileys: false)
		.Build());

	internal async Task<string> RenderAsync(CancellationToken cancellationToken)
	{
		const int RetryCount = 3;
		const int RetryDelayMilliseconds = 50;
		for (int attempt = 0; ; attempt++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				using FileStream stream = new(this.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				using StreamReader reader = new(stream);
				string markdown = reader.ReadToEnd();
				cancellationToken.ThrowIfCancellationRequested();
				var document = Markdown.Parse(markdown, Pipeline.Value);
				foreach (FencedCodeBlock block in document.Descendants<FencedCodeBlock>())
				{
					block.GetAttributes().AddPropertyIfNotExist("data-fenced-code", string.Empty);
				}

				return Markdown.ToHtml(document, Pipeline.Value);
			}
			catch (IOException) when (attempt < RetryCount)
			{
				await Task.Delay(RetryDelayMilliseconds * (attempt + 1), cancellationToken).ConfigureAwait(false);
			}
		}
	}

	#endregion
}
