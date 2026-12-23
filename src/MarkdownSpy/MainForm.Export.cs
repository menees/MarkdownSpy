namespace MarkdownSpy;

#region Using directives

using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Menees.Windows.Forms;

#endregion

internal sealed partial class MainForm
{
	#region Export command

	private readonly CancellationTokenSource exportLifetime = new();
	private bool exportingHtml;

	private void UpdateHtmlExportState() => this.saveHtmlMenu.Enabled = this.viewerReady && this.fileLoaded && !this.exportingHtml;

	private async void OnSaveHtml(object? sender, EventArgs e)
	{
		if (this.saveHtmlMenu.Enabled && this.document is { } current)
		{
			this.exportingHtml = true;
			this.UpdateHtmlExportState();
			try
			{
				using SaveFileDialog dialog = new()
				{
					Title = "Save as HTML",
					Filter = "HTML files (*.html;*.htm)|*.html;*.htm",
					DefaultExt = "html",
					FileName = Path.ChangeExtension(current.Title, ".html"),
					InitialDirectory = Path.GetDirectoryName(current.Path) ?? string.Empty,
					RestoreDirectory = true,
					AddToRecent = false,
				};
				if (dialog.ShowDialog(this) == DialogResult.OK)
				{
					int linkedImages = await this.SaveHtmlAsync(current, dialog.FileName, this.exportLifetime.Token);
					if (linkedImages > 0 && !this.closing)
					{
						string message = linkedImages == 1 ? "Saved the HTML. One local image could not be embedded and remains linked."
							: $"Saved the HTML. {linkedImages} local images could not be embedded and remain linked.";
						MessageBox.Show(this, message, dialog.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
					}
				}
			}
			catch (OperationCanceledException) when (this.closing)
			{
				// Closing the form cancels an unfinished export.
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
				or ArgumentException or NotSupportedException or COMException or JsonException)
			{
				if (!this.closing)
				{
					WindowsUtility.ShowError(this, ex.Message);
				}
			}
			finally
			{
				this.exportingHtml = false;
				if (!this.closing)
				{
					this.UpdateHtmlExportState();
				}
			}
		}
	}

	#endregion

	#region Export file generation

	private async Task<int> SaveHtmlAsync(MarkdownDocument source, string destination, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (!this.IsCurrentDocument(source) || !this.viewerReady || !this.fileLoaded)
		{
			throw new InvalidOperationException("The document is still loading.");
		}

		string outputPath = Path.GetFullPath(destination);
		if (string.Equals(outputPath, source.Path, StringComparison.OrdinalIgnoreCase))
		{
			throw new IOException("Choose a different file name to export the document.");
		}

		string markerPrefix = $"about:invalid#markdown-spy-{Guid.NewGuid():N}/";
		string title = Path.GetFileNameWithoutExtension(outputPath);
		string scriptNonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(NonceByteCount));
		string arguments = JsonSerializer.Serialize(new { this.viewId, markerPrefix, title, scriptNonce });
		string expression = $"window.markdownSpyExportHtml?.({arguments})";
		string command = JsonSerializer.Serialize(new { expression, awaitPromise = true, returnByValue = true });
		string result = await this.viewer.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", command).WaitAsync(cancellationToken);
		using JsonDocument response = JsonDocument.Parse(result);
		HtmlExport? export = (response.RootElement.GetProperty("result").TryGetProperty("value", out JsonElement value)
			? value.Deserialize<HtmlExport>() : null) ?? throw new InvalidOperationException("The document is still loading.");
		string tempPath = Path.Combine(Path.GetDirectoryName(outputPath)!, $".{Guid.NewGuid():N}.tmp");
		try
		{
			int linkedImages = await WriteHtmlAsync(tempPath, export, markerPrefix, cancellationToken).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			File.Move(tempPath, outputPath, overwrite: true);
			return linkedImages;
		}
		finally
		{
			File.Delete(tempPath);
		}
	}

	private static async Task<int> WriteHtmlAsync(string path, HtmlExport export, string markerPrefix, CancellationToken cancellationToken)
	{
		await using StreamWriter writer = new(path);
		int offset = 0;
		int linkedImages = 0;
		Regex markers = new(Regex.Escape(markerPrefix) + "([0-9]+)/");
		foreach (Match match in markers.Matches(export.Html))
		{
			await writer.WriteAsync(export.Html.AsMemory(offset, match.Index - offset), cancellationToken).ConfigureAwait(false);
			int index = int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
			string source = export.LocalImages[index];
			string? dataUrl = await ExportImage.TryEmbedAsync(source, cancellationToken).ConfigureAwait(false);
			await writer.WriteAsync((dataUrl ?? WebUtility.HtmlEncode(source)).AsMemory(), cancellationToken).ConfigureAwait(false);
			linkedImages += dataUrl is null ? 1 : 0;
			offset = match.Index + match.Length;
		}

		await writer.WriteAsync(export.Html.AsMemory(offset), cancellationToken).ConfigureAwait(false);
		return linkedImages;
	}

	private sealed record HtmlExport(
		[property: JsonPropertyName("html")] string Html,
		[property: JsonPropertyName("localImages")] string[] LocalImages);

	#endregion
}
